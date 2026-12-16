using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

// No stale lock marker: Windows releases the open handle if the UI exits.
// STARTED and the original transaction receipts remain the history after a crash.
internal static class OperationLease
{
    public static FileStream Acquire(string root)
    {
        Directory.CreateDirectory(root);
        try
        {
            return File.Open(Path.Combine(root, "Toolbox.operation"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33)
        {
            throw new IOException("另一个窗口正在执行任务。请等待该任务结束，勿重复操作。", e);
        }
    }
}

internal sealed record InstallJob(string Folder, string Camera, string Stage, string Message, bool Unresolved)
{
    public bool Affects(string? camera) => Unresolved &&
        (string.IsNullOrWhiteSpace(camera) || string.IsNullOrWhiteSpace(Camera) || Camera == camera);
    public string Description => $"{Path.GetFileName(Folder)}   ·   {(Camera.Length == 0 ? "未关联机身" : Camera)}   ·   {Stage}";
    public bool HasBackup => File.Exists(Path.Combine(Folder,"backup","result.json"));
    public StudioStep VerifyBackup()
    {
        var dir = Path.Combine(Folder, "backup");
        Plain(Folder); Plain(dir);
        var state = StudioReceipt.Check(Path.Combine(dir, "result.json"));
        if (state == StudioStep.Prepared) throw new InvalidDataException("这不是备份回执。");
        return state;
    }
    private static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("任务目录或文件为链接，无法核实。");
    }
    private static JsonElement Read(string path)
    {
        Plain(path);
        if (new FileInfo(path).Length is <= 0 or > 4194304) throw new InvalidDataException("回执大小异常。");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }
    private static bool Flag(JsonElement doc, string key, bool expected = true) =>
        doc.TryGetProperty(key, out var v) && v.ValueKind == (expected ? JsonValueKind.True : JsonValueKind.False);

    // 0.8.0 discarded device_IO=false on early failure. Accept original evidence
    // only for a stopped backup with no update folder or an explicitly safe exit.
    private static bool SafeLegacyStop(string folder, string stage)
    {
        if (stage is not ("backup" or "manifest" or "continuity") || Directory.Exists(Path.Combine(folder,"update"))) return false;
        var dir = Path.Combine(folder, "backup");
        Plain(dir);
        var raw = Read(Path.Combine(dir, "result.json"));
        if (raw.TextOf("kind") != "backup" || !Flag(raw,"can_replug")) return false;
        if (Flag(raw,"device_IO",false) && Flag(raw,"task_complete",false) &&
            !Path.Exists(Path.Combine(dir,"ATTEMPT_LOCK"))) return true;
        return Flag(raw,"device_IO") && Flag(raw,"simulation",false) && Flag(raw,"task_complete")
            && Flag(raw,"backup_complete") && Flag(raw,"USB_recovered") && raw.TextOf("recovery_error") == ""
            && raw.TextOf("error") == "";
    }
    public static InstallJob? Load(string folder)
    {
        string camera = "";
        bool started = Directory.Exists(Path.Combine(folder,"STARTED"));
        InstallJob Unknown() => new(folder, camera, "结果待核实", "缺少完整回执。请保留任务和备份，勿继续安装。", true);
        try
        {
            Plain(folder);
            var request = Read(Path.Combine(folder,"request.json"));
            var action = request.TextOf("action");
            if (action is "info" or "probe") return null;
            if (action != "install") return started ? Unknown() : null;
            camera = request.TextOf("camera");
            var assignment = Path.Combine(folder, "local-camera.json");
            if (camera.Length == 0 && File.Exists(assignment)) camera = Read(assignment).TextOf("camera");
            if (!started) return new(folder, camera, "未启动", "尚未启动或已取消管理员确认。", false);
            var result = Read(Path.Combine(folder,"summary.json"));
            var state = result.TextOf("state");
            var stage = result.TextOf("stage");
            var message = result.TextOf("message");
            bool update = Directory.Exists(Path.Combine(folder, "update")) || stage == "update" || Flag(result,"write_result_unknown");
            if (Flag(result,"task_complete") && Flag(result,"device_IO") && state == "prepared"
                && !Flag(result,"write_result_unknown") && Flag(result,"can_replug"))
                return new(folder,camera,"准备完成",message,false);
            if (!update && Flag(result,"task_complete",false))
            {
                if (Flag(result,"device_IO",false) && (stage=="preflight" ||
                    (stage=="backup" && state=="not-started" && Flag(result,"can_replug"))))
                    return new(folder,camera,"未开始备份",message,false);
                if ((state=="stopped-before-write" && Flag(result,"USB_recovered") && Flag(result,"can_replug"))
                    || SafeLegacyStop(folder, stage))
                    return new(folder,camera,"写入前已停止",message,false);
            }
            return new(folder,camera,update ? "写入结果待核实" : stage=="recovery" ? "连接待核实" : "备份结果待核实",
                message.Length==0 ? "请保留任务，勿重复安装。" : message,true);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
            or JsonException or InvalidOperationException or KeyNotFoundException)
        { return started ? Unknown() : null; }
    }
    public void Associate(string name)
    {
        if (!Unresolved || Camera.Length != 0 || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("请先核实本次任务对应的机身。");
        Plain(Folder);
        using var f = new FileStream(Path.Combine(Folder,"local-camera.json"),FileMode.CreateNew,FileAccess.Write);
        JsonSerializer.Serialize(f, new {camera=name});
    }
}
