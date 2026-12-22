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
            return Lang.Get("Install.Problem.1");
        if (main.TextOf("role") != "main") return Lang.Get("Install.Problem.2");
        if (main.TextOf("baseline") != Candidate.MainVersion) return Lang.Get("Install.Problem.3");
        if (!VersionOk(current) || !VersionOk(target) || string.CompareOrdinal(target, current) <= 0 ||
            target == "4.99" || main.TextOf("status") is not ("generated" or "copied"))
            return Lang.Get("Install.Problem.4");
        if (main.TextOf("folder").Length == 0) return Lang.Get("Install.Problem.5");
        return null;
    }

    public static void Match(JsonElement expected, JsonElement verified)
    {
        if (expected.TextOf("role") != "main" || expected.TextOf("baseline") != Candidate.MainVersion || verified.TextOf("role") != "main" || verified.TextOf("baseline") != Candidate.MainVersion ||
            verified.TextOf("version") != expected.TextOf("version") ||
            verified.TextOf("sha256") != expected.TextOf("sha256") || verified.GetProperty("bytes").GetInt64() != 754_525_608)
            throw new InvalidDataException(Lang.Get("Install.Match.1"));
    }

    internal static void Pair(JsonElement main,JsonElement[] history,string camera)
    {
        string batch=main.TextOf("batch"),version=main.TextOf("version");
        string file=Path.Combine(main.TextOf("folder"),"pair.json");
        if(batch.Length!=32 || !File.Exists(file) || new FileInfo(file).Length>1048576 || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(Lang.Get("Install.Pair.1"));
        using var json=JsonDocument.Parse(File.ReadAllBytes(file));var root=json.RootElement;
        if(root.TextOf("batch")!=batch||root.GetProperty("plan").TextOf("main")!=version||root.GetProperty("artifacts").GetArrayLength()!=2)
            throw new InvalidDataException(Lang.Get("Install.Pair.2"));
        foreach(string role in new[]{"main","rescue"})
        {
            var row=history.Single(h=>h.TextOf("batch")==batch && h.TextOf("role")==role);
            var item=root.GetProperty("artifacts").EnumerateArray().Single(p=>p.TextOf("role")==role);
            string v=row.TextOf("version");
            if(row.TextOf("cam")!=camera || row.TextOf("folder")!=main.TextOf("folder") || root.GetProperty("plan").TextOf(role)!=v ||
                item.TextOf("version")!=v || item.TextOf("sha256")!=row.TextOf("sha256") || row.TextOf("baseline")!=item.TextOf("baseline")
                || item.TextOf("file")!=$"{role}_{v}/BODYDATA.DAT" || item.TextOf("baseline")!=(role=="main"?Candidate.MainVersion:"4.44"))
                throw new InvalidDataException(Lang.Get("Install.Pair.3"));
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool GetVolumeInformationW(string root,nint name,int n,out uint serial,out uint max,out uint flags,nint fs,int length);
    internal static uint Volume(string root)
    {
        if(!GetVolumeInformationW(root,0,0,out var serial,out _,out _,0,0))throw new IOException(Lang.Get("Install.Volume.1"));
        return serial;
    }
    public static string CheckDrive(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\") ||
            !string.Equals(Path.GetFullPath(directory), Path.GetPathRoot(directory), StringComparison.OrdinalIgnoreCase))
            throw new IOException(Lang.Get("Install.CheckDrive.1"));
        var drive = new DriveInfo(directory);
        if (drive.DriveType != DriveType.Removable || !drive.IsReady ||
            !(drive.DriveFormat.Equals("exFAT", StringComparison.OrdinalIgnoreCase) ||
              drive.DriveFormat.Equals("FAT32", StringComparison.OrdinalIgnoreCase)))
            throw new IOException(Lang.Get("Install.CheckDrive.2"));
        return $"{drive.Name}   {drive.VolumeLabel}   ·   {drive.DriveFormat}   ·   {drive.TotalSize / 1_073_741_824d:F1} GB";
    }

    // A previously copied matching file is verified in place. No overwrite or deletion of existing card data.
    internal static bool CopyOrVerify(string source, string directory, string digest, bool allowCopy)
    {
        string target = Path.Combine(directory, Filename);
        if (Directory.EnumerateFileSystemEntries(directory).Any(p =>
            Path.GetFileName(p).StartsWith("BODYDATA", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetFileName(p), Filename, StringComparison.Ordinal)))
            throw new IOException(Lang.Get("Install.CopyOrVerify.1"));
        if (Directory.Exists(target)) throw new IOException(Lang.Get("Install.CopyOrVerify.2"));
        string Hash(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException(Lang.Get("Install.CopyOrVerify.3"));
            using var file = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        }
        if (File.Exists(target))
        {
            if (Hash(target) != digest) throw new IOException(Lang.Get("Install.CopyOrVerify.4"));
            return false;
        }
        if (!allowCopy) throw new IOException(Lang.Get("Install.CopyOrVerify.5"));
        if (new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace < new FileInfo(source).Length)
            throw new IOException(Lang.Get("Install.CopyOrVerify.6"));
        string temporary = Path.Combine(directory, ".a7r5-" + Guid.NewGuid().ToString("N") + ".partial");
        using (var input = File.OpenRead(source))
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(true);
        }
        // On a disconnect leave the unfinished file inert. Never try to clean up on a possibly different volume.
        if (Hash(temporary) != digest) throw new IOException(Lang.Get("Install.CopyOrVerify.7"));
        File.Move(temporary, target, overwrite: false);
        return true;
    }
}
