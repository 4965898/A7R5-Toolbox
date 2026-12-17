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
        new($"{phase}时无法读取机身预加载配置（0x10000006）。{note}",
            $"A7R5 备份 0x10000006，{phase}失败" + (line.HasValue ? $"（{line}）。" : "，具体读取步骤待核实。"));

    internal static BackupFailure? FromReceipt(JsonElement raw)
    {
        var report = Field(raw, "report");
        if (Text(raw, "kind") != "backup" || Field(raw, "task_complete").ValueKind != JsonValueKind.False
            || Text(report, "failure") != ReadError
            || (Text(raw, "error") is string error && error != ReadError)) return null;

        var unknown = Describe("备份流程", "回执信息不全或相互矛盾，无法确认具体步骤。");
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
            return Describe(phase, "无法进一步定位读取步骤。");

        (string? Tag, string Name, string Note) site = (phase, writes, line) switch
        {
            ("备份前检查", 0, 97) => ("preload-before", "首次读取", "无法确定文件是否存在。"),
            ("备份前检查", 0, 100) => ("preload-repeat", "备份前复查", "第一次读取已成功。"),
            ("备份后复核", 2, 154) => ("preload-after", "接收后复核", "先前读取已成功，备份完整性尚未确认。"),
            ("备份清理", 2, 171) => ("preload-before-cleanup", "清理前复查", "已保存本地副本，清理尚未确认。"),
            ("备份清理", 4, 189) => ("preload-after-cleanup", "清理后复查", "已保存本地副本，清理结果尚未核实。"),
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
            return new("首次读取机身预加载配置失败（0x10000006）。无法判断文件是否存在。"
                + "尚未开始读取更新器，未发送文件写入命令。已请求进入服务模式，未尝试退出，普通 USB 状态待确认。",
                "A7R5 备份 0x10000006，首次读取失败（97），文件和分区写入均为零，未尝试退出服务模式。");
        return Describe(site.Name, site.Note, line);
    }
}
