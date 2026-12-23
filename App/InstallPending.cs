using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private bool pendingTechnicalOpen;
    private bool pendingAllRecordsOpen;

    private static string PendingOwnership(InstallJob job, string? camera) =>
        job.IsAssociatedWith(camera) ? Lang.Get("InstallShare.OwnershipCurrent")
        : string.IsNullOrWhiteSpace(job.Camera) ? Lang.Get("InstallShare.OwnershipUnowned")
        : Lang.Get("InstallShare.OwnershipOther");

    // Keep essential cautions visible. Raw diagnostics and sharing controls are secondary.
    private FrameworkElement? PendingRecoveryCard(InstallFlow flow)
    {
        var all = flow.Records().ToArray();
        var activeJobs = InstallTaskPolicy.Reminders(all, active);
        if (activeJobs.Length == 0) return null;
        var confirmed = InstallTaskPolicy.ConfirmedFor(all, active);
        var unowned = InstallTaskPolicy.Unowned(all);
        var otherJobs = active == null ? Array.Empty<InstallJob>()
            : InstallTaskPolicy.OtherCameras(all, active);
        var job = (confirmed.Length > 0 ? confirmed : activeJobs)
            .OrderByDescending(item => item.Camera == active).ThenByDescending(item => item.Folder).First();
        bool canRetry = InstallTaskPolicy.CanArchive(all, active);
        var status = Note("");
        var copyStatus = Note("");
        string summary = InstallShare.Summary(job, active);
        var summaryPreview = new TextBlock
        {
            Text = summary, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            FontSize = 12, Foreground = ColorOf("Dim")
        };
        var copy = ActionButton(Lang.Get("InstallPage.Pending.Copy"), () =>
        {
            var data = new DataPackage();
            data.SetText(summary);
            Clipboard.SetContent(data);
            copyStatus.Text = Lang.Get("InstallPage.Pending.Copied");
            return Task.CompletedTask;
        });
        var tools = Row(ActionButton(Lang.Get("InstallPage.Pending.Open"), () => OpenFolder(job.Folder)), copy);
        tools.SizeChanged += (_, _) => tools.Orientation =
            tools.ActualWidth < 420 * TextScale ? Orientation.Vertical : Orientation.Horizontal;
        var heading = Note(Lang.Get("InstallPage.Pending.Tech"));
        heading.IsTextSelectionEnabled = false;
        heading.Foreground = Paint(0x174EAE);
        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var technical = new Expander
        {
            Header = heading,
            IsExpanded = pendingTechnicalOpen,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Stack(Note(job.Description), Note(job.Message), Note(job.Folder),
                Note(Lang.Get("InstallPage.Pending.Privacy")),
                Note(Lang.Get("InstallPage.Pending.SummaryPreview")), summaryPreview,
                tools, copyStatus)
        };
        technical.RegisterPropertyChangedCallback(Expander.IsExpandedProperty,
            (sender, _) => pendingTechnicalOpen = ((Expander)sender).IsExpanded);

        var title = TitleText(job.Stage);
        title.FontSize = 19;
        var current = SetupTag(Lang.Get("InstallPage.Pending.View"), SetupTone.Current);
        var keep = Note(Lang.Get("InstallPage.Pending.Keep1"));
        keep.Foreground = ColorOf("Ink");
        keep.FontSize = 15;
        var details = Stack(SetupLine(title, current), Note(TaskLabel(job)), keep,
            Note(Lang.Get(canRetry ? "InstallPage.Pending.NeedWriteSafe" : "InstallPage.Pending.NeedWriteUnknown")));
        if (activeJobs.Length > 1)
            details.Children.Add(Note(Lang.F("InstallPage.Pending.Scope", activeJobs.Length)));
        if (unowned.Length > 0)
            details.Children.Add(Note(Lang.Get("InstallPage.Pending.OwnershipUnknown")));
        if (activeJobs.Any(item => item.Unreadable))
            details.Children.Add(Note(Lang.Get("InstallPage.Pending.StagingUnreadable")));
        if (activeJobs.Any(item => item.IsStagedForRollback))
            details.Children.Add(Note(Lang.Get("InstallPage.Pending.StagedRollback")));
        if (otherJobs.Length > 0)
            details.Children.Add(Note(Lang.Get("InstallPage.Pending.OtherCameras")));

        // The card can expand to check every unresolved record, including
        // unowned and other-camera records that this card will not move.
        if (activeJobs.Length + otherJobs.Length > 1 || unowned.Length > 0)
        {
            var rows = Stack();
            foreach (var item in activeJobs.Concat(otherJobs))
                rows.Children.Add(Note(TaskLabel(item) + "   ·   " + item.Stage + "\n" + PendingOwnership(item, active)));
            var allList = new ScrollViewer { MaxHeight = 240, Content = rows };
            var allExpander = new Expander
            {
                Header = Lang.Get("InstallPage.Pending.AllRecords"),
                IsExpanded = pendingAllRecordsOpen,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = allList
            };
            allExpander.RegisterPropertyChangedCallback(Expander.IsExpandedProperty,
                (sender, _) => pendingAllRecordsOpen = ((Expander)sender).IsExpanded);
            details.Children.Add(allExpander);
        }

        if (canRetry)
        {
            var hint = Note(Lang.Get("InstallPage.Pending.ArchiveHint"));
            var archive = ActionButton(Lang.Get("InstallPage.DriverManage.Unlock"),
                async () => await UnlockOldTasksForCurrent(flow, message => status.Text = message), true);
            details.Children.Add(ArchiveActionLine(archive, hint));
        }
        else
        {
            details.Children.Add(Note(Lang.Get("InstallPage.DriverManage.NoRetrySafe")));
        }
        CollapseEmpty(copyStatus);
        CollapseEmpty(status);
        details.Children.Add(status);
        details.Children.Add(technical);
        return ReviewBox(details);
    }
}
