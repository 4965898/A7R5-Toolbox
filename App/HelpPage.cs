using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private static StackPanel DownloadLinks()
    {
        var body = Stack(Note(Lang.Get("HelpPage.DownloadLinks.1")));
        foreach (var m in new[] { Firmware.R5, Firmware.Cr })
            body.Children.Add(new HyperlinkButton { Content = Lang.F("HelpPage.DownloadLinks.2", m.Model, m.Version), NavigateUri = new Uri(m.Official), Padding = new Thickness(0, 5, 0, 5) });
        body.Children.Add(Note(Lang.Get("HelpPage.DownloadLinks.3")));
        return body;
    }
    private void HelpPage()
    {
        Header(Lang.Get("Builder.4"), Lang.Get("HelpPage.HelpPage.1"));
        Other.Children.Add(Card(TitleText(Lang.Get("HelpPage.HelpPage.2")), Note(Lang.Get("HelpPage.HelpPage.3")), DownloadLinks()));
        Other.Children.Add(Card(TitleText(Lang.Get("HelpPage.HelpPage.4")), Note(Lang.Get("HelpPage.HelpPage.5")),
            Note(Lang.Get("HelpPage.HelpPage.6"))));
        Other.Children.Add(Card(TitleText(Lang.Get("HelpPage.HelpPage.7")), Note(Lang.Get("HelpPage.HelpPage.8")),
            Note(Lang.Get("HelpPage.HelpPage.9"))));
        Other.Children.Add(Card(TitleText(Lang.Get("HelpPage.HelpPage.10")), Note(Lang.Get("HelpPage.HelpPage.11"))));
    }

    private void VerifyPage()
    {
        Header(Lang.Get("HelpPage.VerifyPage.1"), Lang.Get("HelpPage.VerifyPage.2"));
        string? path = null;
        var location = Note(Lang.Get("HelpPage.VerifyPage.3"));
        var role = new ComboBox
        {
            Header = Lang.Get("HelpPage.VerifyPage.4"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { Lang.Get("HelpPage.VerifyPage.5"), Lang.Get("HelpPage.VerifyPage.6") },
            SelectedIndex = 0
        };
        var version = new TextBox { Header = Lang.Get("HelpPage.VerifyPage.7"), MaxLength = 4, PlaceholderText = Lang.Get("HelpPage.VerifyPage.8") };
        var panel = Stack();
        var pick = ActionButton(Lang.Get("HelpPage.VerifyPage.9"), async () =>
        {
            var file = await SelectFile(".dat");
            if (file == null) return;
            path = file; location.Text = file; panel.Children.Clear();
            string parent = Path.GetFileName(Path.GetDirectoryName(file)) ?? "";
            var fields = parent.Split('_');
            if (fields.Length == 2 && fields[0] is "main" or "rescue" && VersionOk(fields[1]))
            { role.SelectedIndex = fields[0] == "main" ? 0 : 1; version.Text = fields[1]; }
            else version.Text = "";
        });
        var check = ActionButton(Lang.Get("HelpPage.VerifyPage.10"), async () =>
        {
            panel.Children.Clear();
            if (path == null) throw new IOException(Lang.Get("HelpPage.VerifyPage.11"));
            if (!VersionOk(version.Text)) throw new InvalidDataException(Lang.Get("HelpPage.VerifyPage.12"));
            panel.Children.Add(Note(Lang.Get("HelpPage.VerifyPage.13")));
            try
            {
                var item = await core.Call(["verify", path, "--role", role.SelectedIndex == 0 ? "main" : "rescue", "--version", version.Text]);
                panel.Children.Clear();
                panel.Children.Add(Card(TitleText(Lang.Get("HelpPage.VerifyPage.14")), Details(item), Note(Lang.Get("HelpPage.VerifyPage.15"))));
            }
            catch (Exception ex)
            {
                panel.Children.Clear();
                Tell(Lang.Get("HelpPage.VerifyPage.16"), Lang.Get("HelpPage.VerifyPage.17") + ex.Message, InfoBarSeverity.Error);
            }
        }, true);
        role.SelectionChanged += (_, _) => { panel.Children.Clear(); Notice.IsOpen = false; };
        version.TextChanged += (_, _) => { panel.Children.Clear(); Notice.IsOpen = false; };
        Other.Children.Add(ActionButton(Lang.Get("HelpPage.VerifyPage.18"),()=>Visit(9)));
        Other.Children.Add(Card(TitleText(Lang.Get("HelpPage.VerifyPage.19")), pick, location, Note(Lang.Get("HelpPage.VerifyPage.20")), role, version, check));
        Other.Children.Add(panel);
    }
}
