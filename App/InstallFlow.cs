using System.Diagnostics;
using System.Text.Json;

namespace A7R5Toolbox;

internal sealed class InstallFlow
{
    public string Tasks { get; }
    public string DriverJobs { get; }
    public string Archive => Path.Combine(Path.GetDirectoryName(Tasks)!, "InstallTaskArchive");
    public InstallRuntime Runtime { get; }
    public JsonElement? CurrentProbe {get; private set;}
    public InstallJob? LastInstall { get; private set; }
    private readonly string adapter;
    private readonly Func<string, IEnumerable<string>> stagingChildren;

    public InstallFlow(string dataRoot, string adapterPath,
        Func<string, IEnumerable<string>>? stagingChildrenForTests = null)
    {
        Runtime = new InstallRuntime(dataRoot);
        Tasks = Path.Combine(dataRoot, "InstallTasks");
        DriverJobs = Path.Combine(dataRoot, "DriverJobs");
        adapter = Path.GetFullPath(adapterPath);
        stagingChildren = stagingChildrenForTests ?? (folder => Directory.EnumerateDirectories(folder));
    }

    public string? Latest => Directory.Exists(Tasks) ?
        Directory.EnumerateDirectories(Tasks).OrderByDescending(Path.GetFileName).FirstOrDefault() : null;

