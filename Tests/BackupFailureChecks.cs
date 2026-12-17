using System.Text.Json;
using A7R5Toolbox;

internal static class BackupFailureChecks
{
    public static void Run(Action<bool, string> check)
    {
        const string error = "FileResultError: 读取文件失败：元数据查询失败，不能据此判断文件不存在（0x10000006）；路径：/etc/ld.so.preload";
        static string Trace(int line, string label) =>
            $"  File \"C:\\Users\\隐私样例\\capture_operation.py\", line {line}, in check\r\n    read('{label}',path)\r\n"
            + "  File \"capture_operation.py\", line 88, in read\r\n";
        static BackupFailure? Analyze(string stack, object? count, bool saved = false, string failure = error,
            string kind = "backup", bool complete = false, bool? verified = null, int partitionWrites = 0)
        {
            var raw = JsonSerializer.SerializeToElement(new {
                kind, task_complete = complete, backup_complete = saved, device_IO = true, simulation = false,
                can_replug = false, error = failure, baseline = "隐私样例",
                report = new {
                    failure, failure_traceback = stack, fixed_writes_attempted = count, partition_writes = partitionWrites,
                    upload_stage = count is 0 ? "not_started" : "complete",
                    capture_cleanup_state = saved ? "failed" : "not_started",
                    backup_persisted = saved, capture_verified = verified ?? saved
                }
            });
            return BackupFailure.FromReceipt(raw);
        }
        foreach (var (line, label, attempts, name) in new[] {
            (97, "preload-before", 0, "首次读取"),
            (100, "preload-repeat", 0, "备份前复查"),
            (154, "preload-after", 2, "接收后复核"),
            (171, "preload-before-cleanup", 2, "清理前复查"),
            (189, "preload-after-cleanup", 4, "清理后复查")
        })
        {
            var result = Analyze(Trace(line, label), attempts, line >= 171);
            check(result != null && result.Description.Contains(name) && result.Feedback.Contains($"（{line}）")
                && !result.ToString().Contains("隐私样例"), "旧回执定位及反馈脱敏 " + name);
        }
        string first = Trace(97, "preload-before");
        // Only the relevant status flags from a first-read failure. No user paths or identifiers.
        BackupFailure? FirstRead(int stops = 0, bool wrote = false)
        {
            var report = new {
                failure = error, failure_traceback = first, fixed_writes_attempted = 0, partition_writes = 0,
                upload_stage = "not_started", upload_complete = false, capture_cleanup_state = "not_started",
                camera_file_write_commands_sent = wrote, preload_written = false, trigger_attempts = 0,
                loader_upload_attempted = false, service_start_requested = true, service_stop_attempts = stops,
                service_stop_result = "not_attempted", recovery_required = true, communication_verified = false
            };
            return BackupFailure.FromReceipt(JsonSerializer.SerializeToElement(new {
                kind = "backup", task_complete = false, error, report, USB_recovered = false, device_IO = true
            }));
        }
        var interrupted = FirstRead();
        check(interrupted?.Description.Contains("普通 USB 状态待确认") == true
            && interrupted.Feedback.Contains("未尝试退出") && interrupted.Feedback.Contains("写入均为零")
            && !interrupted.ToString().Contains("隐私样例"), "首次读取异常明确区分无写入和未尝试退出服务");
        check(FirstRead(1)?.Feedback.Contains("未尝试退出") == false
            && FirstRead(wrote: true)?.Feedback.Contains("写入均为零") == false,
            "退出和写入标记有矛盾时不提供确定结论");
        check(Analyze("", 0)?.Description.StartsWith("备份前检查") == true &&
              Analyze("", 0)?.Feedback.Contains("首次读取") == false, "没有调用栈时不区分首次和复查");
        check(new[] { Analyze(first, null), Analyze(first, "0"), Analyze(first, 2),
              Analyze(first, 0, partitionWrites: 1), Analyze(Trace(189, "preload-after-cleanup"), 4, true, verified: false),
              Analyze(Trace(97, "preload-before-cleanup"), 0), Analyze(first + Trace(100, "preload-repeat"), 0) }
              .All(x => x?.Description.StartsWith("备份流程") == true), "字段异常、栈与阶段矛盾时不推断");
        check(Analyze(first, 0, failure: error.Replace("ld.so.preload", "other")) == null
              && Analyze(first, 0, kind: "update") == null && Analyze(first, 0, complete: true) == null
              && BackupFailure.FromReceipt(default) == null, "不接管其他错误、更新、完成及无效回执");
    }
}
