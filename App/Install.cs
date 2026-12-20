using System.Security.Cryptography;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

internal static class CardPrep
{
    private const string Filename = "BODYDATA.DAT";

    internal static string? Problem(JsonElement main, string current, bool pending)
    {
        string target = main.TextOf("version");
        if (pending || main.TextOf("status") == "installed")
            return "有尚未确认的安装。请先核对机身版本。若更新还未结束或无法开机，请到「恢复引导」。";
        if (main.TextOf("role") != "main") return "日常更新只能选择功能包。备用包请单独保存。";
        if (main.TextOf("baseline") != Candidate.MainVersion) return "该历史组合仅可查阅。请使用标准方案重新生成。";
        if (!VersionOk(current) || !VersionOk(target) || string.CompareOrdinal(target, current) <= 0 ||
            target == "4.99" || main.TextOf("status") is not ("generated" or "copied"))
            return "请先核实机身版本，选择高于当前版本的功能包。";
        if (main.TextOf("folder").Length == 0) return "导入的记录没有本机成品路径。请使用原电脑上的记录或在本机重新生成。";
        return null;
    }

    public static void Match(JsonElement expected, JsonElement verified)
    {
        if (expected.TextOf("role") != "main" || expected.TextOf("baseline") != Candidate.MainVersion || verified.TextOf("role") != "main" || verified.TextOf("baseline") != Candidate.MainVersion ||
            verified.TextOf("version") != expected.TextOf("version") ||
            verified.TextOf("sha256") != expected.TextOf("sha256") || verified.GetProperty("bytes").GetInt64() != 754_525_608)
            throw new InvalidDataException("文件和本次全功能包记录不符。请保留原文件并重新核对。");
    }

    internal static void Pair(JsonElement main,JsonElement[] history,string camera)
    {
        string batch=main.TextOf("batch"),version=main.TextOf("version");
        string file=Path.Combine(main.TextOf("folder"),"pair.json");
        if(batch.Length!=32 || !File.Exists(file) || new FileInfo(file).Length>1048576 || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("无法核实 pair.json。请保留同批原始目录与本机记录。");
        using var json=JsonDocument.Parse(File.ReadAllBytes(file));var root=json.RootElement;
        if(root.TextOf("batch")!=batch||root.GetProperty("plan").TextOf("main")!=version||root.GetProperty("artifacts").GetArrayLength()!=2)
            throw new InvalidDataException("固件配对批次或版本不符，暂停复制。");
        foreach(string role in new[]{"main","rescue"})
        {
            var row=history.Single(h=>h.TextOf("batch")==batch && h.TextOf("role")==role);
            var item=root.GetProperty("artifacts").EnumerateArray().Single(p=>p.TextOf("role")==role);
            string v=row.TextOf("version");
            if(row.TextOf("cam")!=camera || row.TextOf("folder")!=main.TextOf("folder") || root.GetProperty("plan").TextOf(role)!=v ||
                item.TextOf("version")!=v || item.TextOf("sha256")!=row.TextOf("sha256") || row.TextOf("baseline")!=item.TextOf("baseline")
                || item.TextOf("file")!=$"{role}_{v}/BODYDATA.DAT" || item.TextOf("baseline")!=(role=="main"?Candidate.MainVersion:"4.44"))
                throw new InvalidDataException("本地机身、用途或配对摘要不符，暂停复制。");
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool GetVolumeInformationW(string root,nint name,int n,out uint serial,out uint max,out uint flags,nint fs,int length);
    internal static uint Volume(string root)
    {
        if(!GetVolumeInformationW(root,0,0,out var serial,out _,out _,0,0))throw new IOException("无法核对本次存储卡，请重新选择。");
        return serial;
    }
    public static string CheckDrive(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\") ||
            !string.Equals(Path.GetFullPath(directory), Path.GetPathRoot(directory), StringComparison.OrdinalIgnoreCase))
            throw new IOException("请直接选择读卡器盘符的根目录，例如 E:\\，不要选择 DCIM 子目录。");
        var drive = new DriveInfo(directory);
        if (drive.DriveType != DriveType.Removable || !drive.IsReady ||
            !(drive.DriveFormat.Equals("exFAT", StringComparison.OrdinalIgnoreCase) ||
              drive.DriveFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase)))
            throw new IOException("仅支持标记为可移动的 exFAT 或 FAT32 存储卡。请使用读卡器，勿选择系统盘或相机。");
        return $"{drive.Name}   {drive.VolumeLabel}   ·   {drive.DriveFormat}   ·   {drive.TotalSize / 1_073_741_824d:F1} GB";
    }

    // A previously copied matching file is verified in place. No overwrite or deletion of existing card data.
    internal static bool CopyOrVerify(string source, string directory, string digest, bool allowCopy)
    {
        string target = Path.Combine(directory, Filename);
        if (Directory.EnumerateFileSystemEntries(directory).Any(p =>
            Path.GetFileName(p).StartsWith("BODYDATA", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetFileName(p), Filename, StringComparison.Ordinal)))
            throw new IOException("根目录有其他 BODYDATA 文件。请先在电脑上辨认并另存，工具不会覆盖或删除。");
        if (Directory.Exists(target)) throw new IOException("卡上有同名目录。请另选一张卡。");
        string Hash(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("不处理链接文件。");
            using var file = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        }
        if (File.Exists(target))
        {
            if (Hash(target) != digest) throw new IOException("卡上已有另一份或不完整的 BODYDATA.DAT。原文件已保留，请换卡或自行另存。");
            return false;
        }
        if (!allowCopy) throw new IOException("未在卡根目录找到 BODYDATA.DAT，请确认读卡器和盘符。");
        if (new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace < new FileInfo(source).Length)
            throw new IOException("卡上可用空间不足。");
        string temporary = Path.Combine(directory, ".a7r5-" + Guid.NewGuid().ToString("N") + ".partial");
        using (var input = File.OpenRead(source))
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(true);
        }
        // On a disconnect leave the unfinished file inert. Never try to clean up on a possibly different volume.
        if (Hash(temporary) != digest) throw new IOException("读回与原包不一致。未生成可供安装的文件，请保留现场。");
        File.Move(temporary, target, overwrite: false);
        return true;
    }
}
