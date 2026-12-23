using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    // Reminder scope is deliberately conservative (Affects). Moving scope is
    // stricter: only tasks explicitly associated with the current camera may
    // be archived. Unowned and other-camera records stay visible but are never
    // swept into a batch.
    private static InstallJob[] ActiveUnresolved(InstallFlow flow, string? camera) =>
        InstallTaskPolicy.Reminders(flow.Records(), camera);

    private static bool CanArchiveCurrent(InstallFlow flow, string? camera) =>
        InstallTaskPolicy.CanArchive(flow.Records(), camera);

    // Shared by the in-place interruption card and the maintenance "Drivers"
    // page. Only no-write-evidence tasks are eligible; a fresh read-only probe
    // must pass before anything is moved. Only explicitly confirmed current-
    // camera tasks are moved; after confirmation the scope is re-read and the
    // move is refused if count/ownership/eligibility changed.
    private async Task UnlockOldTasksForCurrent(InstallFlow flow, Action<string> status)
    {
        var jobs = ActiveUnresolved(flow, active);
        if (string.IsNullOrWhiteSpace(active) || jobs.Length == 0 ||
            jobs.Any(job => !job.IsConfirmedFor(active) || !job.CanArchiveForRetry))
        {
            await Dialog(Lang.Get("InstallPage.DriverManage.UnlockTitle"),
                Note(Lang.Get("InstallPage.DriverManage.NoRetrySafe")));
            return;
        }
        var confirmBody = ArchiveReview(jobs);
        if (await Dialog(Lang.Get("InstallPage.DriverManage.UnlockTitle"), confirmBody,
            Lang.Get("InstallPage.DriverManage.UnlockGo")) != ContentDialogResult.Primary) return;
        status(Lang.Get("InstallPage.DriverManage.UnlockWorking"));
        try
        {
            var probe = await flow.Run("probe", s => status(s), camera: active, allowOldTasks: true);
            bool ready = probe.TextOf("state") == "ready" &&
                probe.TryGetProperty("task_complete", out var done) && done.GetBoolean();
            if (!ready)
            {
                string problem = Lang.Get("InstallPage.DriverManage.UnlockNotReady") +
                    Lang.Message(probe.TextOf("message"));
                status(problem);
                await Dialog(Lang.Get("InstallPage.DriverManage.UnlockTitle"), Note(problem));
                return;
            }
            // Re-read after the probe: scope, ownership and eligibility must be
            // exactly the confirmed set before anything moves.
            var current = ActiveUnresolved(flow, active);
            bool unchanged = current.Length == jobs.Length &&
                jobs.All(job => current.Any(now => now.Folder == job.Folder &&
                    now.IsConfirmedFor(active) && now.CanArchiveForRetry));
            if (!unchanged)
            {
                string changed = Lang.Get("InstallFlow.ArchiveForRetry.8");
                status(changed);
                await Dialog(Lang.Get("InstallPage.DriverManage.UnlockTitle"), Note(changed));
                return;
            }
            int moved = flow.ArchiveForRetry(jobs, "ready");
            string result = Lang.F("InstallPage.DriverManage.UnlockedCount", moved);
            status(result);
            Tell(Lang.Get("InstallPage.DriverManage.UnlockTitle"), result, InfoBarSeverity.Success);
            await Visit(FirstInstallPreference.InstallTab);
        }
        catch (Exception error) when (error is IOException or InvalidDataException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException or JsonException)
        {
            // Keep the current page and task records; explain the verified
            // result and where to look locally.
            string message = Lang.Message(error.Message) + Environment.NewLine +
                Lang.Get("InstallPage.DriverManage.UnlockFailedHint");
            status(message);
            Tell(Lang.Get("InstallPage.DriverManage.UnlockTitle"), message, InfoBarSeverity.Error);
        }
    }
}
