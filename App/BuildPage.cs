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
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("原来的保存目录已移动或不存在，请检查本地文件。");
        if (!await Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(folder)))
            throw new IOException("无法打开文件夹。请使用显示的完整路径手动打开。");
    }
    private async void Begin(object s, RoutedEventArgs e) => await Guard(async () =>
    {
        if (Invalid() is string issue) throw new InvalidOperationException(issue);
        string name = NameOfCamera, v = BodyVersion.Text, main = MainNo, rescue = RescueNo, folder = outputFolder;
        LocalFolder(folder);
        if (active != null)
            await core.Call(["plan", "--camera=" + name, "--target", main, "--rescue", rescue]);
        var content = Stack(TitleText($"{name}   ·   当前 {v}"),
            Note($"功能包显示 {main}　内容 4.47 · 声音、v6 滤镜 · {FeatureLabel(Selection)}\n恢复包显示 {rescue}　备用，恢复 4.44 功能，不支持声音与 v6 滤镜"),
            Note("保存位置\n" + folder),
            Note("只在电脑上生成文件，机身版本不会自动更新。原厂相机可能拒绝自定义固件，恢复包也不能保证修复无法启动的机身。"));
        if (Selection != 15) content.Children.Add(Note("自选组合仅经过电脑端校验，尚未实机验证。请勿直接上机。"));
        if (active == null) content.Children.Add(Note("将按上面的别名和版本建立本地机身记录。"));
        if (await Dialog("确认生成两份固件", content, "开始生成") != ContentDialogResult.Primary) return;
        if (active == null)
        {
            if ((await core.Call(["list"])).EnumerateArray().Any(i => i.TextOf("name") == name))
                throw new InvalidOperationException("其他窗口刚登记了这个名称，请重新选择。");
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
        Header("正在生成固件", $"{name}    ·    功能包 {main}   /   恢复包 {rescue}");
        var progress = new ProgressBar { Maximum = 9, Minimum = 0, IsIndeterminate = true };
        var stage = TitleText("正在准备本地文件");
        var detail = Note("完成后会分别读回两份文件。请保持原厂文件和保存目录可用。");
        var cancel = new Button { Content = "取消生成" };
        string flag = Path.Combine(Path.GetTempPath(), "R5-" + Guid.NewGuid().ToString("N") + ".cancel");
        cancelFile = flag;
        cancel.Click += (_, _) =>
        {
            try
            {
                using var signal = File.Open(flag, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                cancel.IsEnabled = false;
                stage.Text = "正在取消，请等待当前步骤结束";
                detail.Text = "工具会自动清理未完成的文件。";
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
            Tell("已取消生成", "本批次未交付，已保留之前的文件和记录。");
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
        Header("两份固件均已校验通过", "电脑上的文件已核对。机身能否安装取决于更新环境，当前版本未变。");
        string dir = pair.TextOf("directory");
        Other.Children.Add(Card(TitleText("下一步   ·   首次安装"),
            Note("原厂机可检查设备和已有任务。已确认兼容的机身可准备存储卡。"),
            ActionButton("查看本次安装步骤", () => ShowInstall(pair.TextOf("batch")), true)));
        foreach (var item in pair.GetProperty("artifacts").EnumerateArray())
        {
            var role = item.TextOf("role");
            string version = item.TextOf("version");
            string file = Path.Combine(dir, item.TextOf("file"));
            string description = role == "main" ? ContentLabel(item.TextOf("baseline")) : "仅在需要恢复拍摄时备用。请单独保管，无需连续安装两包。";
            var title = TitleText($"{Label(role)}   {version}     ·     内容基于 {item.TextOf("baseline")}");
            if (role == "main") title.Foreground = ColorOf("Teal");
            Other.Children.Add(Card(title, Note(description), Note(item.TextOf("file")),
                Row(ActionButton("打开" + Label(role) + "文件夹", () => OpenFolder(Path.GetDirectoryName(file)!), role == "main"),
                    ActionButton("查看校验信息", async () => { await Dialog("校验信息", Details(item)); }))));
        }
        Other.Children.Add(Card(TitleText("保存位置"), Note(dir), Row(
            ActionButton("查看本次文件", () => OpenFolder(dir)), ActionButton("返回生成页", () => Visit(FirstInstallPreference.BuilderTab)))));
    }
    private static StackPanel Details(JsonElement item)
    {
        var s = Stack(TitleText(Label(item.TextOf("role")) + " " + item.TextOf("version")),
            Note("功能基线  " + ContentLabel(item.TextOf("baseline"))), Note("SHA-256\n" + item.TextOf("sha256")));
        if (item.TryGetProperty("frames", out var frames)) s.Children.Add(Note($"校验帧数   {frames.GetInt32():N0}"));
        if (item.TryGetProperty("members", out var members)) s.Children.Add(Note($"比对成员   {members.GetInt32():N0}"));
        return s;
    }
}
