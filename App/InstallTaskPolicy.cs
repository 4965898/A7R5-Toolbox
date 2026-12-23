namespace A7R5Toolbox;

// Pure selection rules shared by the interruption card, the Drivers page and
// the record list. Reminder scope stays conservative; archive scope is strict.
internal static class InstallTaskPolicy
{
    public static InstallJob[] Reminders(IEnumerable<InstallJob> jobs, string? camera) =>
        jobs.Where(job => job.Unresolved && job.Affects(camera)).ToArray();

    public static InstallJob[] ConfirmedFor(IEnumerable<InstallJob> jobs, string? camera) =>
        jobs.Where(job => job.IsConfirmedFor(camera)).ToArray();

    public static InstallJob[] Unowned(IEnumerable<InstallJob> jobs) =>
        jobs.Where(job => job.IsUnowned).ToArray();

    public static InstallJob[] OtherCameras(IEnumerable<InstallJob> jobs, string? camera) =>
        jobs.Where(job => job.IsOtherCamera(camera)).ToArray();

    public static bool CanArchive(IEnumerable<InstallJob> jobs, string? camera)
    {
        if (string.IsNullOrWhiteSpace(camera)) return false;
        var active = Reminders(jobs, camera);
        return active.Length > 0 &&
            active.All(job => job.IsConfirmedFor(camera) && job.CanArchiveForRetry);
    }
}
