using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    // A dedicated page reachable from the top bar, independent of the
    // first-install page.  Prepared/upgraded users can find restore-MSC and
    // driver backups from 首页 / 固件 / any other page.
    private async Task DriverPage()
    {
        Header(Lang.Get("InstallPage.DriverManage.Title"), Lang.Get("InstallPage.DriverManage.Hint"));
        static Border Tag(string label) => new()
        {
            Background = ColorOf("Slot"),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 5, 10, 5),
            Child = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = ColorOf("Dim") }
        };
        var flow = NewFlow();
        var status = Note(Lang.Get("InstallPage.DriverManage.Status"));
        var outcome = Tag(Lang.Get("InstallPage.DriverManage.WorkingHint"));

        async Task OpenJobs()
        {
            if (!Directory.Exists(flow.DriverJobs) ||
                !Directory.EnumerateDirectories(flow.DriverJobs).Any())
            {
                await Dialog(Lang.Get("InstallPage.DriverManage.Title"),
                    Lang.Get("InstallPage.DriverManage.OpenJobsEmpty"));
                return;
            }
            await OpenFolder(flow.DriverJobs);
        }

        async Task Restore()
        {
            flow.RequireClear(active);
            if (await Dialog(Lang.Get("InstallPage.DriverManage.ConfirmTitle"), InstallDialogBody(Stack(
                Note(Lang.Get("InstallPage.DriverManage.Confirm1")),
                Note(Lang.Get("InstallPage.DriverManage.Confirm2")),
                Note(Lang.Get("InstallPage.DriverManage.Confirm3")))),
                Lang.Get("InstallPage.DriverManage.ConfirmGo")) != ContentDialogResult.Primary) return;
            status.Text = Lang.Get("InstallPage.DriverManage.Status");
            ((TextBlock)outcome.Child).Text = Lang.Get("InstallPage.DriverManage.Working");
            try
            {
                var result = await flow.Run("restore-msc", s => status.Text = Lang.Message(s),
                    approved: true, camera: active);
                string state = result.TextOf("state");
                status.Text = Lang.Message(result.TextOf("message"));
                ((TextBlock)outcome.Child).Text = state is "msc-restored" or "msc-unchanged"
                    ? Lang.Get("InstallPage.DriverManage.Done")
                    : state is "msc-restore-pending-reboot" or "msc-restore-pending-scan"
                        ? Lang.Get("InstallPage.DriverManage.Pending")
                        : Lang.Get("InstallPage.DriverManage.Failed");
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                status.Text = Lang.Get("InstallPage.DriverManage.CancelledHint");
                ((TextBlock)outcome.Child).Text = Lang.Get("InstallPage.DriverManage.Cancelled");
            }
            catch
            {
                status.Text = Lang.Get("InstallPage.DriverManage.FailedHint");
                ((TextBlock)outcome.Child).Text = Lang.Get("InstallPage.DriverManage.Failed");
                throw;
            }
        }

        async Task UnlockOldTasks()
        {
            await UnlockOldTasksForCurrent(flow, message => status.Text = message);
        }

        Other.Children.Add(Card(
            ActionButton(Lang.Get("InstallPage.DriverManage.Uninstall"), Restore),
            ActionButton(Lang.Get("InstallPage.DriverManage.OpenJobs"), OpenJobs),
            outcome, status));

        // Preserve the old safety gate, but tell the user precisely why a
        // historical task pauses install/prepare/restore instead of a vague error.
        var records = flow.Records().ToArray();
        var affected = InstallTaskPolicy.Reminders(records, active);
        var unresolved = records.Where(job => job.Unresolved)
            .OrderByDescending(job => job.IsConfirmedFor(active)).ThenByDescending(job => job.Affects(active)).Take(3).ToArray();
        if (unresolved.Length > 0)
        {
            var reviewBody = Stack(
                TitleText(Lang.Get("InstallJobs.Load.1")),
                Note(Lang.Get("InstallPage.DriverManage.ReviewHint")));
            if (affected.Length > 0)
                reviewBody.Children.Add(Note(Lang.F("InstallPage.Pending.Scope", affected.Length)));
            if (affected.Any(job => job.IsUnowned))
                reviewBody.Children.Add(Note(Lang.Get("InstallPage.Pending.OwnershipUnknown")));
            if (affected.Any(job => job.Unreadable))
                reviewBody.Children.Add(Note(Lang.Get("InstallPage.Pending.StagingUnreadable")));
            if (affected.Any(job => job.IsStagedForRollback))
                reviewBody.Children.Add(Note(Lang.Get("InstallPage.Pending.StagedRollback")));
            Other.Children.Add(Card(reviewBody));
            foreach (var job in unresolved)
            {
                Other.Children.Add(Card(Note(TaskLabel(job) + "\n" + PendingOwnership(job, active) + "\n" + job.Message)));
            }
            var actions = Row(
                ActionButton(Lang.Get("InstallPage.InstallPage.124"), () => Visit(3), true),
                ActionButton(Lang.Get("InstallPage.DriverManage.OpenJobs"), OpenJobs));
            if (InstallTaskPolicy.CanArchive(records, active))
                actions.Children.Add(ActionButton(Lang.Get("InstallPage.DriverManage.Unlock"), UnlockOldTasks, true));
            else if (affected.Length > 0)
                Other.Children.Add(Note(Lang.Get("InstallPage.DriverManage.NoRetrySafe")));
            Other.Children.Add(actions);
        }
        if (flow.DriverBusy)
        {
            Other.Children.Add(Card(
                TitleText(Lang.Get("InstallPage.DriverManage.Busy")),
                Note(Lang.Get("InstallPage.DriverManage.BusyHint")),
                ActionButton(Lang.Get("InstallPage.DriverManage.OpenJobs"), OpenJobs)));
        }
    }
}
