using System.Text.Json;
using System.Text.RegularExpressions;

namespace A7R5Toolbox;

// A display-only interpretation of v1.0 backup/result.json. Never export any raw log text.
internal sealed record BackupFailure(string Description, string Feedback)
{
    private const string ReadError = "FileResultError: 读取文件失败：元数据查询失败，不能据此判断文件不存在（0x10000006）；路径：/etc/ld.so.preload";
    private static readonly Regex Frame = new(
        """^[ \t]*File "(?:[^"\r\n]*[\\/])?capture_operation\.py", line ([0-9]+), in [^\r\n]+""",
        RegexOptions.Multiline | RegexOptions.NonBacktracking);
    private static readonly Regex Label = new(
        """\bread\(['"](preload-[a-z-]+)['"]""", RegexOptions.NonBacktracking);

    private static JsonElement Field(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var field) ? field : default;
    private static string? Text(JsonElement obj, string key) =>
        Field(obj, key) is { ValueKind: JsonValueKind.String } field ? field.GetString() : null;
    private static bool MatchesIfPresent(JsonElement obj, string key, bool flag) =>
        Field(obj, key).ValueKind is JsonValueKind.Undefined ||
        Field(obj, key).ValueKind == (flag ? JsonValueKind.True : JsonValueKind.False);

    private static bool Zero(JsonElement obj, string key) =>
        Field(obj, key) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) && n == 0;

    private static BackupFailure Describe(string phase, string note, int? line = null) =>
        new(Lang.F("BackupFailure.Describe.1", Lang.Message(phase), note),
            Lang.F("BackupFailure.Describe.2", Lang.Message(phase)) + (line.HasValue ? $"（{line}）。" : Lang.Get("BackupFailure.Describe.3")));

    internal static BackupFailure? FromReceipt(JsonElement raw)
    {
        var report = Field(raw, "report");
        if (Text(raw, "kind") != "backup" || Field(raw, "task_complete").ValueKind != JsonValueKind.False
            || Text(report, "failure") != ReadError
            || (Text(raw, "error") is string error && error != ReadError)) return null;

        var unknown = Describe(Lang.Get("BackupFailure.FromReceipt.1"), Lang.Get("BackupFailure.FromReceipt.2"));
        var attempts = Field(report, "fixed_writes_attempted");
        var partition = Field(report, "partition_writes");
        if (attempts.ValueKind != JsonValueKind.Number || !attempts.TryGetInt32(out int writes)
            || (partition.ValueKind != JsonValueKind.Undefined &&
                (partition.ValueKind != JsonValueKind.Number || !partition.TryGetInt32(out var n) || n != 0))
            || !MatchesIfPresent(raw, "simulation", false) || !MatchesIfPresent(raw, "device_IO", true)
            || !MatchesIfPresent(raw, "can_replug", false)) return unknown;

        var cleanup = Text(report, "capture_cleanup_state");
        var phase = (Text(report, "upload_stage"), cleanup, writes) switch
        {
            ("not_started", "not_started", 0) => "备份前检查",
            ("complete", "not_started", 2) => "备份后复核",
            ("complete", "failed", 2 or 4) when Field(report, "backup_persisted").ValueKind == JsonValueKind.True => "备份清理",
            _ => null
        };
        if (phase == null || !MatchesIfPresent(raw, "backup_complete", cleanup == "failed")
            || !MatchesIfPresent(report, "upload_complete", writes > 0)
            || !MatchesIfPresent(report, "backup_persisted", cleanup == "failed")
            || !MatchesIfPresent(report, "capture_verified", cleanup == "failed")) return unknown;

        // The two checks before collection have identical counters. Only a matching
        // capture_operation.py frame can distinguish them. Ignore helper frames.
        var stack = Text(report, "failure_traceback") ?? "";
        int line = 0;
        foreach (Match frame in Frame.Matches(stack))
        {
            if (!int.TryParse(frame.Groups[1].Value, out var current) || current is not (97 or 100 or 154 or 171 or 189)) continue;
            if (line != 0) return unknown;
            line = current;
        }
        if (line == 0 || partition.ValueKind == JsonValueKind.Undefined ||
            (cleanup == "failed" && Field(report, "capture_verified").ValueKind != JsonValueKind.True))
            return Describe(phase, Lang.Get("BackupFailure.FromReceipt.3"));

        (string? Tag, string Name, string Note) site = (phase, writes, line) switch
        {
            ("备份前检查", 0, 97) => ("preload-before", Lang.Get("BackupFailure.FromReceipt.4"), Lang.Get("BackupFailure.FromReceipt.5")),
            ("备份前检查", 0, 100) => ("preload-repeat", Lang.Get("BackupFailure.FromReceipt.6"), Lang.Get("BackupFailure.FromReceipt.7")),
            ("备份后复核", 2, 154) => ("preload-after", Lang.Get("BackupFailure.FromReceipt.8"), Lang.Get("BackupFailure.FromReceipt.9")),
            ("备份清理", 2, 171) => ("preload-before-cleanup", Lang.Get("BackupFailure.FromReceipt.10"), Lang.Get("BackupFailure.FromReceipt.11")),
            ("备份清理", 4, 189) => ("preload-after-cleanup", Lang.Get("BackupFailure.FromReceipt.12"), Lang.Get("BackupFailure.FromReceipt.13")),
            _ => (null, "", "")
        };
        if (site.Tag == null) return unknown;
        foreach (Match label in Label.Matches(stack))
            if (label.Groups[1].Value != site.Tag) return unknown;
        if (line == 97 && Zero(report, "trigger_attempts")
            && Field(report, "camera_file_write_commands_sent").ValueKind == JsonValueKind.False
            && Field(report, "preload_written").ValueKind == JsonValueKind.False
            && Field(report, "loader_upload_attempted").ValueKind == JsonValueKind.False
            && Field(report, "service_start_requested").ValueKind == JsonValueKind.True
            && Zero(report, "service_stop_attempts") && Text(report, "service_stop_result") == "not_attempted"
            && Field(report, "recovery_required").ValueKind == JsonValueKind.True
            && MatchesIfPresent(raw, "USB_recovered", false))
            return new(Lang.Get("BackupFailure.FromReceipt.14")
                + Lang.Get("BackupFailure.FromReceipt.15"),
                Lang.Get("BackupFailure.FromReceipt.16"));
        return Describe(site.Name, site.Note, line);
    }
}
