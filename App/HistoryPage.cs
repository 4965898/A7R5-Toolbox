using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private async Task ProfileEditor(string? original, bool stay = false)
    {
        var name = new TextBox { Header = Lang.Get("HistoryPage.ProfileEditor.1"), Text = original ?? "", PlaceholderText = Lang.Get("HistoryPage.ProfileEditor.2"), MaxLength = 64, IsReadOnly = original != null };
        var v = new TextBox { Header = Lang.Get("HistoryPage.ProfileEditor.3"), Text = original == null ? "" : profiles[original], PlaceholderText = "4.00", MaxLength = 4 };
        var panel = Stack(name, v, Note(Lang.Get("HistoryPage.ProfileEditor.4")));
        var warning = Note("");
        panel.Children.Add(warning);
        while (await Dialog(original == null ? Lang.Get("HistoryPage.ProfileEditor.5") : Lang.Get("HistoryPage.ProfileEditor.6"), panel, Lang.Get("HistoryPage.ProfileEditor.7")) == ContentDialogResult.Primary)
        {
            string alias = name.Text.Trim();
            if (alias.Length == 0) warning.Text = Lang.Get("HistoryPage.ProfileEditor.8");
            else if (original == null && profiles.ContainsKey(alias)) warning.Text = Lang.Get("HistoryPage.ProfileEditor.9");
            else if (!VersionOk(v.Text)) warning.Text = Lang.Get("HistoryPage.ProfileEditor.10");
            else
            {
                await core.Call(["profile", "--camera=" + alias, "--current", v.Text]);
                await Reload(alias);
                if (!stay) await HistoryPage();
                Tell(Lang.Get("HistoryPage.ProfileEditor.11"), alias + "  ·  " + v.Text, InfoBarSeverity.Success);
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
        if (await Dialog(Lang.Get("HistoryPage.ImportHistory.1"), Lang.Get("HistoryPage.ImportHistory.2"), Lang.Get("FilterPage.FilterPage.39")) != ContentDialogResult.Primary) return;
        var profile = await core.Call(["import", path]);
        await Reload(profile.TextOf("name"));
        await HistoryPage();
        Tell(Lang.Get("HistoryPage.ImportHistory.3"), Lang.Get("HistoryPage.ImportHistory.4"), InfoBarSeverity.Success);
    }
    private async Task ExportHistory(string name)
    {
        if (await SelectFolder() is not string folder) return;
        LocalFolder(folder);
        string target = Path.Combine(folder, $"A7R5-记录-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        await core.Call(["export", "--camera=" + name, target]);
        await Dialog(Lang.Get("HistoryPage.ExportHistory.1"), Stack(Note(target), Note(Lang.Get("HistoryPage.ExportHistory.2"))));
    }

    private async Task HistoryPage()
    {
        Header(Lang.Get("Builder.2"), Lang.Get("HistoryPage.HistoryPage.1"));
        Other.Children.Clear();
        var actions = Row(ActionButton(Lang.Get("HistoryPage.HistoryPage.2"), () => ProfileEditor(null)), ActionButton(Lang.Get("CoreClient.Phase.7"), ImportHistory));
        if (profiles.Count == 0)
        {
            Other.Children.Add(Card(TitleText(Lang.Get("HistoryPage.HistoryPage.3")), Note(Lang.Get("HistoryPage.HistoryPage.4")), actions));
            return;
        }
        // A builder draft has no active camera. Never guess between multiple saved records.
        if (active == null && profiles.Count > 1)
        {
            var choose = new ComboBox { ItemTemplate = Camera.ItemTemplate, ItemsSource = profiles.Keys.ToArray(),
                PlaceholderText = Lang.Get("InstallPage.CardGuide.3"), HorizontalAlignment = HorizontalAlignment.Stretch };
            choose.SelectionChanged += async (_, _) =>
            {
                if (!busy && choose.SelectedItem is string picked && profiles.ContainsKey(picked))
                    await Guard(async () => { ChooseName(picked); await HistoryPage(); });
            };
            Other.Children.Add(Card(TitleText(Lang.Get("InstallPage.CardGuide.3")), choose, actions));
            return;
        }
        string name = active ?? profiles.Keys.Single();
        var select = new ComboBox { ItemTemplate = Camera.ItemTemplate, ItemsSource = profiles.Keys.ToArray(), SelectedItem = name, MinWidth = 180, MaxWidth = 285, VerticalAlignment = VerticalAlignment.Center };
        select.SelectionChanged += async (s, e) =>
        {
            if (!busy && select.SelectedItem is string chosen && chosen != name)
                await Guard(async () => { ChooseName(chosen); await HistoryPage(); });
        };
        var summary = Row(select, TitleText(Lang.Get("HistoryPage.HistoryPage.5") + profiles[name]), ActionButton(Lang.Get("HistoryPage.HistoryPage.6"), () => ProfileEditor(name)));
        actions.Children.Add(ActionButton(Lang.Get("HistoryPage.HistoryPage.7"), () => ExportHistory(name)));
        if (active == null)
            Other.Children.Add(Card(summary, ActionButton(Lang.Get("HistoryPage.UseCamera"), async () =>
            {
                ChooseName(name);
                await HistoryPage();
            }), actions));
        else Other.Children.Add(Card(summary, actions));
        var snapshot = await core.Call(["history", "--camera=" + name]);
        var packages = snapshot.GetProperty("packages").EnumerateArray().ToArray();
        var events = snapshot.GetProperty("events").EnumerateArray().Reverse().ToArray();
        var dates = events.Where(r => r.TextOf("kind") == "generated").GroupBy(r => r.TextOf("batch")).ToDictionary(g => g.Key, g => LocalDate(g.First()));
        if (packages.Any(i => i.TextOf("status") == "installed" && string.CompareOrdinal(i.TextOf("version"), profiles[name]) > 0))
            Other.Children.Add(Note(Lang.Get("HistoryPage.HistoryPage.8")));
        if (packages.Length == 0) Other.Children.Add(Card(TitleText(Lang.Get("HistoryPage.HistoryPage.9")), Note(Lang.Get("HistoryPage.HistoryPage.10"))));
        foreach (var batch in packages.GroupBy(p => p.TextOf("batch")).Reverse())
        {
            var block = Stack(TitleText(dates.GetValueOrDefault(batch.Key, Lang.Get("HistoryPage.HistoryPage.11")) + "    ·    " + batch.Key[..8]));
            foreach (var item in batch.OrderBy(i => i.TextOf("role")))
            {
                var role = item.TextOf("role"); var version = item.TextOf("version"); var state = item.TextOf("status");
                string folder = item.TextOf("folder");
                var line = Row(TitleText($"{Label(role)}   {version}"), Note(Lang.Get("HistoryPage.HistoryPage.12") + ContentLabel(item.TextOf("baseline")) + "   ·   " + Phase(state)));
                var opts = Row(ActionButton(Lang.Get("HistoryPage.HistoryPage.13"), async () => { await Dialog(Lang.Get("HistoryPage.HistoryPage.11"), Details(item)); }));
                if (folder.Length > 0)
                {
                    opts.Children.Add(ActionButton(Lang.Get("HistoryPage.HistoryPage.14"), () => OpenFolder(Path.Combine(folder, role + "_" + version))));
                }
                if (state is not ("confirmed" or "unchanged") && string.CompareOrdinal(version, profiles[name]) > 0)
                    opts.Children.Add(ActionButton(Lang.Get("HistoryPage.HistoryPage.15"), () => Record(name, item), state == "installed"));
                if (role == "main" && state is not ("confirmed" or "unchanged"))
                    opts.Children.Add(ActionButton(Lang.Get("HistoryPage.HistoryPage.16"), () =>
                    {
                        if (select.SelectedItem as string != name || item.TextOf("cam") != name ||
                            !profiles.ContainsKey(name) || (active != null && active != name))
                            throw new InvalidDataException(Lang.Get("InstallPage.CardGuide.34"));
                        if (active == null) ChooseName(name);
                        return ShowInstall(item.TextOf("batch"));
                    }));
                block.Children.Add(line);
                block.Children.Add(opts);
            }
            Other.Children.Add(Card(block));
        }
        var timeline = Stack();
        foreach (var row in events)
            timeline.Children.Add(Note(LocalDate(row) + "    " + Phase(row.TextOf("kind")) + "   " + Label(row.TextOf("role")) + " " + row.TextOf("version")));
        Other.Children.Add(new Expander { Header = Lang.Get("HistoryPage.HistoryPage.17"), Content = timeline, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
    }
    private static string LocalDate(JsonElement e) => DateTimeOffset.TryParse(e.TextOf("time"), out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd  HH:mm") : Lang.Get("Builder.2");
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
                "copied" => Lang.Get("HistoryPage.Record.1"),
                "installed" => Lang.Get("HistoryPage.Record.2"),
                "unchanged" => Lang.Get("HistoryPage.Record.3") + profiles[camera],
                _ => Lang.Get("HistoryPage.Record.4") + version
            }).ToArray(),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (await Dialog(Lang.F("HistoryPage.Record.5", Label(role), version), Stack(TitleText(camera), chooser, Note(Lang.Get("HistoryPage.Record.6"))), Lang.Get("HistoryPage.Record.7")) != ContentDialogResult.Primary) return;
        var target = choices[chooser.SelectedIndex];
        string[] extra = [];
        if (item.TextOf("status") == "installed")
        {
            var input = new TextBox { Header = Lang.Get("HistoryPage.Record.8"), MaxLength = 4, PlaceholderText = "4.xx" };
            if (await Dialog(Lang.Get("HistoryPage.Record.9"), Stack(TitleText(camera), input,
                    Note(Lang.Get("HistoryPage.Record.10"))),
                    Lang.Get("HistoryPage.Record.11")) != ContentDialogResult.Primary) return;
            if (input.Text != (target == "unchanged" ? profiles[camera] : version))
                throw new InvalidDataException(Lang.Get("HistoryPage.Record.12"));
            if (target == "unchanged") extra = ["--observed", input.Text];
        }
        await core.Call(["record", "--camera=" + camera, "--role", role, "--batch", item.TextOf("batch"), "--status", target, .. extra]);
        await Reload(camera);
        await HistoryPage();
    }
}