    public static JsonElement? Summary(string folder)
    {
        string file = Path.Combine(folder, "summary.json");
        if (!File.Exists(file)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.Clone();
    }

    private static bool ReadFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private static InstallJob UnreadableReminder(string folder) =>
        new(folder, "", Lang.Get("InstallFlow.Records.UnreadableStage"),
            Lang.Get("InstallFlow.Records.UnreadableMessage"), true, true);

    public IEnumerable<InstallJob> Records()
    {
        var jobs = new List<InstallJob>();
        if (Directory.Exists(Tasks))
        {
            try
            {
                foreach (var folder in Directory.EnumerateDirectories(Tasks))
                {
                    try
                    {
                        if (InstallJob.Load(folder) is { } job) jobs.Add(job);
                    }
                    catch (Exception error) when (ReadFailure(error))
                    { jobs.Add(UnreadableReminder(folder)); }
                }
            }
            catch (Exception error) when (ReadFailure(error)) { jobs.Add(UnreadableReminder(Tasks)); }
        }
        // A rollback that could not restore a task leaves it under a staging
        // folder. Keep those tasks visible and blocking (they are not eligible
        // for another archive move) until a person resolves the folder. Process
        // each staging folder independently: one denied/unreadable folder must
        // neither hide its own reminder nor hide later readable folders.
        if (Directory.Exists(Archive))
        {
            var stagings = new List<string>();
            try
            {
                stagings.AddRange(Directory.EnumerateDirectories(Archive, ".retry-staging-*"));
            }
            catch (Exception error) when (ReadFailure(error))
            { jobs.Add(UnreadableReminder(Archive)); }
            foreach (var staging in stagings)
            {
                try
                {
                    foreach (var folder in stagingChildren(staging))
                    {
                        InstallJob? job = null;
                        try { job = InstallJob.Load(folder); }
                        catch (Exception error) when (ReadFailure(error)) { }
                        // Inside a staging folder an unloadable directory is
                        // still a possible unresolved task; never silently drop it.
                        jobs.Add(job ?? UnreadableReminder(folder));
                    }
                }
                catch (Exception error) when (ReadFailure(error))
                { jobs.Add(UnreadableReminder(staging)); }
            }
        }
        return jobs.OrderByDescending(job => Path.GetFileName(job.Folder));
    }
    public bool Interrupted => Blocked(null);
    // A driver job is an elevated system change too.  A closed window must not
    // let a new install/prepare/restore overlap a still-running driver task.
    public bool DriverBusy => Directory.Exists(DriverJobs) &&
        Directory.EnumerateDirectories(DriverJobs).Any(folder =>
            Directory.Exists(Path.Combine(folder, "STARTED")) &&
            !File.Exists(Path.Combine(folder, "summary.json")));
    public bool Blocked(string? camera) => Records().Any(job => job.Affects(camera)) || DriverBusy;
    public void RequireClear(string? camera)
    {
        if (Blocked(camera)) throw new InvalidDataException(Lang.Get("InstallFlow.RequireClear.1"));
    }
    public IDisposable Reserve() => OperationLease.Acquire(Path.GetDirectoryName(Tasks)!);

    // Move old unresolved install tasks out of the active task root without
    // deleting them or their backups. Only no-write-evidence tasks are eligible;
    // the caller must have passed a fresh read-only probe first.
    public int ArchiveForRetry(IReadOnlyCollection<InstallJob> jobs, string probeState,
        Action<string, string>? moveDirectory = null, Action<string, string>? rollbackDirectory = null)
    {
        if (jobs.Count == 0) return 0;
        var move = moveDirectory ?? Directory.Move;
        var rollback = rollbackDirectory ?? Directory.Move;
        var tasks = Path.GetFullPath(Tasks).TrimEnd(Path.DirectorySeparatorChar);
        var entries = new List<(string Source, string Name)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var job in jobs)
        {
            if (!job.CanArchiveForRetry)
                throw new InvalidDataException(Lang.Get("InstallFlow.ArchiveForRetry.1"));
            var source = Path.GetFullPath(job.Folder);
            if (!string.Equals(Path.GetDirectoryName(source), tasks, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Lang.Get("InstallFlow.ArchiveForRetry.2"));
            var name = Path.GetFileName(source);
            if (name.Length == 0 || !names.Add(name))
                throw new InvalidDataException(Lang.Get("InstallFlow.ArchiveForRetry.2"));
            entries.Add((source, name));
        }

        // Stage every task first; only one final Directory.Move publishes the
        // whole batch. On any failure, verify each task's actual location and
        // report only what is proven. Never claim "all restored" from a move
        // exception alone, and never overwrite/delete conflicting folders.
        string token = Guid.NewGuid().ToString("N")[..8];
        string staging = Path.Combine(Archive, ".retry-staging-" + token);
        string batch = Path.Combine(Archive,
            "retry-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + token);
        var moved = new List<(string Source, string Staged)>();
        try
        {
            Directory.CreateDirectory(Archive);
            Directory.CreateDirectory(staging);
            foreach (var (source, name) in entries)
            {
                string staged = Path.Combine(staging, name);
                move(source, staged);
                moved.Add((source, staged));
            }
            foreach (var (_, name) in entries)
            {
                File.WriteAllText(Path.Combine(staging, name, "retry-archive.json"),
                    JsonSerializer.Serialize(new
                    {
                        archivedAt = DateTime.Now.ToString("o"),
                        reason = "no-update-write-evidence",
                        probeState,
                        userConfirmed = true,
                        originalTask = name,
                    }, new JsonSerializerOptions { WriteIndented = true }));
            }
            move(staging, batch);
            return entries.Count;
        }
        catch (Exception error)
        {
            // Best-effort rollback: restore only into an absent original folder.
            foreach (var (source, staged) in moved.AsEnumerable().Reverse())
            {
                try
                {
                    if (Exists(staged) && !Exists(source)) rollback(staged, source);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException) { }
            }

            var notRestored = new List<string>();
            foreach (var (source, name) in entries)
            {
                bool atSource = Exists(source);
                bool atStaged = Exists(Path.Combine(staging, name));
                bool atFinal = Exists(Path.Combine(batch, name));
                if (atSource && !atStaged && !atFinal) continue;
                string where = atStaged || atFinal
                    ? (atSource ? Lang.Get("InstallFlow.ArchiveForRetry.6")
                                : Lang.Get("InstallFlow.ArchiveForRetry.5"))
                    : atSource ? Lang.Get("InstallFlow.ArchiveForRetry.6")
                               : Lang.Get("InstallFlow.ArchiveForRetry.7");
                notRestored.Add(name + "（" + where + "）");
            }
            try
            {
                if (Exists(staging) && !Directory.EnumerateFileSystemEntries(staging).Any())
                    Directory.Delete(staging);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException) { }
            string detail = notRestored.Count == 0 ? Lang.Get("InstallFlow.ArchiveForRetry.3")
                : Lang.Get("InstallFlow.ArchiveForRetry.4") + string.Join("、", notRestored);
            throw new IOException(detail, error);
        }
    }

    private static bool Exists(string path)
    {
        try { return Directory.Exists(path); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public async Task<JsonElement> Run(string action, Action<string> progress, bool approved = false, string? camera = null, bool allowOldTasks = false)
    {
        if (action is not ("info" or "probe" or "install" or "prepare" or "restore-msc"))
            throw new InvalidDataException(Lang.Get("InstallFlow.Run.1"));
        bool elevated = action is "install" or "prepare" or "restore-msc";
        CurrentProbe=null;
        using var operation = Reserve();
        bool bypassOldTasks = action == "probe" && allowOldTasks;
        if (action != "info" && !bypassOldTasks) RequireClear(camera);
        if (bypassOldTasks && DriverBusy)
            throw new InvalidDataException(Lang.Get("InstallFlow.RequireClear.1"));
        if (elevated && !approved)
            throw new InvalidDataException(Lang.Get("InstallFlow.Run.2"));
        if (!File.Exists(adapter)) throw new IOException(Lang.Get("InstallFlow.Run.3"));
        await Task.Run(Runtime.Verify);
        if (action != "info" && !bypassOldTasks) RequireClear(camera);
        if (bypassOldTasks && DriverBusy)
            throw new InvalidDataException(Lang.Get("InstallFlow.RequireClear.1"));
        string jobRoot = action is "prepare" or "restore-msc" ? DriverJobs : Tasks;
        Directory.CreateDirectory(jobRoot);
        string job = Path.Combine(jobRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(job);
        File.WriteAllText(Path.Combine(job, "request.json"), JsonSerializer.Serialize(new
        {
            schema = 1, action, approved, camera, current = action == "install" ? "4.00" : null, engine = Runtime.Engine
        }));
        var start = new ProcessStartInfo(Runtime.Python)
        {
            // info/probe do not need a shell or elevation.  UseShellExecute=true here
            // can make Windows SmartScreen block the bundled, unsigned pythonw.exe
            // behind a prompt that the hidden host self-check cannot answer.  Keep
            // the shell only for the elevated install/prepare/uninstall branches.
            WorkingDirectory = Runtime.Engine,
            UseShellExecute = elevated,
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = !elevated
        };
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-X"); start.ArgumentList.Add("utf8");
        start.ArgumentList.Add(adapter);
        start.ArgumentList.Add("--job"); start.ArgumentList.Add(job);
        if (elevated) start.Verb = "runas";
        using var process = Process.Start(start) ?? throw new IOException(Lang.Get("InstallFlow.Run.4"));
        int seen = 0;
        var clock = Stopwatch.StartNew();
        while (!process.HasExited)
        {
            if (!elevated && clock.Elapsed > TimeSpan.FromSeconds(60))
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                throw new IOException(Lang.Get("InstallFlow.Run.5"));
            }
            string events = Path.Combine(job, "events.jsonl");
            if (File.Exists(events))
            {
                string[] lines;
                try { lines = File.ReadAllLines(events); } catch (IOException) { lines = []; }
                foreach (string line in lines.Skip(seen))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        progress(doc.RootElement.GetProperty("message").GetString() ?? "");
                        seen++;
                    }
                    catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { break; }
                }
            }
            await Task.Delay(350);
        }
        await process.WaitForExitAsync();
        var result = Summary(job) ?? throw new IOException(Lang.Get("InstallFlow.Run.6"));
        if(action=="probe")
        {
            var path=Path.Combine(job,"probe.json");
            if(File.Exists(path) && new FileInfo(path).Length<=65536 && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                using var json=JsonDocument.Parse(File.ReadAllBytes(path));
                CurrentProbe=json.RootElement.Clone();
            }
        }
        if (action == "install") LastInstall = InstallJob.Load(job);
        return result;
    }
}
