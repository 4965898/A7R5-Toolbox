using Microsoft.Win32;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    // Read-only PnP service lookup used by connection evidence. Driver installation
    // and removal are performed only by the elevated InstallBackend request.
    private static string? ReadNodeService(string instance)
    {
        using var node = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instance, false);
        return node?.GetValue("Service") as string;
    }
}
