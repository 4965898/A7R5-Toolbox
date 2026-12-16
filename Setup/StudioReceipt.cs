using System.Security.Cryptography;
using System.Text.Json;

namespace A7R5Toolbox;

// The evidence describes a previous operation. It cannot identify the camera now in front of the user.
internal enum StudioStep { Backup, Prepared, AlreadyPrepared }
internal static class StudioReceipt
{
    private static string ReadField(this JsonElement value, string key) =>
        value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString()! : "";

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }
    private static bool Flag(JsonElement obj, string key, bool expected = true) =>
        obj.TryGetProperty(key, out var value) && value.ValueKind == (expected ? JsonValueKind.True : JsonValueKind.False);

    private static void PlainFile(string path)
    {
        Require(File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
            "原任务文件缺失或为链接。请保留完整目录。");
    }

    public static IReadOnlyList<string> Jobs(string selected, bool allowEmpty = false)
    {
        // The app root and the tasks folder are both accepted. Do not search unrelated folders.
        string root = Path.GetFullPath(selected);
        static bool MatchName(string path) => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),
            @"^[0-9]{8}-[0-9]{6}-trust(?:-backup)?$");
        Require((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0, "请选择实际任务目录，不能使用链接。");
        if (MatchName(root)) return [root];
        // The Windows v1.0 ZIP has an extra A7R5Studio level. Source checkouts also use tasks directly.
        var roots = new List<string>();
        void Add(string directory, params string[] segments)
        {
            foreach (string segment in segments)
            {
                directory = Path.Combine(directory, segment);
                if (!Directory.Exists(directory)) return;
                Require((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0, "任务目录不能是链接。");
            }
            roots.Add(directory);
        }
        Add(root, "A7R5Studio", "tasks");
        Add(root, "tasks");
        Add(root, "A7R5-Studio", "A7R5Studio", "tasks");
        if (roots.Count == 0) roots.Add(root);
        var jobs = roots.SelectMany(directory => Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
            .Where(MatchName).OrderByDescending(p => Path.GetFileName(p), StringComparer.Ordinal).ToArray();
        Require(allowEmpty || jobs.Length > 0, "未找到可识别的 v1.0 任务。请选择 A7R5 Studio 文件夹或其中的 tasks 目录。");
        return jobs;
    }

    public static StudioStep CheckJob(string folder)
    {
        Require((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0, "当前任务是目录链接，无法核实。");
        var result = Check(Path.Combine(folder, "result.json"));
        Require((result == StudioStep.Prepared) == folder.EndsWith("-trust", StringComparison.Ordinal),
            "任务类型与文件夹不匹配，请检查原任务。");
        return result;
    }

    public static StudioStep Check(string file)
    {
        Require(string.Equals(Path.GetFileName(file), "result.json", StringComparison.OrdinalIgnoreCase),
            "选择任务子目录的 result.json。backup-manifest.json 仅记录备份。");
        PlainFile(file);
        Require(new FileInfo(file).Length is > 0 and <= 4_194_304, "回执大小异常。");
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;
        Require(root.ValueKind == JsonValueKind.Object && Flag(root, "device_IO") && Flag(root, "simulation", false),
            "这不是可识别的实机回执。请核对记录来源。");
        Require(Flag(root, "task_complete") && Flag(root, "can_replug") &&
            (!root.TryGetProperty("error", out var error) || error.ValueKind == JsonValueKind.Null),
            "任务结果不明或未完成。请保留原连接和任务目录，勿重做或继续卡刷。");
        var report = root.GetProperty("report");
        if (root.ReadField("kind") == "update")
        {
            Require(Flag(root, "force_install", false) && Flag(report, "complete_partition_readback_verified"),
                "没有找到常规准备任务的完整读回记录。请核对原任务，勿重复操作。");
            return StudioStep.Prepared;
        }
        Require(root.ReadField("kind") == "backup" && Flag(root, "backup_complete") && Flag(report, "capture_verified")
             && root.ReadField("backup_relative") == "session/partition1.logical.bin",
            "缺少完整的更新器备份记录。");
        // Read only the fixed sibling file. Never follow arbitrary paths from the receipt.
        string folder = Path.Combine(Path.GetDirectoryName(file)!, "session");
        Require(Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0,
            "请保留原 session 目录。");
        string backup = Path.Combine(folder, "partition1.logical.bin");
        PlainFile(backup);
        using var input = File.OpenRead(backup);
        Require(input.Length == 25_100_288 && Convert.ToHexString(SHA256.HashData(input))
            .Equals(root.ReadField("backup_sha256"), StringComparison.OrdinalIgnoreCase), "备份长度或 SHA-256 与回执不符。");
        return root.ReadField("trust_state") switch
        {
            "original" => StudioStep.Backup,
            "installed" => StudioStep.AlreadyPrepared,
            _ => throw new InvalidDataException("备份内容与已知更新环境不匹配。请停止。")
        };
    }
}

