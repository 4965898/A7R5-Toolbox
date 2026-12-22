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
    { "main" => Lang.Get("Builder.14"), "rescue" => Lang.Get("Builder.16"), _ => "" };
    internal static string Phase(string status) => status switch
    {
        "generated" => Lang.Get("CoreClient.Phase.1"),
        "copied" => Lang.Get("CoreClient.Phase.2"),
        "installed" => Lang.Get("CoreClient.Phase.3"),
        "confirmed" => Lang.Get("CoreClient.Phase.4"),
        "unchanged" => Lang.Get("CoreClient.Phase.5"),
        "declared" => Lang.Get("CoreClient.Phase.6"),
        "imported" => Lang.Get("CoreClient.Phase.7"),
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
        if (!VersionOk(current)) return Lang.Get("CoreClient.Problem.1");
        if (current is "4.97" or "4.98" or "4.99") return Lang.Get("CoreClient.Problem.2");
        if (!VersionOk(main) || !VersionOk(rescue)) return Lang.Get("CoreClient.Problem.3");
        if (string.CompareOrdinal(main, current) <= 0) return Lang.Get("CoreClient.Problem.4");
        if (string.CompareOrdinal(rescue, main) <= 0 || rescue == "4.99") return Lang.Get("CoreClient.Problem.5");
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
            "inputs" => new(1, Lang.Get("CoreClient.Read.1")),
            "donor" => new(2, Lang.Get("CoreClient.Read.2")),
            "rebuild" => new(3 + offset, Lang.Get("CoreClient.Read.3") + name + Lang.Get("CoreClient.Read.4")),
            "pack" => new(4 + offset, Lang.Get("CoreClient.Read.5") + name),
            "verify" => new(5 + offset, Lang.Get("CoreClient.Read.6") + name),
            "publish" => new(9, Lang.Get("CoreClient.Read.7")),
            _ => new(0, Lang.Get("CoreClient.Read.8"))
        };
    }
}

internal sealed class CoreClient(string executable, string? database = null)
{
    private readonly string exe = Path.GetFullPath(executable);
    public async Task<JsonElement> Call(string[] args, Action<Stage>? progress = null)
    {
        if (!File.Exists(exe))
            throw new IOException(Lang.Get("CoreClient.Call.1"));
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
        using var proc = Process.Start(start) ?? throw new IOException(Lang.Get("CoreClient.Call.2"));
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
                    case "error": failure = Lang.Message(e.TextOf("message")); break;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
            { failure = Lang.Get("CoreClient.Call.3"); }
        }
        await proc.WaitForExitAsync();
        string detail = (await err).Trim();
        if (cancelled || proc.ExitCode == 130) throw new OperationCanceledException();
        if (failure != null || proc.ExitCode != 0 || result.ValueKind == JsonValueKind.Undefined)
            throw new InvalidOperationException(failure ?? (detail.Length > 0 ? detail[..Math.Min(500, detail.Length)] : Lang.Get("CoreClient.Call.4")));
        return result;
    }

    public async Task<JsonElement> Make(string name, string current, string main, string rescue, string a, string b,
        string folder, string cancel, Action<Stage> progress, int features = 15)
    {
        var options = new[] { "--camera=" + name, "--target", main, "--rescue", rescue, "--features", features.ToString() };
        var confirmed = await Call(["plan", .. options]);
        if (confirmed.TextOf("current") != current || confirmed.TextOf("main") != main || confirmed.TextOf("rescue") != rescue)
            throw new InvalidOperationException(Lang.Get("CoreClient.Make.1"));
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
        string limit = Lang.Get("CoreClient.ResolveInputs.1");
        if (entries.Count > 2) throw new InvalidDataException(limit);
        if (entries.Count == 0 || entries.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException(Lang.Get("CoreClient.ResolveInputs.2"));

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
                    throw new InvalidDataException(Lang.Get("CoreClient.ResolveInputs.3"));
                paths.AddRange(matches);
            }
            if (paths.Count > 2) throw new InvalidDataException(limit);
        }
        return paths.ToArray();
    }

    internal static async Task<Firmware> Identify(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new FileNotFoundException(Lang.Get("CoreClient.Identify.1"));
        Firmware? source = new[] { R5, Cr }.FirstOrDefault(s => s.Length == info.Length);
        if (source != null)
        {
            await using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
            if (StringComparer.OrdinalIgnoreCase.Equals(hash, source.Hash)) return source;
        }
        throw new InvalidDataException(Lang.F("CoreClient.Identify.2", info.Name));
    }
}
