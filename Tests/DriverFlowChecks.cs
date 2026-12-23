using A7R5Toolbox;

internal static class DriverFlowChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "a7r5-driverflow-" + Guid.NewGuid().ToString("N"));
        try
        {
            var flow = new InstallFlow(root, "unused");
            var job = Path.Combine(flow.DriverJobs, "job");
            Directory.CreateDirectory(Path.Combine(job, "STARTED"));
            check(flow.DriverBusy && flow.Blocked(null), "驱动任务 STARTED 是目录：算运行中");
            File.WriteAllText(Path.Combine(job, "summary.json"), "{}");
            check(!flow.DriverBusy && !flow.Blocked(null), "驱动任务有回执后不再算忙碌");

            string MakeOld(string name, string summary = """{"state":"incomplete","stage":"backup","device_IO":true,"can_replug":false,"task_complete":false}""")
            {
                var folder = Path.Combine(flow.Tasks, name);
                Directory.CreateDirectory(Path.Combine(folder, "STARTED"));
                Directory.CreateDirectory(Path.Combine(folder, "backup"));
                File.WriteAllText(Path.Combine(folder, "request.json"), """{"action":"install","camera":"CameraA"}""");
                File.WriteAllText(Path.Combine(folder, "summary.json"), summary);
                File.WriteAllText(Path.Combine(folder, "backup", "keep.txt"), "backup");
                return folder;
            }

            // Old failed install task: stopped at backup, no update directory.
            var old = MakeOld("old-backup");
            var loaded = InstallJob.Load(old);
            check(loaded is { Unresolved: true, CanArchiveForRetry: true } && flow.Blocked("CameraA"),
                "旧备份未进写入：可归档重试但当前仍阻止");
            int moved = flow.ArchiveForRetry(new[] { loaded! }, "ready");
            var archivedBatch = Directory.GetDirectories(flow.Archive, "retry-*").Single();
            check(moved == 1 && !Directory.Exists(old) &&
                  File.Exists(Path.Combine(archivedBatch, "old-backup", "backup", "keep.txt")) &&
                  File.Exists(Path.Combine(archivedBatch, "old-backup", "retry-archive.json")) &&
                  !flow.Blocked("CameraA"), "旧任务整批移入归档并保留备份；阻止解除");

            // Evidence of a write attempt must never become retry-safe.
            var written = Path.Combine(flow.Tasks, "old-written");
            Directory.CreateDirectory(Path.Combine(written, "STARTED"));
            Directory.CreateDirectory(Path.Combine(written, "update"));
            File.WriteAllText(Path.Combine(written, "request.json"), """{"action":"install","camera":"CameraA"}""");
            File.WriteAllText(Path.Combine(written, "summary.json"),
                """{"state":"incomplete","stage":"update","device_IO":true,"write_result_unknown":true,"can_replug":false}""");
            var bad = InstallJob.Load(written);
            check(bad is { Unresolved: true, CanArchiveForRetry: false }, "有 update 写入证据：不可归档重试");
            try
            {
                flow.ArchiveForRetry(new[] { bad! }, "ready");
                check(false, "有写入证据的旧任务应拒绝归档");
            }
            catch (InvalidDataException) { check(true, "有写入证据的旧任务拒绝归档"); }

            // A missing/unreadable summary is unknown, not eligible.
            var unknown = Path.Combine(flow.Tasks, "old-unknown");
            Directory.CreateDirectory(Path.Combine(unknown, "STARTED"));
            File.WriteAllText(Path.Combine(unknown, "request.json"), """{"action":"install","camera":"CameraA"}""");
            var unknownJob = InstallJob.Load(unknown);
            check(unknownJob is { Unresolved: true, CanArchiveForRetry: false }, "缺少回执的旧任务：不可自动归档");

            // Missing summary fields are unknown evidence, not permission.
            var partial = MakeOld("old-partial",
                """{"state":"incomplete","stage":"backup","task_complete":false}""");
            var partialJob = InstallJob.Load(partial);
            check(partialJob is { Unresolved: true, CanArchiveForRetry: false }, "旧回执缺字段：不可自动归档");

            // A mid-batch failure must restore tasks already staged.
            var first = MakeOld("rollback-one");
            var second = MakeOld("rollback-two");
            var firstJob = InstallJob.Load(first)!;
            var secondJob = InstallJob.Load(second)!;
            int batchesBefore = Directory.GetDirectories(flow.Archive, "retry-*").Length;
            try
            {
                flow.ArchiveForRetry(new[] { firstJob, secondJob }, "ready",
                    (from, to) =>
                    {
                        if (Path.GetFileName(to) == "rollback-two") throw new IOException("simulated move failure");
                        Directory.Move(from, to);
                    });
                check(false, "模拟中途失败应抛出");
            }
            catch (IOException)
            {
                check(Directory.Exists(first) && Directory.Exists(second) &&
                      Directory.GetDirectories(flow.Archive, "retry-*").Length == batchesBefore &&
                      !Directory.GetDirectories(flow.Archive, ".retry-staging-*").Any(),
                    "批量归档中途失败：已移动任务恢复原目录");
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
