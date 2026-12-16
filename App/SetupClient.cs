using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

internal sealed class SetupClient(string executable)
{
    internal Task<JsonElement> Info() => Run("info");
    internal Task<JsonElement> Device() => Run("device");
    internal Task<JsonElement> List(string directory) => Run("list", directory);
    internal Task<JsonElement> Check(string directory, string name) => Run("check", directory, name);

    private async Task<JsonElement> Run(string action, string? folder = null, string? id = null)
    {
        string path = Path.GetFullPath(executable);
        if (!File.Exists(path)) throw new IOException("找不到 A7R5Setup.exe。请解压完整的便携包。");
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        using var worker = Process.Start(start) ?? throw new IOException("检查组件没有启动。");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            var output = worker.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = worker.StandardError.ReadToEndAsync(timeout.Token);
            string request = JsonSerializer.Serialize(new { protocol = 1, action, folder, id });
            await worker.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token);
            worker.StandardInput.Close();
            await worker.WaitForExitAsync(timeout.Token);
            await error;
            using var reply = JsonDocument.Parse(await output);
            var root = reply.RootElement;
            if (root.GetProperty("protocol").GetInt32() != 1)
                throw new InvalidDataException("前端和检查组件版本不一致。");
            if (worker.ExitCode != 0 || !root.GetProperty("ok").GetBoolean())
                throw new InvalidDataException(root.GetProperty("message").GetString() ?? "检查未完成。");
            return root.GetProperty("data").Clone();
        }
        catch (OperationCanceledException)
        {
            throw new IOException("检查超时，已停止本次只读检查。");
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException)
        {
            throw new IOException("检查组件没有返回完整结果。请确认使用同一版便携包。");
        }
        finally
        {
            if (!worker.HasExited)
                try { worker.Kill(); } catch (InvalidOperationException) { }
        }
    }
}
