using Microsoft.UI.Xaml;
using System.Runtime.InteropServices;

namespace A7R5Toolbox;

public partial class App : Application
{
    private Window? window;
    private static Mutex? instanceMutex;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    public App() => InitializeComponent();
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Two Toolbox windows can race on first-install.json and the install
        // record folders. Keep one UI instance; the install backend has its own
        // operation lease.
        instanceMutex = new Mutex(true, @"Local\A7R5Toolbox-UI", out bool firstInstance);
        if (!firstInstance)
        {
            MessageBoxW(0, "A7R5 Toolbox 已经在运行。请切换到已打开的窗口。", "A7R5 Toolbox", 0x40);
            Exit();
            return;
        }
        window = new MainWindow();
        window.Activate();
    }
}
