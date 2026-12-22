using Microsoft.UI.Xaml;
using System.Runtime.InteropServices;

namespace A7R5Toolbox;

public partial class App : Application
{
    private Window? window;
    private static Mutex? instanceMutex;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    public App()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A7RVToolbox");
#if DEBUG
        if (Environment.GetEnvironmentVariable("R5_TEST_ROOT") is { Length: > 0 } testRoot) folder = testRoot;
#endif
        string system = System.Globalization.CultureInfo.CurrentUICulture.Name;
        try { system = Windows.System.UserProfile.GlobalizationPreferences.Languages.FirstOrDefault() ?? system; }
        catch (System.Runtime.InteropServices.COMException) { }
        Lang.Initialize(folder, system);
        InitializeComponent();
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Two Toolbox windows can race on first-install.json and the install
        // record folders. Keep one UI instance; the install backend has its own
        // operation lease.
        instanceMutex = new Mutex(true, @"Local\A7R5Toolbox-UI", out bool firstInstance);
        if (!firstInstance)
        {
            MessageBoxW(0, Lang.Get("App.OnLaunched.1"), "A7R5 Toolbox", 0x40);
            Exit();
            return;
        }
        // WinUI resources become available at launch, after the Application constructor.
        foreach (string key in Lang.MarkupKeys) Resources["Ui." + key] = Lang.Get(key);
        window = new MainWindow();
        window.Activate();
    }
}
