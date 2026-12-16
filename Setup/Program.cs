using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

// One JSON request per process. A request can never specify an executable, script or device identifier.
internal static class Program
{
    private const int Protocol = 1;
    private static object Execute(JsonElement request)
    {
        if (request.GetProperty("protocol").GetInt32() != Protocol)
            throw new InvalidDataException("检查组件版本不匹配。请完整解压同一版便携包。");
        string? action = request.GetProperty("action").GetString();
        if (action == "info") return new { worker = "A7R5Setup", readOnly = true };
        if (action == "device")
        {
            var (state, count, message) = WindowsStatus.Read();
            return new { state, count, message };
        }
        if (action is not ("list" or "check"))
            throw new InvalidDataException("检查组件不支持此操作。");

        string folder = request.GetProperty("folder").GetString() ?? "";
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\") ||
            new DriveInfo(Path.GetPathRoot(folder)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("请选择电脑本地磁盘中的任务目录。");
        // Do not follow a junction even if an ancestor, rather than the chosen folder, is a link.
        for (var d = new DirectoryInfo(folder); d != null; d = d.Parent)
            if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("目录不存在或包含重定向路径。请选择本机原始任务目录。");
        var jobs = StudioReceipt.Jobs(folder, true);
        if (action == "list")
            return new { jobs = jobs.Take(100).Select(path => Path.GetFileName(path)).ToArray(), total = jobs.Count };
        string? id = request.GetProperty("id").GetString();
        var matches = jobs.Where(p => Path.GetFileName(p) == id).Take(2).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException("任务不存在或有重名。请选择具体任务的目录。");
        var step = StudioReceipt.CheckJob(matches[0]);
        return new { id, latest = matches[0] == jobs[0], state = step switch
        {
            StudioStep.Backup => "backup",
            StudioStep.AlreadyPrepared => "modified-backup",
            StudioStep.Prepared => "report",
            _ => throw new InvalidDataException("未知任务状态。")
        }};
    }

    private static int Main()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            string line = Console.ReadLine() ?? "";
            if (line.Length > 32768) throw new InvalidDataException("检查请求过长。");
            using var json = JsonDocument.Parse(line);
            var data = Execute(json.RootElement);
            Console.WriteLine(JsonSerializer.Serialize(new { protocol = Protocol, ok = true, data }));
            return 0;
        }
        catch (Exception ex)
        {
            string message = ex switch
            {
                InvalidDataException => ex.Message,
                IOException or UnauthorizedAccessException => "无法读取本地记录，请确认文件完整、可访问且未被占用。",
                JsonException or KeyNotFoundException or InvalidOperationException => "请求或回执格式不完整，无法核实。",
                _ => "检查未完成，未改变设备或记录。"
            };
            Console.WriteLine(JsonSerializer.Serialize(new { protocol = Protocol, ok = false, message }));
            return 1;
        }
    }
}
