using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using Microsoft.Windows.Storage.Pickers;
using System.Text.Json;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;
using WinRT.Interop;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow : Window
{
    private readonly CoreClient core;
    private readonly Dictionary<string, string> profiles = new();
    private readonly Dictionary<Firmware, string> files = new();
    private bool ready, busy, swapping, initialized;
    private string? cancelFile;
    private string? active;
    private int page = FirstInstallPreference.BuilderTab;
    private nint Handle => WindowNative.GetWindowHandle(this);
    private string NameOfCamera => Alias.Visibility == Visibility.Visible ? Alias.Text.Trim() : Camera.SelectedItem as string ?? "";
    private string MainNo => Mode.SelectedIndex==2 ? Candidate.MainVersion : Mode.SelectedIndex==1 ? MainNumber.Text.Trim() : Next(BodyVersion.Text, 1);
    private string RescueNo => Mode.SelectedIndex==2 ? Candidate.RescueVersion : Mode.SelectedIndex==1 ? BackupNumber.Text.Trim() : Next(BodyVersion.Text, 2);
    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    private static Brush ColorOf(string key) => (Brush)Application.Current.Resources[key];

    public MainWindow()
    {
        InitializeComponent();
        InitLanguages();
        MakeTabs();
        displaySettings.TextScaleFactorChanged += TextScaleChanged;
        Closed += (_, _) => { displaySettings.TextScaleFactorChanged -= TextScaleChanged; StopAudio(); };
        BuildLabel.Text = "v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        string dir = AppContext.BaseDirectory;
        string? db = null;
#if DEBUG
        if (PreviewDir != null) { dir = PreviewDir; db = Path.Combine(dir, "demo.sqlite3"); }
#endif
        core = new(Path.Combine(dir, "R5Core", "R5Core.exe"), db);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "A7R5.ico"));
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = GetDpiForWindow(Handle) / 96.0;
        int w = Math.Min(area.Width, (int)(1180 * scale)), h = Math.Min(area.Height, (int)(860 * scale));
        AppWindow.MoveAndResize(new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Math.Min(area.Width, (int)(865 * scale));
            p.PreferredMinimumHeight = Math.Min(area.Height, (int)(585 * scale));
        }
        AppWindow.Closing += (_, e) =>
        {
            if (busy) { e.Cancel = true; Tell(Lang.Get("MainWindow.1"), cancelFile != null ? Lang.Get("MainWindow.2") : Lang.Get("MainWindow.3"), InfoBarSeverity.Warning); }
        };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    private readonly Windows.UI.ViewManagement.UISettings displaySettings = new();
    private double TextScale => displaySettings.TextScaleFactor;
    private Action? reflowPage;

    private void TextScaleChanged(Windows.UI.ViewManagement.UISettings sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            LayoutForWidth(Root.ActualWidth);
            reflowPage?.Invoke();
        });
    }

    private void SizeUpdated(object sender, SizeChangedEventArgs e) => LayoutForWidth(e.NewSize.Width);

    private void LayoutForWidth(double width)
    {
        if (ContentArea == null || Badge == null || FeaturePanel == null || MainHint == null || RescueHint == null) return;
        double extra = Math.Max(0, TextScale - 1);
        // Keep the navigation labels and actions visible before optional branding.
        bool longLabels = Lang.Active == Lang.English;
        bool tight = width < (longLabels ? 920 : 825) + 300 * extra;
        BrandTitle.Visibility = Show(width >= (longLabels ? 1030 : 890) + 410 * extra);
        Badge.Visibility = Show(width > (longLabels ? 1140 : 1010) + 490 * extra);
        foreach (Button tab in Tabs.Children)
        {
            double pad = tight ? 8 : 15;
            tab.Padding = new Thickness(pad, 8, pad, 8);
            if (tab.Content is StackPanel row && row.Children[0] is FontIcon icon)
                icon.Visibility = Show(!tight);
        }
        Grid.SetRowSpan(FilterActions, extra > 0 ? 1 : 2);
        Grid.SetRowSpan(HelpButton, extra > 0 ? 1 : 2);
        Grid.SetColumnSpan(Subheading, extra > 0 ? 2 : 1);

        bool compact = width < 1000;
        bool narrow = Math.Min(width, ContentArea.MaxWidth) < 975 + 650 * extra;
        bool wrapMode = extra > .6;
        ModeColumn.Width = new GridLength(wrapMode ? 0 : 1.1, GridUnitType.Star);
        Grid.SetRow(VersionModePanel, wrapMode ? 1 : 0);
        Grid.SetColumn(VersionModePanel, wrapMode ? 0 : 2);
        Grid.SetColumnSpan(VersionModePanel, wrapMode ? 3 : 1);
        Grid.SetRow(FeaturePanel, narrow ? 1 : 0);
        Grid.SetColumn(FeaturePanel, narrow ? 0 : 1);
        RightColumn.Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        ContentArea.Padding = compact ? new Thickness(18, 16, 14, 16) : new Thickness(30, 18, 26, 18);
        RescueHint.Visibility = MainHint.Visibility = Show(width >= 925 && extra < .35);
    }
    private async void Loaded(object sender, RoutedEventArgs e)
    {
        if (initialized) return;
        initialized = true;
        Nav.SelectedIndex = FirstInstallPreference.BuilderTab;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        SetFolder(Path.Combine(local, "Downloads", "A7R5 固件"));
        try
        {
            SetBusy(true);
            await Reload();
        }
        catch (Exception ex) { Error(ex); ChooseName(null); }
        finally { ready = true; SetBusy(false); }
#if DEBUG
        if (PreviewDir == TestFolder) Nav.SelectedIndex = FirstInstallPreference.FiltersTab;
        else if (PreviewDir != null && Environment.GetEnvironmentVariable("R5_TEST_WELCOME") != "1") await Preview();
        else await Guard(FirstLaunch);
#else
        await Guard(FirstLaunch);
#endif
        if (Environment.IsPrivilegedProcess && !Notice.IsOpen)
            Tell(Lang.Get("MainWindow.Loaded.1"),
                Lang.Get("MainWindow.Loaded.2")
                + Lang.Get("MainWindow.Loaded.3"),
                InfoBarSeverity.Informational);
    }
    private void Tell(string title, string body, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        Notice.ActionButton = null;
        Notice.Title = title;
        Notice.Message = body;
        Notice.Severity = severity;
        Notice.IsOpen = true;
    }
    private void Error(Exception ex) => Tell(Lang.Get("MainWindow.Error.1"), Lang.Message(ex.Message), InfoBarSeverity.Error);
    private void SetBusy(bool value)
    {
        busy = value;
        TopBar.IsHitTestVisible = Nav.IsEnabled = HelpButton.IsEnabled = Scroller.IsEnabled = !value;
        Refresh();
    }
    private async Task Guard(Func<Task> work)
    {
        if (busy) return;
        Notice.IsOpen = false;
        SetBusy(true);
        try { await work(); }
        catch (Exception ex) { Error(ex); }
        finally { SetBusy(false); }
    }

    private async Task Reload(string? select = null)
    {
        var list = await core.Call(["list"]);
        profiles.Clear();
        foreach (var p in list.EnumerateArray()) profiles.Add(p.TextOf("name"), p.TextOf("current"));
        swapping = true;
        Camera.Items.Clear();
        foreach (var name in profiles.Keys) Camera.Items.Add(name);
        Camera.Items.Add(Lang.Get("MainWindow.Reload.1"));
        swapping = false;
        ChooseName(select != null && profiles.ContainsKey(select) ? select : profiles.Keys.FirstOrDefault());
    }
    private void ChooseName(string? name)
    {
        swapping = true;
        bool fresh = name == null;
        active = name;
        Camera.SelectedIndex = fresh ? profiles.Count : Camera.Items.IndexOf(name);
        Camera.Visibility = Show(!fresh);
        Alias.Visibility = Show(fresh);
        NewControls.Visibility = Show(fresh && profiles.Count > 0);
        Alias.Text = profiles.Count == 0 ? Lang.Get("MainWindow.NewCamera") : "";
        BodyVersion.Text = name != null ? profiles[name] : "";
        BodyVersion.IsReadOnly = !fresh; ChangeVersion.Visibility = Show(!fresh);
        Mode.SelectedIndex = 2;
        swapping = false;
        Refresh();
    }
    private async void CorrectVersion(object s, RoutedEventArgs e) => await Guard(() => ProfileEditor(active, true));
    private void BackToCameras(object s, RoutedEventArgs e) => ChooseName(profiles.Keys.FirstOrDefault());
    private void CameraChanged(object s, SelectionChangedEventArgs e)
    {
        if (!ready || swapping || Camera.SelectedIndex < 0) return;
        ChooseName(Camera.SelectedIndex == profiles.Count ? null : Camera.SelectedItem as string);
    }
    private readonly Dictionary<(string Camera, string Version), (string Main, string Backup)> customNumbers = new();
    private bool fillingNumbers;
    private void ModeChanged(object s, SelectionChangedEventArgs e)
    {
        if (Manual == null) return;
        var custom = Mode.SelectedIndex == 1;
        Manual.Visibility = Show(custom);
        if (custom)
        {
            var version = BodyVersion.Text;
            if (!customNumbers.TryGetValue((NameOfCamera, version), out var pair))
                pair = (Next(version, 1), Next(version, 2));
            fillingNumbers = true;
            try { MainNumber.Text = pair.Main; BackupNumber.Text = pair.Backup; }
            finally { fillingNumbers = false; }
        }
        Refresh();
    }
    private void Edited(TextBox s, TextBoxTextChangingEventArgs e)
    {
        if (ready && !swapping && !fillingNumbers && Mode.SelectedIndex == 1 &&
            (s == MainNumber || s == BackupNumber))
            customNumbers[(NameOfCamera, BodyVersion.Text)] = (MainNumber.Text, BackupNumber.Text);
        Refresh();
    }
    private string? Invalid()
    {
        if (!files.ContainsKey(Firmware.R5)) return Lang.Get("MainWindow.Invalid.1");
        if (!files.ContainsKey(Firmware.Cr)) return Lang.Get("MainWindow.Invalid.2");
        if (NameOfCamera.Length == 0) return Lang.Get("MainWindow.Invalid.3");
        if (active == null && profiles.ContainsKey(NameOfCamera)) return Lang.Get("MainWindow.Invalid.4");
        if (Mode.SelectedIndex==2 && VersionOk(BodyVersion.Text) && string.CompareOrdinal(BodyVersion.Text,Candidate.MainVersion)>=0)
            return Lang.Get("MainWindow.Invalid.5");
        return Problem(BodyVersion.Text, MainNo, RescueNo);
    }
    private void Refresh()
    {
        if (!ready || swapping) return;
        MainPreview.Text = MainNo == "" ? "—" : MainNo;
        RescuePreview.Text = RescueNo == "" ? "—" : RescueNo;
        string? reason = Invalid();
        Hint.Text = reason ?? Lang.Get("MainWindow.Refresh.1");
        var issue = Problem(BodyVersion.Text, MainNo, RescueNo);
        VersionNote.Text = issue != null && BodyVersion.Text.Length > 0 ? issue :
            Lang.Get("MainWindow.Refresh.2");
        UpdateFeatures();
        Generate.IsEnabled = !busy && reason == null;
    }
    private async void Navigate(object s, SelectionChangedEventArgs e)
    {
        if (ready && !busy && Nav.SelectedIndex >= 0) await Guard(() => OpenPage(Nav.SelectedIndex));
    }
    private void Header(string title, string sub)
    {
        Heading.Text = title; Subheading.Text = sub;
        Scroller.ChangeView(null, 0, null, true);
    }
    private void UseBuilder(bool show)
    {
        Builder.Visibility = Footer.Visibility = Show(show);
        Other.Visibility = Show(!show);
        FilterActions.Children.Clear();
        FilterActions.Visibility = Visibility.Collapsed;
        reflowPage = null;
        Other.Children.Clear();
        HelpButton.Visibility = Show(show);
    }
    private async Task OpenPage(int to)
    {
        StopAudio(); Highlight(to); page = to; UseBuilder(to == FirstInstallPreference.BuilderTab);
        switch (to)
        {
            case 7: await Home(); break;
            case 8: SoundPage(); break;
            case 9: FirmwareDesk(); break;
            case 10: await DriverPage(); break;
            case FirstInstallPreference.BuilderTab: Header(Lang.Get("Builder.5"), Lang.Get("MainWindow.OpenPage.1")); Refresh(); break;
            case 4: await HistoryPage(); break;
            case 5: VerifyPage(); break;
            case 6: HelpPage(); break;
            case FirstInstallPreference.FiltersTab: FilterPage(); break;
            case FirstInstallPreference.InstallTab: await InstallPage(); break;
            case 3: await RecoveryPage(); break;
        }
    }
    private void Guide(object sender, RoutedEventArgs e) => Nav.SelectedIndex = FirstInstallPreference.InstallTab;
    private async Task<ContentDialogResult> Dialog(string title, object content, string? yes = null)
    {
        if (page == FirstInstallPreference.InstallTab && content is StackPanel fields)
            content = InstallDialogBody(fields);
        var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, Title = title, Content = content, CloseButtonText = yes == null ? Lang.Get("MainWindow.Dialog.1") : Lang.Get("MainWindow.Dialog.2") };
        if (yes != null) dialog.PrimaryButtonText = yes;
        return await dialog.ShowAsync();
    }
    private async void VersionHelp(object s, RoutedEventArgs e) => await Guard(async () =>
    {
        await Dialog(Lang.Get("MainWindow.VersionHelp.1"), Lang.Get("MainWindow.VersionHelp.2"));
    });
    private async void Downloads(object s, RoutedEventArgs e) => await Guard(async () => { await Dialog(Lang.Get("MainWindow.Downloads.1"), DownloadLinks()); });
    private string outputFolder = "";
    private void SetFolder(string dest)
    {
        outputFolder = dest;
        string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Folder.Text = dest == Path.Combine(baseDir, "Downloads", "A7R5 固件") ? Lang.Get("MainWindow.SetFolder.1") : dest;
        ToolTipService.SetToolTip(Folder, dest);
    }
    private static void LocalFolder(string dest)
    {
        if (!Path.IsPathFullyQualified(dest) || dest.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(dest)!).DriveType != DriveType.Fixed)
            throw new IOException(Lang.Get("MainWindow.LocalFolder.1"));
    }
    private async Task<string?> SelectFolder()
    {
        // Microsoft.Windows.Storage.Pickers also works while the app runs
        // elevated; Windows.Storage.Pickers.FileOpenPicker throws E_FAIL there.
        FolderPicker picker = new(AppWindow.Id);
        return (await picker.PickSingleFolderAsync())?.Path;
    }
    private async Task<string?> SelectFile(string ext)
    {
        FileOpenPicker picker = new(AppWindow.Id);
        picker.FileTypeFilter.Add(ext);
        return (await picker.PickSingleFileAsync())?.Path;
    }
    private async void ChooseFolder(object s, RoutedEventArgs e) => await Guard(async () =>
    {
        if (await SelectFolder() is string path) { LocalFolder(path); SetFolder(path); }
    });
    private async void PickFirmware(object s, RoutedEventArgs e) => await Guard(PickFirmwareFiles);
    private async Task PickFirmwareFiles()
    {
        try
        {
            FileOpenPicker picker = new(AppWindow.Id);
            picker.FileTypeFilter.Add(".dat");
            var selected = await picker.PickMultipleFilesAsync();
            if (selected.Count > 0) await ImportFirmware(selected.Select(i => i.Path).ToArray());
        }
        catch (Exception ex)
        {
            Tell(Lang.Get("MainWindow.PickFirmwareFiles.1"), Lang.F("MainWindow.PickFirmwareFiles.2", ex.HResult), InfoBarSeverity.Warning);
        }
    }
    private bool CanDrop => !busy && page == FirstInstallPreference.BuilderTab && Builder.Visibility == Visibility.Visible;
    private void Dragging(object sender, DragEventArgs e)
    {
        if (CanDrop && e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy; e.DragUIOverride.Caption = Lang.Get("MainWindow.Dragging.1"); e.Handled = true;
        }
    }
    private static async Task<string[]> ReadDrop(DragEventArgs e)
    {
        var def = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            return items.Select(i => i.Path).ToArray();
        }
        finally { def.Complete(); }
    }

    private async void Dropped(object s, DragEventArgs e)
    {
        if (!CanDrop || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.Copy;
        // Request paths while the target is enabled. Release the drop before hashing large DATs.
        var pending = ReadDrop(e);
        await Guard(async () =>
        {
            string[] paths;
            try { paths = await pending; }
            catch (Exception ex)
            {
                ImportWarning(Lang.Get("MainWindow.Dropped.1"), Lang.F("MainWindow.Dropped.2", ex.HResult));
                return;
            }
            await ImportFirmware(paths);
        });
    }

    private void ImportWarning(string title, string message)
    {
        Tell(title, message, InfoBarSeverity.Warning);
        Notice.ActionButton = ActionButton(Lang.Get("MainWindow.ImportWarning.1"), PickFirmwareFiles);
    }

    private async Task ImportFirmware(string[] entries)
    {
        string[] paths;
        try { paths = await Task.Run(() => Firmware.ResolveInputs(entries)); }
        catch (InvalidDataException ex) { ImportWarning(Lang.Get("MainWindow.ImportFirmware.1"), ex.Message); return; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ImportWarning(Lang.Get("MainWindow.ImportFirmware.2"), Lang.F("MainWindow.ImportFirmware.3", ex.HResult));
            return;
        }
        await AddFiles(paths);
    }
    private async Task AddFiles(string[] paths)
    {
        var added = new HashSet<Firmware>();
        var errors = new List<string>();
        foreach (var path in paths)
        {
            Hint.Text = Lang.Get("MainWindow.AddFiles.1") + Path.GetFileName(path) + " …";
            try
            {
                var item = await Firmware.Identify(path);
                if (!added.Add(item)) { errors.Add(Lang.Get("MainWindow.AddFiles.2")); continue; }
                files[item] = path;
                bool first = item == Firmware.R5;
                var icon = first ? R5Icon : CrIcon;
                icon.Glyph = "\uE73E";
                (first ? R5Plus : CrPlus).Glyph = "\uE8AB";
                var label = first ? R5Path : CrPath;
                label.Text = Lang.Get("MainWindow.AddFiles.3") + Path.GetFileName(path);
                ToolTipService.SetToolTip(first ? R5Button : CrButton, path + Lang.Get("MainWindow.AddFiles.4"));
            }
            catch (Exception ex) { errors.Add(ex.Message); }
        }
        if (errors.Count > 0) ImportWarning(Lang.Get("MainWindow.AddFiles.5"), string.Join("\n", errors.Distinct()) + Lang.Get("MainWindow.AddFiles.6"));
    }
}
