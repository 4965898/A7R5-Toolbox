using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private async Task ProfileEditor(string? original, bool stay = false)
    {
        var name = new TextBox { Header = "本地别名", Text = original ?? "", PlaceholderText = "例如 我的 A7R V", MaxLength = 64, IsReadOnly = original != null };
        var v = new TextBox { Header = "机身上实际显示的版本", Text = original == null ? "" : profiles[original], PlaceholderText = "4.00", MaxLength = 4 };
        var panel = Stack(name, v, Note("在相机「设置」→「设置选项」→「版本」中查看机身版本。保存只更新本地记录，不修改相机。"));
        var warning = Note("");
        panel.Children.Add(warning);
        while (await Dialog(original == null ? "添加本地机身" : "更正当前机身版本", panel, "保存记录") == ContentDialogResult.Primary)
        {
            string alias = name.Text.Trim();
            if (alias.Length == 0) warning.Text = "请填写本地别名。";
            else if (original == null && profiles.ContainsKey(alias)) warning.Text = "这个名称已有记录，请换一个。";
            else if (!VersionOk(v.Text)) warning.Text = "请按 4.xx 格式填写。";
            else
            {
                await core.Call(["profile", "--camera=" + alias, "--current", v.Text]);
                await Reload(alias);
                if (!stay) await HistoryPage();
                Tell("本地记录已保存", alias + "  ·  " + v.Text, InfoBarSeverity.Success);
                return;
            }
            // Keep values while re-opening a fresh dialog with the validation message.
            var copy = Stack();
            while (panel.Children.Count != 0) { var child = panel.Children[0]; panel.Children.RemoveAt(0); copy.Children.Add(child); }
            panel = copy;
        }
    }
    private async Task ImportHistory()
    {
        if (await SelectFile(".json") is not string path) return;
        if (await Dialog("导入本地记录", "只导入你信任的工具箱导出文件。导入后请检查实际机身版本。同名机身不会被覆盖。", "导入") != ContentDialogResult.Primary) return;
        var profile = await core.Call(["import", path]);
        await Reload(profile.TextOf("name"));
        await HistoryPage();
        Tell("导入成功", "请核对机身版本。导入记录不含原电脑的文件目录。", InfoBarSeverity.Success);
    }
    private async Task ExportHistory(string name)
    {
        if (await SelectFolder() is not string folder) return;
        LocalFolder(folder);
        string target = Path.Combine(folder, $"A7R5-记录-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        await core.Call(["export", "--camera=" + name, target]);
        await Dialog("已导出本地记录", Stack(Note(target), Note("内含机身别名、显示版本和校验摘要，请自行保管。")));
    }

    private async Task HistoryPage()
    {
        Header("本地记录", "登记实际机身版本，查看已生成的固件。所有记录仅保存在这台电脑上。");
        Other.Children.Clear();
        var actions = Row(ActionButton("添加机身", () => ProfileEditor(null)), ActionButton("导入记录", ImportHistory));
        if (profiles.Count == 0)
        {
            Other.Children.Add(Card(TitleText("还没有机身记录"), Note("可以直接在生成页填写版本，首次生成时会建立记录。也可以在这里手动登记。"), actions));
            return;
        }
        string name = active ?? profiles.Keys.First();
        var select = new ComboBox { ItemsSource = profiles.Keys.ToArray(), SelectedItem = name, MinWidth = 180, MaxWidth = 285, VerticalAlignment = VerticalAlignment.Center };
        select.SelectionChanged += async (s, e) =>
        {
            if (!busy && select.SelectedItem is string chosen && chosen != name)
                await Guard(async () => { ChooseName(chosen); await HistoryPage(); });
        };
        var summary = Row(select, TitleText("当前版本   " + profiles[name]), ActionButton("更正版本", () => ProfileEditor(name)));
        actions.Children.Add(ActionButton("导出记录", () => ExportHistory(name)));
        Other.Children.Add(Card(summary, actions));
        var snapshot = await core.Call(["history", "--camera=" + name]);
        var packages = snapshot.GetProperty("packages").EnumerateArray().ToArray();
        var events = snapshot.GetProperty("events").EnumerateArray().Reverse().ToArray();
        var dates = events.Where(r => r.TextOf("kind") == "generated").GroupBy(r => r.TextOf("batch")).ToDictionary(g => g.Key, g => LocalDate(g.First()));
        if (packages.Any(i => i.TextOf("status") == "installed" && string.CompareOrdinal(i.TextOf("version"), profiles[name]) > 0))
            Other.Children.Add(Note("存在尚未核实的安装记录。再次生成前，请到相机上查看版本，再点下方的「登记进度」。"));
        if (packages.Length == 0) Other.Children.Add(Card(TitleText("暂时没有生成记录"), Note("新生成的功能包和恢复包会在这里成对显示。")));
        foreach (var batch in packages.GroupBy(p => p.TextOf("batch")).Reverse())
        {
            var block = Stack(TitleText(dates.GetValueOrDefault(batch.Key, "生成记录") + "    ·    " + batch.Key[..8]));
            foreach (var item in batch.OrderBy(i => i.TextOf("role")))
            {
                var role = item.TextOf("role"); var version = item.TextOf("version"); var state = item.TextOf("status");
                string folder = item.TextOf("folder");
                var line = Row(TitleText($"{Label(role)}   {version}"), Note("内容 " + ContentLabel(item.TextOf("baseline")) + "   ·   " + Phase(state)));
                var opts = Row(ActionButton("查看摘要", async () => { await Dialog("生成记录", Details(item)); }));
                if (folder.Length > 0)
                {
                    opts.Children.Add(ActionButton("打开目录", () => OpenFolder(Path.Combine(folder, role + "_" + version))));
                }
                if (state is not ("confirmed" or "unchanged") && string.CompareOrdinal(version, profiles[name]) > 0)
                    opts.Children.Add(ActionButton("登记进度", () => Record(name, item), state == "installed"));
                if (role == "main" && state is not ("confirmed" or "unchanged"))
                    opts.Children.Add(ActionButton("首次安装", () => ShowInstall(item.TextOf("batch"))));
                block.Children.Add(line);
                block.Children.Add(opts);
            }
            Other.Children.Add(Card(block));
        }
        var timeline = Stack();
        foreach (var row in events)
            timeline.Children.Add(Note(LocalDate(row) + "    " + Phase(row.TextOf("kind")) + "   " + Label(row.TextOf("role")) + " " + row.TextOf("version")));
        Other.Children.Add(new Expander { Header = "全部操作记录", Content = timeline, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
    }
    private static string LocalDate(JsonElement e) => DateTimeOffset.TryParse(e.TextOf("time"), out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd  HH:mm") : "本地记录";
    private async Task Record(string camera, JsonElement item)
    {
        string version = item.TextOf("version"), role = item.TextOf("role");
        string[] statuses = ["generated", "copied", "installed", "confirmed"];
        var choices = statuses.Skip(Array.IndexOf(statuses, item.TextOf("status")) + 1).ToArray();
        if (item.TextOf("status") == "installed") choices = ["unchanged", "confirmed"];
        var chooser = new ComboBox
        {
            ItemsSource = choices.Select(k => k switch
            {
                "copied" => "我已复制到卡",
                "installed" => "我已安装，尚未核实版本",
                "unchanged" => "更新未生效，机身仍显示 " + profiles[camera],
                _ => "我已在机身上看到 " + version
            }).ToArray(),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (await Dialog("登记" + Label(role) + " " + version, Stack(TitleText(camera), chooser, Note("只登记已完成的操作。选择「我已在机身上看到」会更新本地当前版本。工具不会操作相机或存储卡。")), "保存") != ContentDialogResult.Primary) return;
        var target = choices[chooser.SelectedIndex];
        string[] extra = [];
        if (item.TextOf("status") == "installed")
        {
            var input = new TextBox { Header = "机身菜单显示的版本", MaxLength = 4, PlaceholderText = "4.xx" };
            if (await Dialog("核实本次更新结果", Stack(TitleText(camera), input,
                    Note("请在更新已结束、机身恢复正常菜单后填写。仍在更新或结果不明时请取消。")),
                    "按实际版本登记") != ContentDialogResult.Primary) return;
            if (input.Text != (target == "unchanged" ? profiles[camera] : version))
                throw new InvalidDataException("输入的实际版本与所选结果不符，未修改原记录。");
            if (target == "unchanged") extra = ["--observed", input.Text];
        }
        await core.Call(["record", "--camera=" + camera, "--role", role, "--batch", item.TextOf("batch"), "--status", target, .. extra]);
        await Reload(camera);
        await HistoryPage();
    }
}
