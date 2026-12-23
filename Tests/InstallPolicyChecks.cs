using A7R5Toolbox;

internal static class InstallPolicyChecks
{
    private static InstallJob OldJob(string root, string name, string? camera, string current = "4.00",
        string? summary = null, bool update = false) =>
        OldJobAt(Path.Combine(root, "InstallTasks", name), camera, current, summary, update);

    private static InstallJob OldJobAt(string folder, string? camera, string current = "4.00",
        string? summary = null, bool update = false)
    {
        Directory.CreateDirectory(Path.Combine(folder, "STARTED"));
        Directory.CreateDirectory(Path.Combine(folder, "backup"));
        if (update) Directory.CreateDirectory(Path.Combine(folder, "update"));
        File.WriteAllText(Path.Combine(folder, "request.json"),
            System.Text.Json.JsonSerializer.Serialize(new { action = "install", camera, current }));
        File.WriteAllText(Path.Combine(folder, "summary.json"),
            summary ?? """{"state":"incomplete","stage":"backup","device_IO":true,"can_replug":false,"task_complete":false}""");
        File.WriteAllText(Path.Combine(folder, "backup", "keep.txt"), "backup");
        return InstallJob.Load(folder) ?? throw new InvalidOperationException("fixture did not load");
    }

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "a7r5-policy-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "InstallTasks"));
            var a = OldJob(root, "20261223-081500-aaaa1111", "A");
            var b = OldJob(root, "20261223-081500-bbbb2222", "B");
            var u = OldJob(root, "20261223-081500-cccc3333", null);
            var all = new[] { a, b, u };
            check(!InstallTaskPolicy.CanArchive(all, "A"),
                "选中 A 时混入未关联任务：停止归档");
            check(InstallTaskPolicy.CanArchive(new[] { a, b }, "A") &&
                  InstallTaskPolicy.ConfirmedFor(new[] { a, b }, "A").Single().Folder == a.Folder,
                "选中 A：只允许归档已确认属于 A 的任务");
            check(!InstallTaskPolicy.CanArchive(new[] { a, b }, null) &&
                  InstallTaskPolicy.Reminders(new[] { a, b }, null).Length == 2,
                "未选机身 A+B：保留提醒但不归档");
            check(InstallTaskPolicy.Reminders(all, "A").Length == 2 &&
                  InstallTaskPolicy.Reminders(all, "A").Any(job => job.IsUnowned) &&
                  !InstallTaskPolicy.Reminders(all, "A").Any(job => job.Camera == "B"),
                "提醒保留未关联记录，其他相机单列");

            var four = new[]
            {
                OldJob(root, "20261223-090000-1111aaaa", "A"),
                OldJob(root, "20261223-090000-2222bbbb", "A"),
                OldJob(root, "20261223-090000-3333cccc", "A"),
                OldJob(root, "20261223-090000-4444dddd", "A"),
            };
            check(four.Select(job => job.ShortId).Distinct().Count() == 4 &&
                  InstallTaskPolicy.CanArchive(four, "A"),
                "同一分钟四条任务：短编号各不相同，仍可逐条核对");
            string longAlias = "这是一台名字非常非常长而且容易混淆的 A7R V 备用相机 " + new string('X', 60);
            var longName = OldJob(root, "20261223-100000-5555eeee", longAlias);
            check(longName.IsConfirmedFor(longAlias) && !longName.IsConfirmedFor("A") &&
                  InstallTaskPolicy.CanArchive(new[] { longName }, longAlias),
                "长别名：完整匹配归属，不截断");
            var completed = new InstallJob(Path.Combine(root, "completed"), "A", "准备完成", "", false);
            check(completed.IsAssociatedWith("A") && !completed.IsConfirmedFor("A") &&
                  !completed.IsUnowned, "已完成记录仍按别名正确显示归属");
            check(Lang.Get("InstallFlow.ArchiveForRetry.8") != Lang.Get("InstallFlow.ArchiveForRetry.5"),
                  "范围变化提示与归档位置提示不是同一条文案");

            // Default summary is built only from allow-listed fields.
            var secret = OldJob(root, "20261223-110000-SecretDir", "AliasSecret", "4.00",
                """{"state":"incomplete","stage":"backup","device_IO":true,"can_replug":false,"task_complete":false,"message":"C:\\Users\\SecretUser\\Documents\\serial:SN123","error":"C:\\Secret\\raw"}""");
            string summary = InstallShare.Summary(secret, "AliasSecret");
            check(summary.Contains("4.00") && summary.Contains("2026-12-23 11:00") &&
                  !summary.Contains("AliasSecret") && !summary.Contains("SecretUser") &&
                  !summary.Contains("SecretDir") && !summary.Contains("SN123") &&
                  !summary.Contains("C:\\"),
                "默认问题摘要：含版本/时间，不含别名/路径/目录/序列号");
            check(summary.Contains(Lang.Get("InstallShare.WriteNoStageRecorded")) &&
                  !summary.Contains(Lang.Get("InstallShare.WriteUnknown")),
                "未进入写入的记录：明确“实际是否写入仍未知”");
            var uncertain = OldJob(root, "20261223-110500-6666ffff", "AliasSecret", "bad-version",
                """{"state":"incomplete","stage":"update","device_IO":true,"can_replug":false,"task_complete":false,"write_result_unknown":true,"message":"C:\\Users\\SecretUser\\raw"}""",
                update: true);
            string unknown = InstallShare.Summary(uncertain, "AliasSecret");
            check(unknown.Contains(Lang.Get("InstallShare.WriteUnknown")) &&
                  unknown.Contains(Lang.Get("InstallShare.Unknown")) &&
                  !unknown.Contains("bad-version") && !unknown.Contains("AliasSecret") &&
                  !unknown.Contains("SecretUser"),
                "未知/写入不明记录：固定未知文案，不误报未写入");
            check(InstallShare.Time(new InstallJob(Path.Combine(root, "SecretDir-name"), "", "", "", true)) ==
                  Lang.Get("InstallShare.Unknown"),
                "目录名异常时摘要时间使用固定未知值");

