using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

internal static class Values
{
    internal static string TextOf(this JsonElement e, string field) =>
        e.TryGetProperty(field, out var value) ? value.GetString() ?? "" : "";
    internal static string Label(string role) => role switch
    { "main" => "功能包", "rescue" => "恢复包", _ => "" };
    internal static string Phase(string status) => status switch
    {
        "generated" => "已生成",
        "copied" => "已复制到卡",
        "installed" => "待核实版本",
        "confirmed" => "已核实版本",
        "unchanged" => "已核实，版本未变",
        "declared" => "手动登记",
        "imported" => "导入记录",
        _ => status
    };
    internal static bool VersionOk(string v) => v.Length == 4 && v.StartsWith("4.", StringComparison.Ordinal)
        && char.IsAsciiDigit(v[2]) && char.IsAsciiDigit(v[3]);
    internal static string Next(string v, int step)
    {
        if (!VersionOk(v)) return "";
        int n = int.Parse(v[2..]) + step;
        return n > 98 ? "" : $"4.{n:00}";
    }
    internal static string? Problem(string current, string main, string rescue)
    {
        if (!VersionOk(current)) return "请填写机身上显示的版本，例如 4.00";
        if (current is "4.97" or "4.98" or "4.99") return "当前版本已没有空间生成两份更高版本，4.99 为预留版本。";
        if (!VersionOk(main) || !VersionOk(rescue)) return "两个版本都要写成 4.xx，例如 4.45";
        if (string.CompareOrdinal(main, current) <= 0) return "功能包版本要高于当前机身版本";
        if (string.CompareOrdinal(rescue, main) <= 0 || rescue == "4.99") return "恢复包要高于功能包，最高为 4.98";
        return null;
    }
}

internal record Stage(int Number, string Message)
{
    public static Stage Read(JsonElement e)
    {
        string role = e.TextOf("role"), name = Values.Label(role);
        int offset = role == "rescue" ? 3 : 0;
        return e.TextOf("stage") switch
        {
            "inputs" => new(1, "核对两份官方固件"),
            "donor" => new(2, "从 A7CR 提取识别模型"),
            "rebuild" => new(3 + offset, "重建" + name + "的内容"),
            "pack" => new(4 + offset, "封装" + name),
            "verify" => new(5 + offset, "读回并校验" + name),
            "publish" => new(9, "保存固件和本地记录"),
            _ => new(0, "正在处理")
        };
    }
}

internal sealed class CoreClient(string executable, string? database = null)
{
    private readonly string exe = Path.GetFullPath(executable);
    public async Task<JsonElement> Call(string[] args, Action<Stage>? progress = null)
    {
        if (!File.Exists(exe))
            throw new IOException("找不到 R5Core.exe。请完整解压 Windows 便携包，再打开 A7R5 Toolbox.exe。");
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (database != null) { start.ArgumentList.Add("--db"); start.ArgumentList.Add(database); }
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var proc = Process.Start(start) ?? throw new IOException("无法启动固件生成核心。");
        var err = proc.StandardError.ReadToEndAsync();
        JsonElement result = default;
        string? failure = null;
        bool cancelled = false;
        while (await proc.StandardOutput.ReadLineAsync() is string line)
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var e = doc.RootElement;
                switch (e.TextOf("event"))
                {
                    case "progress": progress?.Invoke(Stage.Read(e)); break;
                    case "result": result = e.GetProperty("data").Clone(); break;
                    case "cancelled": cancelled = true; break;
                    case "error": failure = e.TextOf("message"); break;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
            { failure = "生成核心返回的信息不完整，请重新解压完整的工具包。"; }
        }
        await proc.WaitForExitAsync();
        string detail = (await err).Trim();
        if (cancelled || proc.ExitCode == 130) throw new OperationCanceledException();
        if (failure != null || proc.ExitCode != 0 || result.ValueKind == JsonValueKind.Undefined)
            throw new InvalidOperationException(failure ?? (detail.Length > 0 ? detail[..Math.Min(500, detail.Length)] : "核心意外退出，请检查本地空间和解压目录。"));
        return result;
    }

    public async Task<JsonElement> Make(string name, string current, string main, string rescue, string a, string b,
        string folder, string cancel, Action<Stage> progress, int features = 15)
    {
        var options = new[] { "--camera=" + name, "--target", main, "--rescue", rescue, "--features", features.ToString() };
        var confirmed = await Call(["plan", .. options]);
        if (confirmed.TextOf("current") != current || confirmed.TextOf("main") != main || confirmed.TextOf("rescue") != rescue)
            throw new InvalidOperationException("本地机身记录发生变化，请重新选择机身并核对版本。");
        return await Call(["build", .. options, "--out", folder, "--cancel-file", cancel, a, b], progress);
    }
}

internal record Firmware(string Model, string Version, string Hash, long Length, string Official)
{
    internal static readonly Firmware R5 = new("A7R V", "4.00",
        "51e1176a255a9a4b4782dfbcfa6c5f332b71173bdfe9ed2bcf4fca6bcbc6c2e2", 754525608,
        "https://service.sony.com.cn/download/firm/00003037.html");
    internal static readonly Firmware Cr = new("A7CR", "2.01",
        "6f0e088e2aea121fcb6fc32bf57b225c68705939a284741d529d477f0ad90128", 1140252120,
        "https://service.sony.com.cn/download/firm/00003057.html");
    internal static string[] ResolveInputs(IReadOnlyList<string> entries)
    {
        const string limit = "一次最多导入两份 DAT。请直接选择 A7R V 4.00 和 A7CR 2.01 的原厂文件。";
        if (entries.Count > 2) throw new InvalidDataException(limit);
        if (entries.Count == 0 || entries.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("没有收到本地文件路径。请先将 DAT 保存到电脑，再从文件资源管理器中选择。");

        var paths = new List<string>(2);
        foreach (string entry in entries)
        {
            if (!Directory.Exists(entry)) paths.Add(entry);
            else
            {
                // Only inspect the supplied directory. Never search subfolders or guess between builds.
                var matches = Directory.EnumerateFiles(entry, "*.dat", new EnumerationOptions
                {
                    MatchCasing = MatchCasing.CaseInsensitive, IgnoreInaccessible = false,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden
                }).Take(3).ToArray();
                if (matches.Length == 0)
                    throw new InvalidDataException("拖入的文件夹中没有找到 DAT。请打开包含原厂 DAT 的文件夹，直接选择文件。");
                paths.AddRange(matches);
            }
            if (paths.Count > 2) throw new InvalidDataException(limit);
        }
        return paths.ToArray();
    }

    internal static async Task<Firmware> Identify(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new FileNotFoundException("找不到文件，请重新选择。");
        Firmware? source = new[] { R5, Cr }.FirstOrDefault(s => s.Length == info.Length);
        if (source != null)
        {
            await using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
            if (StringComparer.OrdinalIgnoreCase.Equals(hash, source.Hash)) return source;
        }
        throw new InvalidDataException($"「{info.Name}」与要求的原厂文件不符。请选 A7R V 4.00 或 A7CR 2.01 的完整原件，自定义包和其他版本无法使用。");
    }
}
