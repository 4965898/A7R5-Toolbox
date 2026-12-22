using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private FirstInstallPreference InstallPreference => new(InstallData());

    // A constrained WinUI dialog can clip a tall panel without making it scrollable.
    private static ScrollViewer InstallDialogBody(StackPanel body) => new()
    {
        Content = body,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    private async Task<int> AskFirstInstall()
    {
        string? guidance = null;
        ContentDialog? dialog = null;
        var choices = new StackPanel { Spacing = 8 };

        Button Choice(string title, string detail, string value)
        {
            var detailText = Note(detail);
            detailText.IsTextSelectionEnabled = false;
            var text = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock
                    {
                        Text = title, FontSize = 15,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    },
                    detailText
                }
            };
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = text,
                Padding = new Thickness(12, 9, 12, 9)
            };
            button.Click += (_, _) => { guidance = value; dialog?.Hide(); };
            choices.Children.Add(button);
            return button;
        }

        Choice(Lang.Get("FirstInstallWelcome.AskFirstInstall.1"), Lang.Get("FirstInstallWelcome.AskFirstInstall.2"), FirstInstallPreference.Completed);
        Choice(Lang.Get("FirstInstallWelcome.AskFirstInstall.3"), Lang.Get("FirstInstallWelcome.AskFirstInstall.4"), FirstInstallPreference.NotDone);
        Choice(Lang.Get("FirstInstallWelcome.AskFirstInstall.5"), Lang.Get("FirstInstallWelcome.AskFirstInstall.6"), FirstInstallPreference.Unsure);
        Choice(Lang.Get("FirstInstallWelcome.AskFirstInstall.7"), Lang.Get("FirstInstallWelcome.AskFirstInstall.8"), FirstInstallPreference.Skipped);

        dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Lang.Get("FirstInstallWelcome.AskFirstInstall.9"),
            Content = InstallDialogBody(new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    Note(Lang.Get("FirstInstallWelcome.AskFirstInstall.10")),
                    choices,
                    Note(Lang.Get("FirstInstallWelcome.AskFirstInstall.11"))
                }
            }),
            CloseButtonText = Lang.Get("FirstInstallWelcome.AskFirstInstall.12"),
            DefaultButton = ContentDialogButton.None
        };
        await dialog.ShowAsync();
        // Saved and SaveError belong to the instance that handled this answer.
        var preference = InstallPreference;
        int page = preference.Answer(guidance ?? FirstInstallPreference.Skipped);
        if (!preference.Saved)
            Tell(Lang.Get("FirstInstallWelcome.AskFirstInstall.13"),
                Lang.Get("FirstInstallWelcome.AskFirstInstall.14")
                + Lang.Get("FirstInstallWelcome.AskFirstInstall.15")
                + (preference.SaveError is { Length: > 0 } detail ? "\n" + detail : ""),
                InfoBarSeverity.Warning);
        return page;
    }

    private async Task FirstLaunch()
    {
        if (InstallPreference.NeedsChoice)
        {
            await Visit(await AskFirstInstall());
            return;
        }
        await Visit(InstallPreference.StartupTab);
    }

    private async Task CorrectFirstInstall()
    {
        await Visit(await AskFirstInstall());
    }
}
