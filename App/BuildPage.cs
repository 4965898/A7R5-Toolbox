using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.Storage;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private static StackPanel Stack(params UIElement[] controls)
    {
        var p = new StackPanel { Spacing = 11 };
        foreach (var c in controls) p.Children.Add(c);
        return p;
    }
    private static StackPanel Row(params UIElement[] controls)
    {
        var p = Stack(controls); p.Orientation = Orientation.Horizontal;
        return p;
    }
    private static Border Card(params UIElement[] controls) => new()
    {
        Style = (Style)Application.Current.Resources["Card"],
        Child = Stack(controls)
    };
    private static TextBlock TitleText(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["Section"] };
    private static TextBlock Note(string text) => new() { Text = text, IsTextSelectionEnabled = true, Style = (Style)Application.Current.Resources["Note"] };
    private Button ActionButton(string title, Func<Task> action, bool accent = false)
    {
        var b = new Button { Content = title, MinHeight = 44, Padding = new Thickness(16, 8, 16, 8) };
        if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click += async (_, _) => await Guard(action);
        return b;
    }
    private static async Task OpenFolder(string folder)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(Lang.Get("BuildPage.OpenFolder.1"));
        if (!await Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(folder)))
            throw new IOException(Lang.Get("BuildPage.OpenFolder.2"));
    }
    private async void Begin(object s, RoutedEventArgs e) => await Guard(async () =>
    {
        if (Invalid() is string issue) throw new InvalidOperationException(issue);
        string name = NameOfCamera, v = BodyVersion.Text, main = MainNo, rescue = RescueNo, folder = outputFolder;
        LocalFolder(folder);
        if (active != null)
            await core.Call(["plan", "--camera=" + name, "--target", main, "--rescue", rescue]);
        var content = Stack(TitleText(Lang.F("BuildPage.Begin.1", name, v)),
            Note(Lang.F("BuildPage.Begin.2", main, FeatureLabel(Selection), rescue)),
            Note(Lang.Get("BuildPage.Begin.3") + folder),
            Note(Lang.Get("BuildPage.Begin.4")));
        if (Selection != 15) content.Children.Add(Note(Lang.Get("BuildPage.Begin.5")));
        if (active == null) content.Children.Add(Note(Lang.Get("BuildPage.Begin.6")));
        if (await Dialog(Lang.Get("BuildPage.Begin.7"), content, Lang.Get("BuildPage.Begin.8")) != ContentDialogResult.Primary) return;
        if (active == null)
        {
            if ((await core.Call(["list"])).EnumerateArray().Any(i => i.TextOf("name") == name))
                throw new InvalidOperationException(Lang.Get("BuildPage.Begin.9"));
            await core.Call(["profile", "--camera=" + name, "--current", v]);
            var mode = Mode.SelectedIndex;
            await Reload(name);
            Mode.SelectedIndex = mode;
            if (mode == 1) { MainNumber.Text = main; BackupNumber.Text = rescue; }
        }
        await GeneratePair(name, v, main, rescue, folder);
    });

    private async Task GeneratePair(string name, string v, string main, string rescue, string folder)
    {
        UseBuilder(false);
        Header(Lang.Get("BuildPage.GeneratePair.1"), Lang.F("BuildPage.GeneratePair.2", name, main, rescue));
        var progress = new ProgressBar { Maximum = 9, Minimum = 0, IsIndeterminate = true };
        var stage = TitleText(Lang.Get("BuildPage.GeneratePair.3"));
        var detail = Note(Lang.Get("BuildPage.GeneratePair.4"));
        var cancel = new Button { Content = Lang.Get("BuildPage.GeneratePair.5") };
        string flag = Path.Combine(Path.GetTempPath(), "R5-" + Guid.NewGuid().ToString("N") + ".cancel");
        cancelFile = flag;
        cancel.Click += (_, _) =>
        {
            try
            {
                using var signal = File.Open(flag, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                cancel.IsEnabled = false;
                stage.Text = Lang.Get("BuildPage.GeneratePair.6");
                detail.Text = Lang.Get("BuildPage.GeneratePair.7");
            }
            catch (Exception ex) { Error(ex); }
        };
        Other.Children.Add(Card(stage, progress, detail, cancel));
        Scroller.IsEnabled = true;
        try
        {
            var pair = await core.Make(name, v, main, rescue, files[Firmware.R5], files[Firmware.Cr], folder, flag, s =>
            {
                if (!cancel.IsEnabled) return;
                progress.IsIndeterminate = false;
                progress.Value = s.Number - 1;
                stage.Text = $"{s.Number} / 9    {s.Message}";
                if (s.Number == 9) cancel.IsEnabled = false;
            }, Selection);
            ResultPage(pair);
        }
        catch (OperationCanceledException)
        {
            await Visit(FirstInstallPreference.BuilderTab);
            Tell(Lang.Get("BuildPage.GeneratePair.8"), Lang.Get("BuildPage.GeneratePair.9"));
        }
        catch { await Visit(FirstInstallPreference.BuilderTab); throw; }
        finally
        {
            cancelFile = null;
            try { File.Delete(flag); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private void ResultPage(JsonElement pair)
    {
        UseBuilder(false);
        Header(Lang.Get("BuildPage.ResultPage.1"), Lang.Get("BuildPage.ResultPage.2"));
        string dir = pair.TextOf("directory");
        Other.Children.Add(Card(TitleText(Lang.Get("BuildPage.ResultPage.3")),
            Note(Lang.Get("BuildPage.ResultPage.4")),
            ActionButton(Lang.Get("BuildPage.ResultPage.5"), () => ShowInstall(pair.TextOf("batch")), true)));
        foreach (var item in pair.GetProperty("artifacts").EnumerateArray())
        {
            var role = item.TextOf("role");
            string version = item.TextOf("version");
            string file = Path.Combine(dir, item.TextOf("file"));
            string description = role == "main" ? ContentLabel(item.TextOf("baseline")) : Lang.Get("BuildPage.ResultPage.6");
            var title = TitleText(Lang.F("BuildPage.ResultPage.7", Label(role), version, item.TextOf("baseline")));
            if (role == "main") title.Foreground = ColorOf("Teal");
            Other.Children.Add(Card(title, Note(description), Note(item.TextOf("file")),
                Row(ActionButton(Lang.Get("BuildPage.ResultPage.8") + Label(role) + Lang.Get("BuildPage.ResultPage.9"), () => OpenFolder(Path.GetDirectoryName(file)!), role == "main"),
                    ActionButton(Lang.Get("BuildPage.ResultPage.10"), async () => { await Dialog(Lang.Get("BuildPage.ResultPage.11"), Details(item)); }))));
        }
        Other.Children.Add(Card(TitleText(Lang.Get("BuildPage.ResultPage.12")), Note(dir), Row(
            ActionButton(Lang.Get("BuildPage.ResultPage.13"), () => OpenFolder(dir)), ActionButton(Lang.Get("BuildPage.ResultPage.14"), () => Visit(FirstInstallPreference.BuilderTab)))));
    }
    private static StackPanel Details(JsonElement item)
    {
        var s = Stack(TitleText(Label(item.TextOf("role")) + " " + item.TextOf("version")),
            Note(Lang.Get("BuildPage.Details.1") + ContentLabel(item.TextOf("baseline"))), Note("SHA-256\n" + item.TextOf("sha256")));
        if (item.TryGetProperty("frames", out var frames)) s.Children.Add(Note(Lang.F("BuildPage.Details.2", frames.GetInt32())));
        if (item.TryGetProperty("members", out var members)) s.Children.Add(Note(Lang.F("BuildPage.Details.3", members.GetInt32())));
        return s;
    }
}
