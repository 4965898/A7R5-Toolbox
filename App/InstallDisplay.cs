using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    // Display only. These brushes never decide whether an operation is allowed.
    private enum SetupTone { Neutral, Current, Verified, Attention }

    private static void ColorSetupTag(Border badge, SetupTone tone)
    {
        var (ink, paper) = tone switch
        {
            SetupTone.Current   => (0x174EAEu, 0xE7F0FFu),
            SetupTone.Verified  => (0x116639u, 0xDEF6E9u),
            SetupTone.Attention => (0x884307u, 0xFFF0DAu),
            _                   => (0x565962u, 0xF1F2F5u)
        };
        badge.Background = Paint(paper);
        ((TextBlock)badge.Child).Foreground = Paint(ink);
    }

    private static Border SetupTag(string label, SetupTone tone = SetupTone.Neutral)
    {
        var badge = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 5, 11, 5),
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 265,
            Child = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap,
                FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }
        };
        ColorSetupTag(badge, tone);
        return badge;
    }

    private static void CollapseEmpty(TextBlock status)
    {
        status.Visibility = Show(!string.IsNullOrWhiteSpace(status.Text));
        status.RegisterPropertyChangedCallback(TextBlock.TextProperty, static (sender, _) =>
        {
            var text = (TextBlock)sender;
            text.Visibility = Show(!string.IsNullOrWhiteSpace(text.Text));
        });
    }

    // When the status changes, never leave a failure wearing the previous step's color.
    private static Border ConnectionTag(bool paused)
    {
        var badge = SetupTag(Lang.Get(paused ? "InstallPage.InstallPage.45" : "InstallPage.InstallPage.44"));
        ((TextBlock)badge.Child).RegisterPropertyChangedCallback(TextBlock.TextProperty, static (sender, _) =>
        {
            var label = (TextBlock)sender;
            if (label.Parent is not Border tag) return;
            string text = label.Text;
            var tone = text == Lang.Get("ConnectionEvidence.Inspect.12") ||
                       text == Lang.Get("InstallPage.Driver.Ready") ||
                       text == Lang.Get("InstallJobs.Load.5") ? SetupTone.Verified :
                       text == Lang.Get("InstallPage.InstallPage.58") ||
                       text == Lang.Get("InstallPage.InstallPage.73") ||
                       text == Lang.Get("InstallPage.Driver.Working") ? SetupTone.Current :
                       text == Lang.Get("InstallPage.InstallPage.59") ||
                       text == Lang.Get("InstallPage.InstallPage.68") ||
                       text == Lang.Get("InstallPage.InstallPage.79") ||
                       text == Lang.Get("InstallPage.Driver.Failed") ? SetupTone.Attention : SetupTone.Neutral;
            ColorSetupTag(tag, tone);
        });
        return badge;
    }

    private static Border SetupDivider() => new()
    {
        Height = 1, Background = ColorOf("Edge"), Margin = new Thickness(0, 5, 0, 5)
    };

    private static Grid SetupLine(FrameworkElement left, FrameworkElement right)
    {
        var line = new Grid { ColumnSpacing = 16 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(left);
        Grid.SetColumn(right, 1);
        line.Children.Add(right);
        return line;
    }

    // Keep the scope and file movement visible before the optional details.
    private static Grid ArchiveActionLine(Button action, TextBlock hint)
    {
        action.Resources["AccentButtonBackground"] = Paint(0x1859BA);
        action.Resources["AccentButtonBackgroundPointerOver"] = Paint(0x144BA0);
        action.Resources["AccentButtonBackgroundPressed"] = Paint(0x103F89);
        action.HorizontalAlignment = HorizontalAlignment.Left;
        hint.VerticalAlignment = VerticalAlignment.Center;
        var line = SetupLine(action, hint);
        line.ColumnDefinitions[0].Width = GridLength.Auto;
        line.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        line.Margin = new Thickness(0, 3, 0, 3);
        return line;
    }

    private StackPanel LocalHistoryHeader(Button refresh, Button folder)
    {
        var tip = Lang.Get("InstallRecords.FolderHint");
        ToolTipService.SetToolTip(folder, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(folder, tip);
        var header = Row(TitleText(Lang.Get("InstallRecords.ShowTasks.20")), refresh, folder);
        header.SizeChanged += (_, _) => header.Orientation =
            header.ActualWidth < 570 * TextScale ? Orientation.Vertical : Orientation.Horizontal;
        return header;
    }

    private static StackPanel SetupTools(ComboBox mode, Button help, Button change)
    {
        var label = TitleText(Lang.Get("InstallPage.InstallPage.11"));
        label.FontSize = 15;
        return Row(label, mode, help, change);
    }

    private static Border ReviewBox(StackPanel body)
    {
        var card = Card(body);
        card.BorderBrush = Paint(0xB5CFF9);
        card.Background = Paint(0xF8FBFF);
        return card;
    }

    private static string ShownCamera(InstallJob job) =>
        string.IsNullOrWhiteSpace(job.Camera) ? Lang.Get("InstallPage.Pending.UnknownCamera") : job.Camera;

    private static string TaskLabel(InstallJob job) => ShownCamera(job) + "   ·   " + InstallShare.Time(job, rawFallback: true) + "   ·   #" + job.ShortId;

    private static ScrollViewer ArchiveReview(InstallJob[] jobs)
    {
        var list = Stack(Note(Lang.F("InstallPage.DriverManage.UnlockScope", jobs.Length, "InstallTaskArchive")));
        foreach (var item in jobs)
            list.Children.Add(Note(TaskLabel(item) + "   ·   " + item.Stage));
        list.Children.Add(SetupDivider());
        list.Children.Add(Note(Lang.Get("InstallPage.DriverManage.UnlockBody1")));
        list.Children.Add(Note(Lang.Get("InstallPage.DriverManage.UnlockBody2")));
        return InstallDialogBody(list);
    }
}