            // Archive final-move failure: tasks must be verified back at source.
            var finalFlow = new InstallFlow(root + "-final", "unused");
            var finalRoot = Path.GetDirectoryName(finalFlow.Tasks)!;
            var finalJobs = new[]
            {
                OldJob(finalRoot, "final-one", "A"),
                OldJob(finalRoot, "final-two", "A"),
            };
            int batchesBefore = Directory.Exists(finalFlow.Archive)
                ? Directory.GetDirectories(finalFlow.Archive, "retry-*").Length : 0;
            try
            {
                finalFlow.ArchiveForRetry(finalJobs, "ready",
                    (from, to) =>
                    {
                        if (Path.GetFileName(from).StartsWith(".retry-staging-"))
                            throw new IOException("simulated final move failure");
                        Directory.Move(from, to);
                    });
                check(false, "最终移动失败应抛出");
            }
            catch (IOException error)
            {
                int batchesAfter = Directory.Exists(finalFlow.Archive)
                    ? Directory.GetDirectories(finalFlow.Archive, "retry-*").Length : 0;
                check(Directory.Exists(finalJobs[0].Folder) && Directory.Exists(finalJobs[1].Folder) &&
                      batchesAfter == batchesBefore &&
                      !Directory.GetDirectories(finalFlow.Archive, ".retry-staging-*").Any() &&
                      error.Message == Lang.Get("InstallFlow.ArchiveForRetry.3"),
                    "最终移动失败：逐条核实已回原位，不声称部分归档");
            }

            // Partial rollback failure: never report "all restored".
            var partialFlow = new InstallFlow(root + "-partial", "unused");
            var partialRoot = Path.GetDirectoryName(partialFlow.Tasks)!;
            var partialJobs = new[]
            {
                OldJob(partialRoot, "partial-one", "A"),
                OldJob(partialRoot, "partial-two", "A"),
            };
            try
            {
                partialFlow.ArchiveForRetry(partialJobs, "ready",
                    (from, to) =>
                    {
                        if (Path.GetFileName(to) == "partial-two") throw new IOException("simulated mid-batch failure");
                        Directory.Move(from, to);
                    },
                    (from, to) => throw new IOException("simulated rollback failure"));
                check(false, "部分回滚失败应抛出");
            }
            catch (IOException error)
            {
                check(!Directory.Exists(partialJobs[0].Folder) &&
                      Directory.Exists(partialJobs[1].Folder) &&
                      error.Message == Lang.Get("InstallFlow.ArchiveForRetry.4") + "partial-one（" +
                          Lang.Get("InstallFlow.ArchiveForRetry.5") + "）",
                    "部分回滚失败：逐条报告仍在暂存位置，不误报全部恢复");
                var staged = partialFlow.Records().Where(job => job.IsStagedForRollback).ToArray();
                check(staged.Length == 1 && staged[0].IsConfirmedFor("A") &&
                      !staged[0].CanArchiveForRetry,
                    "回滚失败留在暂存的任务仍进入提醒，但不能再次归档");
            }

            // A denied staging folder must not hide its own reminder or later
            // readable staging folders; each staging folder is handled separately.
            var accessRoot = root + "-staging-access";
            var accessFlow = new InstallFlow(accessRoot, "unused");
            var deniedStaging = Path.Combine(accessFlow.Archive, ".retry-staging-denied");
            OldJobAt(Path.Combine(deniedStaging, "staged-denied"), "A");
            var okStaging = Path.Combine(accessFlow.Archive, ".retry-staging-ok");
            OldJobAt(Path.Combine(okStaging, "staged-ok"), "A");
            var readable = new InstallFlow(accessRoot, "unused", staging =>
            {
                if (Path.GetFileName(staging) == ".retry-staging-denied")
                    throw new UnauthorizedAccessException("simulated denied staging folder");
                return Directory.EnumerateDirectories(staging);
            });
            var readRecords = readable.Records().ToArray();
            check(readRecords.Any(job => job.Unreadable && !job.CanArchiveForRetry &&
                      job.Folder.EndsWith(".retry-staging-denied", StringComparison.Ordinal)),
                "暂存目录拒绝访问：保留无法核实的异常提醒并禁止归档");
            check(readRecords.Any(job => !job.Unreadable && job.Folder.EndsWith("staged-ok", StringComparison.Ordinal)),
                "第一个暂存目录不可读时，第二个正常暂存任务仍被列出");
            check(readable.Blocked("A"), "暂存目录不可读提醒继续阻止下一步");
            var emptyStaging = Path.Combine(accessFlow.Archive, ".retry-staging-empty-task");
            Directory.CreateDirectory(Path.Combine(emptyStaging, "unloadable-task"));
            var childFail = readable.Records().Any(job => job.Unreadable &&
                job.Folder.EndsWith("unloadable-task", StringComparison.Ordinal));
            check(childFail, "暂存目录内无法读取的任务不静默丢弃");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(root + "-final")) Directory.Delete(root + "-final", true);
            if (Directory.Exists(root + "-partial")) Directory.Delete(root + "-partial", true);
            if (Directory.Exists(root + "-staging-access")) Directory.Delete(root + "-staging-access", true);
        }
    }
}
