using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace A7R5Toolbox;

// Pinned upstream engine and interpreter. The original desktop app is not extracted.
internal sealed class InstallRuntime(string dataRoot)
{
    public const string Release = "https://github.com/DaCongJiang/dacong-a7r5/releases/tag/v1.0";
    public const string Project = "https://github.com/DaCongJiang/dacong-a7r5/tree/v1.0";
    public const string ArchiveName = "A7R5-Studio-v1.0-win64.zip";
    public const string Download = "https://github.com/DaCongJiang/dacong-a7r5/releases/download/v1.0/" + ArchiveName;
    public const string Digest = "c7e29823989eff002f6c78bec9fc6e6fbb9dec3c6abea413f1615e5369d0988d";
    public const long Bytes = 49_340_344;
    public static string? BundledArchive(string appDirectory)
    {
        var components = Path.Combine(Path.GetFullPath(appDirectory), "Components");
        var file = Path.Combine(components, ArchiveName);
        if (!File.Exists(file)) return null;
        Plain(components);
        Plain(file);
        return file;
    }
    private readonly string parent = Path.Combine(Path.GetFullPath(dataRoot), "InstallRuntime");
    private string Root => Path.Combine(parent, "v1.0");
    public string AppDir => Path.Combine(Root, "A7R5-Studio");
    public string Engine => Path.Combine(AppDir, "A7R5Studio", "engine");
    public string Python => Path.Combine(Engine, "python", "pythonw.exe");
    public bool Exists => Directory.Exists(Root);
    public bool Installed => File.Exists(Python) && File.Exists(Path.Combine(Root,ArchiveName)) &&
        File.Exists(Path.Combine(Engine,"bootstrap.py")) && File.Exists(License);
    public string License => Path.Combine(AppDir, "LICENSE.txt");

    private static bool Needed(string name) => name.StartsWith("A7R5-Studio/A7R5Studio/engine/",StringComparison.Ordinal) ||
        name is "A7R5-Studio/LICENSE.txt" or "A7R5-Studio/THIRD_PARTY_NOTICES.md";
    private static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Lang.Get("InstallRuntime.Plain.1"));
    }

    private static ZipArchive VerifiedZip(FileStream file)
    {
        if (file.Length != Bytes || !Convert.ToHexString(SHA256.HashData(file)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Lang.Get("InstallRuntime.VerifiedZip.1"));
        file.Position = 0;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return new ZipArchive(file, ZipArchiveMode.Read, true, Encoding.GetEncoding(936));
    }

    private static async Task Receive(Stream input, string path, IProgress<int>? progress, CancellationToken token)
    {
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        byte[] buffer = new byte[131072];
        long total = 0;
        int shown = -1;
        while (true)
        {
            int count = await input.ReadAsync(buffer, token);
            if (count == 0) break;
            total += count;
            if (total > Bytes) throw new InvalidDataException(Lang.Get("InstallRuntime.Receive.1"));
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            int percent = (int)(total * 100 / Bytes);
            if (percent != shown) progress?.Report(shown = percent);
        }
        if (total != Bytes) throw new InvalidDataException(Lang.Get("InstallRuntime.Receive.2"));
    }

    public async Task Acquire(string? localZip, IProgress<int>? progress, CancellationToken token, bool repair = false)
    {
        using var lease = OperationLease.Acquire(Path.GetDirectoryName(parent)!);
        if (Exists && !repair) throw new IOException(Lang.Get("InstallRuntime.Acquire.1"));
        if (Exists) Plain(Root);
        Directory.CreateDirectory(parent);
        Plain(parent);
        string work = Path.Combine(parent, "incoming-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        string archive = Path.Combine(work, ArchiveName);
        try
        {
            if (localZip != null)
            {
                await using var source = File.OpenRead(localZip);
                await Receive(source, archive, progress, token);
            }
            else
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
                using var response = await client.GetAsync(Download, HttpCompletionOption.ResponseHeadersRead, token);
                response.EnsureSuccessStatusCode();
                if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                    throw new IOException(Lang.Get("InstallRuntime.Acquire.2"));
                await using var source = await response.Content.ReadAsStreamAsync(token);
                await Receive(source, archive, progress, token);
            }
            token.ThrowIfCancellationRequested();
            await Task.Run(() =>
            {
                using var file = File.OpenRead(archive);
                using var zip = VerifiedZip(file);
                foreach (var entry in zip.Entries)
                {
                    if (!Needed(entry.FullName)) continue;
                    string dest = Path.GetFullPath(entry.FullName,work);
                    if (!dest.StartsWith(work+Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(Lang.Get("InstallRuntime.Acquire.3"));
                    if (entry.Name.Length == 0) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest, overwrite:false);
                }
                var exe = Path.Combine(work, "A7R5-Studio", "A7R5Studio", "engine", "python", "pythonw.exe");
                if (!File.Exists(exe)) throw new InvalidDataException(Lang.Get("InstallRuntime.Acquire.4"));
                VerifyRoot(work);
            }, token);
            token.ThrowIfCancellationRequested();
            string? previous = null;
            if (Exists)
            {
                if (!repair) throw new IOException(Lang.Get("InstallRuntime.Acquire.5"));
                Plain(Root);
                previous = Path.Combine(parent,"previous-" + Guid.NewGuid().ToString("N"));
                Directory.Move(Root, previous);
            }
            // Windows may briefly hold newly extracted DLLs while scanning them.
            // This retry only publishes host runtime files, before any camera operation.
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try { Directory.Move(work, Root); break; }
                    catch (IOException) when (attempt < 3) { await Task.Delay(500, token); }
                }
            }
            catch
            {
                if (previous != null && !Exists) Directory.Move(previous, Root);
                throw;
            }
        }
        finally
        {
            // Only our unique, unpublished staging area. Never remove a deployed app or a task directory.
            if (Directory.Exists(work) && Path.GetDirectoryName(work) == parent &&
                (File.GetAttributes(work) & FileAttributes.ReparsePoint) == 0)
            {
                try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    public void Verify()
    {
        Plain(parent);
        VerifyRoot(Root);
    }

    private static void VerifyRoot(string root)
    {
        Plain(root);
        string archive = Path.Combine(root, ArchiveName);
        Plain(archive);
        using var file = File.OpenRead(archive);
        using var zip = VerifiedZip(file);
        // Only upstream distribution files are compared. Runtime task records stay private.
        foreach (var item in zip.Entries)
        {
            if (!Needed(item.FullName)) continue;
            var path = Path.GetFullPath(item.FullName, root);
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Lang.Get("InstallRuntime.VerifyRoot.1"));
            Plain(path);
            if (item.Name.Length == 0) continue;
            using var installed = File.OpenRead(path);
            using var original = item.Open();
            if (installed.Length != item.Length || !SHA256.HashData(installed).AsSpan().SequenceEqual(SHA256.HashData(original)))
                throw new InvalidDataException(Lang.Get("InstallRuntime.VerifyRoot.2"));
        }
        
    }
}
