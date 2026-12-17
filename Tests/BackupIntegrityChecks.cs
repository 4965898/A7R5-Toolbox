using System.Security.Cryptography;
using System.Text.Json;
using A7R5Toolbox;

internal static class BackupIntegrityChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Environment.CurrentDirectory, ".copy-check-" + Guid.NewGuid().ToString("N"));
        var flow = new InstallFlow(root, "unused");
        var job = Path.Combine(flow.Tasks, "20261217-120000-deadbeef");
        var backup = Path.Combine(job, "backup");
        var session = Path.Combine(backup, "session");
        var started = Path.Combine(job, "STARTED");
        var receipt = Path.Combine(backup, "result.json");
        var request = Path.Combine(job, "request.json");
        var summary = Path.Combine(job, "summary.json");
        var image = Path.Combine(session, "partition1.logical.bin");
        const int length = 25_100_288;
        static bool Rejected(Action call)
        {
            try { call(); return false; }
            catch (InvalidDataException) { return true; }
        }
        try
        {
            Directory.CreateDirectory(session);
            Directory.CreateDirectory(started);
            File.WriteAllText(request, """{"action":"install"}""");
            File.WriteAllText(summary, """{"state":"incomplete","stage":"backup","task_complete":false,"device_IO":true,"can_replug":false}""");
            using (var file = File.Create(image)) file.SetLength(length);
            string digest;
            using (var input = File.OpenRead(image)) digest = Convert.ToHexStringLower(SHA256.HashData(input));
            void Record(bool saved = true, string path = "session/partition1.logical.bin",
                string? captureDigest = null, bool simulated = false, string kind = "backup")
            {
                File.WriteAllText(receipt, JsonSerializer.Serialize(new
                {
                    kind, simulation = simulated, device_IO = true, task_complete = false,
                    backup_complete = true, can_replug = false, error = "cleanup failed",
                    backup_relative = path, backup_sha256 = digest,
                    report = new
                    {
                        capture_verified = true, backup_persisted = saved, capture_cleanup_state = "failed",
                        capture_cleanup_verified = false, capture_sha256 = captureDigest ?? digest, capture_bytes = length
                    }
                }));
            }
            Record();
            string before = File.ReadAllText(receipt);
            check(StudioReceipt.HasSavedCopy(receipt) && StudioReceipt.VerifySavedCopy(receipt).Contains("安装仍暂停"),
                "清理失败后仅能核对已落盘副本");
            check(Rejected(() => StudioReceipt.Check(receipt)) && flow.Interrupted && File.ReadAllText(receipt) == before,
                "副本完整不改回执、不确认安装、不解除暂停");
            Record(saved:false);
            check(!StudioReceipt.HasSavedCopy(receipt) && Rejected(() => StudioReceipt.VerifySavedCopy(receipt)),
                "尚未保存的备份不能核对");
            Record(captureDigest:new string('0',64));
            check(!StudioReceipt.HasSavedCopy(receipt), "拒绝采集摘要与本机回执冲突");
            Record(path:"../other/partition1.logical.bin");
            check(Rejected(() => StudioReceipt.VerifySavedCopy(receipt)), "副本核对不跟随回执提供的其他路径");
            Record(simulated:true);
            check(!StudioReceipt.HasSavedCopy(receipt), "拒绝模拟回执");
            Record(kind:"update");
            check(!StudioReceipt.HasSavedCopy(receipt), "安装回执不作为副本凭证");
            Record();
            using (var file = File.OpenWrite(image)) file.WriteByte(1);
            check(Rejected(() => StudioReceipt.VerifySavedCopy(receipt)), "清理失败的副本单字节损坏可检出");
            using (var file = File.OpenWrite(image)) file.SetLength(length - 1);
            check(Rejected(() => StudioReceipt.VerifySavedCopy(receipt)), "拒绝被截断的副本");
            File.Delete(image);
            check(!StudioReceipt.HasSavedCopy(receipt), "副本已丢失时不显示核对入口");
        }
        finally
        {
            foreach (var file in new[] { image, receipt, request, summary }) File.Delete(file);
            foreach (var folder in new[] { started, session, backup, job, flow.Tasks, root })
                if (Directory.Exists(folder)) Directory.Delete(folder);
        }
    }
}
