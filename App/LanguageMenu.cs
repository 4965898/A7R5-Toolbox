using Microsoft.UI.Xaml.Controls;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private void InitLanguages()
    {
        LanguageMenu.Text = Lang.Get("Language.Menu");
        foreach (var tag in new[] { Lang.Auto }.Concat(Lang.Languages))
        {
            var option = new RadioMenuFlyoutItem
            {
                GroupName = "ToolboxLanguage",
                Text = Lang.Get("Language." + (tag == Lang.Auto ? "System" : tag)),
                IsChecked = tag == Lang.Preference,
                Tag = tag
            };
            option.Click += async (_, _) =>
            {
                if (tag == Lang.Preference) return;
                bool saved = Lang.Save(tag);
                if (!saved)
                    foreach (var radio in LanguageMenu.Items.OfType<RadioMenuFlyoutItem>())
                        radio.IsChecked = (string)radio.Tag == Lang.Preference;
                var notice = new ContentDialog
                {
                    XamlRoot = Root.XamlRoot,
                    Title = Lang.Get(saved ? "Language.Saved" : "Language.SaveFailed"),
                    Content = saved ? option.Text + "\n" + Lang.Get("Language.Restart") : null,
                    CloseButtonText = Lang.Get("Language.OK")
                };
                await notice.ShowAsync();
            };
            LanguageMenu.Items.Add(option);
        }
    }
}
