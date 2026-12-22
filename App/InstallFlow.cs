using System.Diagnostics;
using System.Text.Json;

namespace A7R5Toolbox;

internal sealed class InstallFlow
{
    public string Tasks { get; }
    public InstallRuntime Runtime { get; }
    public JsonElement? CurrentProbe {get; private set;}
    public InstallJob? LastInstall { get; private set; }
    private readonly string adapter;

    public InstallFlow(string dataRoot, string adapterPath)
    {
        Runtime = new InstallRuntime(dataRoot);
        Tasks = Path.Combine(dataRoot, "InstallTasks");
        adapter = Path.GetFullPath(adapterPath);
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

    public IEnumerable<InstallJob> Records() => Directory.Exists(Tasks)
        ? Directory.EnumerateDirectories(Tasks).OrderByDescending(Path.GetFileName)
            .Select(InstallJob.Load).OfType<InstallJob>()
        : Enumerable.Empty<InstallJob>();
    public bool Interrupted => Blocked(null);
    public bool Blocked(string? camera) => Records().Any(job => job.Affects(camera));
    public void RequireClear(string? camera)
    {
        if (Blocked(camera)) throw new InvalidDataException(Lang.Get("InstallFlow.RequireClear.1"));
    }
    public IDisposable Reserve() => OperationLease.Acquire(Path.GetDirectoryName(Tasks)!);

    public async Task<JsonElement> Run(string action, Action<string> progress, bool approved = false, string? camera = null)
    {
        if (action is not ("info" or "probe" or "install")) throw new InvalidDataException(Lang.Get("InstallFlow.Run.1"));
        CurrentProbe=null;
        using var operation = Reserve();
        if (action != "info") RequireClear(camera);
        if (action == "install" && !approved)
            throw new InvalidDataException(Lang.Get("InstallFlow.Run.2"));
        if (!File.Exists(adapter)) throw new IOException(Lang.Get("InstallFlow.Run.3"));
        await Task.Run(Runtime.Verify);
        if (action != "info") RequireClear(camera);
        Directory.CreateDirectory(Tasks);
        string job = Path.Combine(Tasks, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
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
            // the shell only for the elevated install branch (runas).
            WorkingDirectory = Runtime.Engine,
            UseShellExecute = action == "install",
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = action != "install"
        };
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-X"); start.ArgumentList.Add("utf8");
        start.ArgumentList.Add(adapter);
        start.ArgumentList.Add("--job"); start.ArgumentList.Add(job);
        if (action == "install") start.Verb = "runas";
        using var process = Process.Start(start) ?? throw new IOException(Lang.Get("InstallFlow.Run.4"));
        int seen = 0;
        var clock = Stopwatch.StartNew();
        while (!process.HasExited)
        {
            if (action != "install" && clock.Elapsed > TimeSpan.FromSeconds(60))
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
