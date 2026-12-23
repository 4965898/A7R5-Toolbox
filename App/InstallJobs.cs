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
            throw new IOException(Lang.Get("InstallJobs.Acquire.1"), e);
        }
    }
}

internal sealed record InstallJob(string Folder, string Camera, string Stage, string Message, bool Unresolved,
    bool Unreadable = false)
{
    // Conservative reminder/blocking predicate: an unowned task, or no selected
    // camera, keeps blocking so the user is not silently allowed to continue.
    // It is NOT proof that a task belongs to the selected camera; use
    // IsConfirmedFor before moving anything.
    public bool Affects(string? camera) => Unresolved &&
        (string.IsNullOrWhiteSpace(camera) || string.IsNullOrWhiteSpace(Camera) || Camera == camera);
    public bool IsAssociatedWith(string? camera) =>
        !string.IsNullOrWhiteSpace(camera) && string.Equals(Camera, camera, StringComparison.Ordinal);
    public bool IsConfirmedFor(string? camera) => Unresolved && IsAssociatedWith(camera);
    public bool IsUnowned => Unresolved && string.IsNullOrWhiteSpace(Camera);
    public bool IsOtherCamera(string? camera) => Unresolved && !IsUnowned && !IsConfirmedFor(camera);
    // Tasks left in a failed archive staging folder are not in InstallTasks;
    // they must remain visible and blocking, but cannot be archived again.
    public bool IsStagedForRollback =>
        (Path.GetFileName(Path.GetDirectoryName(Folder) ?? "") ?? "")
            .StartsWith(".retry-staging-", StringComparison.OrdinalIgnoreCase);
    public bool NeedsStagingRecovery => Unreadable || IsStagedForRollback;
    public string ShortId
    {
        get
        {
            string name = Path.GetFileName(Folder);
            int dash = name.LastIndexOf('-');
            string tail = dash >= 0 && dash + 1 < name.Length ? name[(dash + 1)..] : name;
            return tail.Length == 0 ? "----" : tail[..Math.Min(4, tail.Length)].ToUpperInvariant();
        }
    }
    // Only a validated request field is eligible for default sharing.
    public string RequestVersion
    {
        get
        {
            try
            {
                var request = Read(Path.Combine(Folder, "request.json"));
                string value = request.TextOf("current");
                return VersionOk(value) ? value : "";
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
                or JsonException or InvalidOperationException or KeyNotFoundException)
            { return ""; }
        }
    }
    public string Description => $"{Path.GetFileName(Folder)}   ·   {(Camera.Length == 0 ? Lang.Get("InstallJobs.Description.1") : Camera)}   ·   {Stage}";
    public bool HasBackup
    {
        get
        {
            var dir = Path.Combine(Folder, "backup");
            try
            {
                if (!File.Exists(Path.Combine(dir, "result.json"))) return false;
                Plain(Folder); Plain(dir);
                var raw = Read(Path.Combine(dir, "result.json"));
                return raw.TextOf("kind") == "backup" && Flag(raw,"task_complete") && Flag(raw,"backup_complete");
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
                or JsonException or InvalidOperationException) { return false; }
        }
    }
    public StudioStep VerifyBackup()
    {
        var dir = Path.Combine(Folder, "backup");
        Plain(Folder); Plain(dir);
        var state = StudioReceipt.Check(Path.Combine(dir, "result.json"));
        if (state == StudioStep.Prepared) throw new InvalidDataException(Lang.Get("InstallJobs.VerifyBackup.1"));
        return state;
    }
    private static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Lang.Get("InstallJobs.Plain.1"));
    }
    private static JsonElement Read(string path)
    {
        Plain(path);
        if (new FileInfo(path).Length is <= 0 or > 4194304) throw new InvalidDataException(Lang.Get("InstallJobs.Read.1"));
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }
    private static bool Flag(JsonElement doc, string key, bool expected = true) =>
        doc.TryGetProperty(key, out var v) && v.ValueKind == (expected ? JsonValueKind.True : JsonValueKind.False);

    public bool IsPrepared { get; private init; }
    public string? Feedback { get; private init; }

    // Old failed first-install tasks normally stopped before any update write.
    // They can be archived for a retry only when a readable summary says the
    // task never reached the write stage, no update directory exists, and the
    // summary does not report an unknown write result. Anything else keeps the
    // original pause and goes through recovery.
    public bool CanArchiveForRetry
    {
        get
        {
            if (!Unresolved || string.IsNullOrWhiteSpace(Folder) || NeedsStagingRecovery) return false;
            try
            {
                Plain(Folder);
                if (Directory.Exists(Path.Combine(Folder, "update"))) return false;
                string summary = Path.Combine(Folder, "summary.json");
                if (!File.Exists(summary)) return false;
                var result = Read(summary);
                // Missing fields are unknown evidence, not permission to archive.
                if (!result.TryGetProperty("state", out var stateElement) ||
                    stateElement.ValueKind != JsonValueKind.String) return false;
                if (!result.TryGetProperty("stage", out var stageElement) ||
                    stageElement.ValueKind != JsonValueKind.String) return false;
                if (!result.TryGetProperty("task_complete", out var completeElement) ||
                    completeElement.ValueKind != JsonValueKind.False) return false;
                if (!result.TryGetProperty("device_IO", out var ioElement) ||
                    ioElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                if (result.TryGetProperty("write_result_unknown", out var unknown) &&
                    unknown.ValueKind != JsonValueKind.False) return false;
                string stage = stageElement.GetString()!.ToLowerInvariant();
                string state = stateElement.GetString()!.ToLowerInvariant();
                if (stage is not ("preflight" or "backup" or "backup-check" or "manifest" or "continuity"))
                    return false;
                if (state is not ("incomplete" or "not-started" or "stopped-before-write"))
                    return false;
                return true;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
                or JsonException or InvalidOperationException or KeyNotFoundException)
            { return false; }
        }
    }
    private string BackupReceipt => Path.Combine(Folder, "backup", "result.json");
    public bool HasSavedCopy => Unresolved && StudioReceipt.HasSavedCopy(BackupReceipt);
    public string VerifySavedCopy() => StudioReceipt.VerifySavedCopy(BackupReceipt);

    // In 0.8.0 the summary could lose device_IO=false. Check the original receipt and session markers.
    private static bool NeverAttempted(JsonElement raw, string dir) =>
        raw.TextOf("kind") == "backup" && Flag(raw,"can_replug") && Flag(raw,"device_IO",false)
        && Flag(raw,"task_complete",false) && !Flag(raw,"backup_complete")
        && !Path.Exists(Path.Combine(dir,"ATTEMPT_LOCK"))
        && !Path.Exists(Path.Combine(dir,"session")) && !Path.Exists(Path.Combine(dir,"session-result.json"))
        && (!raw.TryGetProperty("report",out var report) || report.ValueKind == JsonValueKind.Null);

    private static bool ReturnedFromBackup(JsonElement raw) =>
        raw.TextOf("kind") == "backup" && Flag(raw,"can_replug") && Flag(raw,"device_IO")
        && Flag(raw,"simulation",false) && Flag(raw,"task_complete") && Flag(raw,"backup_complete")
        && Flag(raw,"USB_recovered") && raw.TextOf("recovery_error") == "" && raw.TextOf("error") == "";

    private static bool Prepared(JsonElement result) =>
        Flag(result,"task_complete") && Flag(result,"device_IO") && result.TextOf("state") == "prepared"
        && !Flag(result,"write_result_unknown") && Flag(result,"can_replug");

    public static InstallJob? Load(string folder)
    {
        string camera = "";
        bool started = Directory.Exists(Path.Combine(folder,"STARTED"));
        string backupDir = Path.Combine(folder,"backup");
        bool backupExists = Path.Exists(backupDir), updateExists = Path.Exists(Path.Combine(folder,"update"));
        bool evidence = backupExists || updateExists;
        InstallJob Unknown() => new(folder, camera, Lang.Get("InstallJobs.Load.1"), Lang.Get("InstallJobs.Load.2"), true);
        try
        {
            Plain(folder);
            var request = Read(Path.Combine(folder,"request.json"));
            var action = request.TextOf("action");
            if (action is "info" or "probe") return evidence ? Unknown() : null;
            if (action != "install") return started || evidence ? Unknown() : null;
            camera = request.TextOf("camera");
            var assignment = Path.Combine(folder, "local-camera.json");
            if (camera.Length == 0 && File.Exists(assignment)) camera = Read(assignment).TextOf("camera");
            if (!started && (evidence || Path.Exists(Path.Combine(folder,"summary.json")))) return Unknown();
            if (!started) return new(folder, camera, Lang.Get("InstallJobs.Load.3"), Lang.Get("InstallJobs.Load.4"), false);
            var result = Read(Path.Combine(folder,"summary.json"));
            var state = result.TextOf("state");
            var stage = result.TextOf("stage");
            var message = result.TextOf("message");
            bool update = updateExists || stage == "update" || Flag(result,"write_result_unknown");
            if (Prepared(result))
                return new(folder,camera,Lang.Get("InstallJobs.Load.5"),message,false) { IsPrepared = true };
            if (!update && Flag(result,"task_complete",false))
            {
                if (stage=="preflight" && Flag(result,"device_IO",false) && !backupExists)
                    return new(folder,camera,Lang.Get("InstallJobs.Load.6"),message,false);
                if (stage is "backup" or "backup-check" or "manifest" or "continuity")
                {
                    Plain(backupDir);
                    var raw = Read(Path.Combine(backupDir,"result.json"));
                    if (stage == "backup" && NeverAttempted(raw, backupDir))
                        return new(folder,camera,Lang.Get("InstallJobs.Load.6"),message,false);
                    bool confirmed = state == "stopped-before-write" && Flag(result,"USB_recovered") && Flag(result,"can_replug");
                    bool legacy = stage != "backup-check" && (state is "" or "incomplete")
                        && !result.TryGetProperty("USB_recovered", out _) && !result.TryGetProperty("can_replug", out _);
                    if ((confirmed || legacy) && ReturnedFromBackup(raw))
                        return new(folder,camera,Lang.Get("InstallJobs.Load.7"),message,false);
                    if (stage=="backup" && state=="incomplete" && BackupFailure.FromReceipt(raw) is { } diagnosis)
                        return new(folder,camera,Lang.Get("InstallJobs.Load.8"),diagnosis.Description
                            + Lang.Get("InstallJobs.Load.9"),true)
                            { Feedback = diagnosis.Feedback };
                }
            }
            return new(folder,camera,update ? Lang.Get("InstallJobs.Load.10") : stage=="recovery" ? Lang.Get("InstallJobs.Load.11") : Lang.Get("InstallJobs.Load.12"),
                message.Length==0 ? Lang.Get("InstallJobs.Load.13") : message,true);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
            or JsonException or InvalidOperationException or KeyNotFoundException)
        { return started || evidence ? Unknown() : null; }
    }
    public void Associate(string name)
    {
        if (!Unresolved || Camera.Length != 0 || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException(Lang.Get("InstallJobs.Associate.1"));
        Plain(Folder);
        using var f = new FileStream(Path.Combine(Folder,"local-camera.json"),FileMode.CreateNew,FileAccess.Write);
        JsonSerializer.Serialize(f, new {camera=name});
    }
}
