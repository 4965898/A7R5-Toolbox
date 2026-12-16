using System.Collections;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace A7R5Toolbox;

internal static class WindowsStatus
{
    // Only these public PnP fields enter the classifier. No identifiers are retained.
    internal readonly record struct Entry(string? Name, bool? Present, uint? ErrorCode);

    public static (string State, int Count, string Message) Read()
    {
        if (!OperatingSystem.IsWindows()) return Unknown();
        try { return ReadWindows(); }
        // Do not expose WMI exceptions, paths, account names or machine details.
        catch (Exception) { return Unknown(); }
    }

    internal static (string State, int Count, string Message) Evaluate(IEnumerable<Entry> entries)
    {
        int count = 0;
        bool issue = false, uncertain = false;
        foreach (var entry in entries)
        {
            if (!MatchesName(entry.Name) || entry.Present == false) continue;
            count++;
            issue |= entry.ErrorCode is > 0;
            uncertain |= entry.Present is null || entry.ErrorCode is null;
        }

        if (count == 0) return ("none", 0, "Windows 未显示当前 A7R V 条目。");
        if (issue) return ("issue", count, "Windows 报告 A7R V 条目异常。");
        if (uncertain) return ("unknown", count, "Windows 未提供完整的 A7R V 状态。");
        if (count > 1) return ("multiple", count, "Windows 显示多个 A7R V 条目，需人工确认。");
        return ("found", 1, "Windows 显示一个正常的 A7R V 条目。");
    }

    private static bool MatchesName(string? name) =>
        // Conservative allowlist: never treat a substring or a different model as R5.
        // A friendly name alone is not proof of identity or installation readiness.
        string.Equals(name?.Trim(), "ILCE-7RM5", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name?.Trim(), "Sony ILCE-7RM5", StringComparison.OrdinalIgnoreCase);

    private static (string State, int Count, string Message) Unknown() =>
        ("unknown", 0, "无法读取 Windows 设备状态。");

    [SupportedOSPlatform("windows")]
    private static (string State, int Count, string Message) ReadWindows()
    {
        object? locator = null, services = null, results = null;
        IEnumerator? cursor = null;
        try
        {
            var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (type is null) return Unknown();
            locator = Activator.CreateInstance(type);
            if (locator is null) return Unknown();
            // Local, ordinary WMI only. 0x80 limits connection waiting; the caller
            // must also bound the backend process lifetime if WMI stops responding.
            services = ((dynamic)locator).ConnectServer(".", "root\\cimv2",
                Type.Missing, Type.Missing, Type.Missing, Type.Missing, 0x80);
            const string query = "SELECT Name, Present, ConfigManagerErrorCode FROM Win32_PnPEntity " +
                "WHERE Name = 'ILCE-7RM5' OR Name = 'Sony ILCE-7RM5'";
            results = ((dynamic)services).ExecQuery(query, "WQL", 0x30);
            cursor = ((IEnumerable)results).GetEnumerator();
            var entries = new List<Entry>();
            while (cursor.MoveNext())
            {
                object row = cursor.Current;
                try
                {
                    entries.Add(new Entry(
                        Property(row, "Name") as string,
                        Property(row, "Present") as bool?,
                        ErrorCode(Property(row, "ConfigManagerErrorCode"))));
                }
                finally { Release(row); }
            }
            return Evaluate(entries);
        }
        finally
        {
            Release(cursor);
            Release(results);
            Release(services);
            Release(locator);
        }
    }

    [SupportedOSPlatform("windows")]
    private static object? Property(object row, string name)
    {
        object? properties = null, property = null;
        try
        {
            properties = ((dynamic)row).Properties_;
            property = ((dynamic)properties).Item(name, 0);
            return ((dynamic)property).Value;
        }
        finally { Release(property); Release(properties); }
    }

    private static uint? ErrorCode(object? value) => value switch
    {
        uint n => n,
        int n when n >= 0 => (uint)n,
        ushort n => n,
        short n when n >= 0 => (uint)n,
        byte n => n,
        long n when n >= 0 && n <= uint.MaxValue => (uint)n,
        ulong n when n <= uint.MaxValue => (uint)n,
        _ => null
    };

    [SupportedOSPlatform("windows")]
    private static void Release(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.ReleaseComObject(value); }
        catch (InvalidComObjectException) { }
    }
}
