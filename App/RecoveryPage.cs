using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private int Selection => 15;
    private static string FeatureLabel(int mask)
    {
        string[] names = ["Auto", Lang.Get("RecoveryPage.FeatureLabel.1"), Lang.Get("RecoveryPage.FeatureLabel.2"), Lang.Get("Builder.27")];
        return mask == 0 ? Lang.Get("RecoveryPage.FeatureLabel.3") : string.Join("、", names.Where((_, i) => (mask & (1 << i)) != 0));
    }
    private static string ContentLabel(string baseline) =>
        baseline.StartsWith("4.44-M") && int.TryParse(baseline[6..], out int mask)
            ? Lang.Get("RecoveryPage.ContentLabel.1") + FeatureLabel(mask) + Lang.Get("RecoveryPage.ContentLabel.2")
            : baseline switch { "4.48" => Lang.Get("RecoveryPage.ContentLabel.3"), "4.47" => Lang.Get("RecoveryPage.ContentLabel.4"), "4.44" => Lang.Get("RecoveryPage.ContentLabel.5"), "4.38" => Lang.Get("RecoveryPage.ContentLabel.6"), _ => Lang.Get("RecoveryPage.ContentLabel.7") };
    private void FeatureChange(object s, RoutedEventArgs e)
    {
        if (ready) Refresh();
    }
    private void SetAll(object s, RoutedEventArgs e) => AutoSwitch.IsOn = AspectSwitch.IsOn = LooksSwitch.IsOn = LensSwitch.IsOn = true;
    private void UpdateFeatures()
    {
        MainHint.Text = Lang.Get("Builder.15");
        FeatureSummary.Text = Lang.Get("RecoveryPage.UpdateFeatures.1");
        FeatureNotice.Text = Lang.Get("RecoveryPage.UpdateFeatures.2");
    }
    private async Task RecoveryPage()
    {
        Header(Lang.Get("Builder.Content.1"), Lang.Get("RecoveryPage.RecoveryPage.1"));
        var status = new ComboBox
        {
            ItemsSource = new[] { Lang.Get("RecoveryPage.RecoveryPage.2"), Lang.Get("RecoveryPage.RecoveryPage.3"), Lang.Get("RecoveryPage.RecoveryPage.4"), Lang.Get("RecoveryPage.RecoveryPage.5") },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var steps = Stack();
        Other.Children.Add(Card(TitleText(Lang.Get("RecoveryPage.RecoveryPage.6")), status, steps));
        var docs = new HyperlinkButton { Content = Lang.Get("RecoveryPage.RecoveryPage.7"), NavigateUri = new Uri(Firmware.R5.Official), Padding = new Thickness(0, 4, 0, 4) };
        var picker = new ComboBox { ItemsSource = profiles.Keys.ToArray(), SelectedItem = active ?? profiles.Keys.FirstOrDefault(), MinWidth = 185 };
        var list = Stack();
        async Task Find()
        {
            list.Children.Clear();
            if (picker.SelectedItem is not string name) return;
            var snapshot = await core.Call(["history", "--camera=" + name]);
            var current = snapshot.GetProperty("camera").TextOf("current");
            list.Children.Add(Note(Lang.F("RecoveryPage.RecoveryPage.8", current)));
            var packages = snapshot.GetProperty("packages").EnumerateArray().ToArray();
            var rows = packages
                .Where(p => p.TextOf("role") == "rescue" && p.TextOf("status") != "unchanged" && string.CompareOrdinal(p.TextOf("version"), current) > 0)
                .Reverse().ToArray();
            if (rows.Length == 0) list.Children.Add(Note(Lang.Get("RecoveryPage.RecoveryPage.9")));
            foreach (var item in rows)
            {
                string v = item.TextOf("version"), dir = item.TextOf("folder");
                var line = Row(TitleText(Lang.Get("RecoveryPage.RecoveryPage.10") + v), Note(item.TextOf("baseline")+Lang.Get("RecoveryPage.RecoveryPage.11") + item.TextOf("batch")[..8]));
                var main = packages.FirstOrDefault(p => p.TextOf("batch") == item.TextOf("batch") && p.TextOf("role") == "main");
                var details = Stack(line);
                if (main.ValueKind == JsonValueKind.Object)
                    details.Children.Add(Note(Lang.F("RecoveryPage.RecoveryPage.12", main.TextOf("version"), ContentLabel(main.TextOf("baseline")))));
                else
                    details.Children.Add(Note(Lang.Get("RecoveryPage.RecoveryPage.13")));
                var result = Stack();
                var check = ActionButton(Lang.Get("RecoveryPage.RecoveryPage.14"), async () =>
                {
                    result.Children.Clear();
                    string? path = dir.Length == 0 ? await SelectFile(".dat") : Path.Combine(dir, "rescue_" + v, "BODYDATA.DAT");
                    if (path == null) return;
                    LocalFolder(Path.GetDirectoryName(path)!);
                    if (!File.Exists(path)) throw new IOException(Lang.Get("RecoveryPage.RecoveryPage.15"));
                    var verified = await core.Call(["verify", path, "--role", "rescue", "--version", v]);
                    if (verified.TextOf("sha256") != item.TextOf("sha256"))
                        throw new InvalidDataException(Lang.Get("RecoveryPage.RecoveryPage.16"));
                    result.Children.Add(Note(Lang.Get("RecoveryPage.RecoveryPage.17")));
                    result.Children.Add(ActionButton(Lang.Get("RecoveryPage.RecoveryPage.18"), () => OpenFolder(Path.GetDirectoryName(path)!)));
                });
                if(item.TextOf("baseline")=="4.44") line.Children.Add(check);
                else line.Children.Add(Note(Lang.Get("RecoveryPage.RecoveryPage.19")));
                details.Children.Add(result);
                list.Children.Add(details);
            }
        }
        picker.SelectionChanged += async (_, _) => { if (!busy) await Guard(Find); };
        var backup = Card(TitleText(Lang.Get("RecoveryPage.RecoveryPage.20")), Note(Lang.Get("RecoveryPage.RecoveryPage.21")),
            profiles.Count > 0 ? picker : Note(Lang.Get("RecoveryPage.RecoveryPage.22")), list);
        Other.Children.Add(backup);
        Other.Children.Add(Card(TitleText(Lang.Get("RecoveryPage.RecoveryPage.23")), Note(Lang.Get("RecoveryPage.RecoveryPage.24")), docs));
        void Describe()
        {
            steps.Children.Clear();
            backup.Visibility = Show(status.SelectedIndex is 1 or 2 or 3);
            string[] lines = status.SelectedIndex switch
            {
                1 => [Lang.Get("RecoveryPage.RecoveryPage.25"), Lang.Get("RecoveryPage.RecoveryPage.26")],
                2 => [Lang.Get("RecoveryPage.RecoveryPage.27"), Lang.Get("RecoveryPage.RecoveryPage.28"), Lang.Get("RecoveryPage.RecoveryPage.29")],
                3 => [Lang.Get("RecoveryPage.RecoveryPage.30"), Lang.Get("RecoveryPage.RecoveryPage.31")],
                _ => [Lang.Get("RecoveryPage.RecoveryPage.32"), Lang.Get("RecoveryPage.RecoveryPage.33"), Lang.Get("RecoveryPage.RecoveryPage.34")]
            };
            foreach (var line in lines) steps.Children.Add(Note(line));
        }
#if DEBUG
        if (PreviewDir != null) demoStatus = status;
#endif
        status.SelectionChanged += (_, _) => Describe();
        Describe();
        await Find();
    }
}
