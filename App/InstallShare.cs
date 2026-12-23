using System.Globalization;

namespace A7R5Toolbox;

// The single source for the default shareable issue summary. It uses only
// allow-listed structured fields, never raw messages, aliases, paths, folder
// names, device IDs or error text. Unknown values use fixed wording.
internal static class InstallShare
{
    public static string Time(InstallJob job, bool rawFallback = false)
    {
        string name = Path.GetFileName(job.Folder);
        if (name.Length >= 15 &&
            DateTime.TryParseExact(name[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var when))
            return when.ToString("yyyy-MM-dd HH:mm");
        return rawFallback ? name : Lang.Get("InstallShare.Unknown");
    }

    public static string Summary(InstallJob job, string? activeCamera)
    {
        string unknown = Lang.Get("InstallShare.Unknown");
        string version = string.IsNullOrWhiteSpace(job.RequestVersion)
            ? unknown : job.RequestVersion;
        string stage = string.IsNullOrWhiteSpace(job.Stage) ? unknown : job.Stage;
        string error = job.Feedback != null
            ? Lang.Get("InstallShare.ErrorBackup") : Lang.Get("InstallShare.ErrorUnclassified");
        string confirmation = Lang.Get("InstallShare.ConfirmationPending");
        // Never turn "no update directory in the record" into "confirmed not written".
        string write = job.CanArchiveForRetry
            ? Lang.Get("InstallShare.WriteNoStageRecorded")
            : Lang.Get("InstallShare.WriteUnknown");
        string ownership = job.IsConfirmedFor(activeCamera)
            ? Lang.Get("InstallShare.OwnershipCurrent")
            : job.IsUnowned
                ? Lang.Get("InstallShare.OwnershipUnowned")
                : Lang.Get("InstallShare.OwnershipOther");
        return string.Join(Environment.NewLine, new[]
        {
            Lang.Get("InstallShare.Title"),
            Lang.F("InstallShare.Time", Time(job)),
            Lang.F("InstallShare.Stage", stage),
            Lang.F("InstallShare.Version", version),
            Lang.F("InstallShare.Confirmation", confirmation),
            Lang.F("InstallShare.Error", error),
            Lang.F("InstallShare.Write", write),
            Lang.F("InstallShare.Ownership", ownership),
        });
    }
}
