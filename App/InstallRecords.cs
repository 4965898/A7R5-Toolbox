using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private static InstallFlow NewFlow() =>
        new(InstallData(), Path.Combine(AppContext.BaseDirectory,"InstallBackend","backend.py"));

    private void ShowTasks(StackPanel area, InstallFlow flow)
    {
        area.Children.Clear();
        var jobs = flow.Records().OrderByDescending(j => j.Affects(active)).ToArray();
        var selector = new ComboBox
        {
            ItemsSource = jobs.Select(j => j.Description).ToArray(),
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
            SelectedIndex = jobs.Length == 0 ? -1 : 0
        };
        var details = Stack();
        void Draw()
        {
            details.Children.Clear();
            if (selector.SelectedIndex < 0) return;
            var job = jobs[selector.SelectedIndex];
            details.Children.Add(Note(Lang.Message(job.Message)));
            if (job.Unresolved && job.Feedback == null)
                details.Children.Add(Note(Lang.Get("InstallRecords.ShowTasks.1")));
            if (job.Feedback is string feedback)
            {
                var status = Note(Lang.Get("InstallRecords.ShowTasks.2"));
                details.Children.Add(Stack(ActionButton(Lang.Get("InstallRecords.ShowTasks.3"), () =>
                {
                    var data = new DataPackage();
                    data.SetText(feedback);
                    Clipboard.SetContent(data);
                    status.Text = Lang.Get("InstallRecords.ShowTasks.4") + feedback;
                    return Task.CompletedTask;
                }), status));
            }
            var report = Note("");
            var links = Row(ActionButton(Lang.Get("InstallRecords.ShowTasks.5"), () => OpenFolder(job.Folder)));
            var hasBackup = job.HasBackup;
            var savedCopy = !hasBackup && job.HasSavedCopy;
            if (savedCopy)
                links.Children.Add(ActionButton(Lang.Get("InstallRecords.ShowTasks.6"), async () =>
                {
                    report.Text = Lang.Get("InstallRecords.ShowTasks.7");
                    try { report.Text = await Task.Run(job.VerifySavedCopy); }
                    catch { report.Text = Lang.Get("InstallRecords.ShowTasks.8"); throw; }
                }));
            if (hasBackup)
                links.Children.Add(ActionButton(Lang.Get("InstallRecords.ShowTasks.9"), async () =>
                {
                    report.Text = Lang.Get("InstallRecords.ShowTasks.10");
                    try
                    {
                        var state = await Task.Run(job.VerifyBackup);
                        report.Text = (state == StudioStep.Backup ? Lang.Get("InstallRecords.ShowTasks.11") : Lang.Get("InstallRecords.ShowTasks.12"))
                            + Lang.Get("InstallRecords.ShowTasks.13");
                    }
                    catch { report.Text = Lang.Get("InstallRecords.ShowTasks.14"); throw; }
                }));
            if (job.Unresolved && job.Camera.Length == 0 && active is string alias)
                links.Children.Add(ActionButton(Lang.Get("InstallRecords.ShowTasks.15"), async () =>
                {
                    if (await Dialog(Lang.Get("InstallRecords.ShowTasks.16"), Stack(TitleText(alias), Note(job.Description),
                        Note(Lang.Get("InstallRecords.ShowTasks.17"))),
                        Lang.Get("InstallRecords.ShowTasks.18")) != ContentDialogResult.Primary) return;
                    using var lease = flow.Reserve();
                    var current = InstallJob.Load(job.Folder) ?? throw new InvalidDataException(Lang.Get("InstallRecords.ShowTasks.19"));
                    current.Associate(alias);
                    ShowTasks(area, flow);
                }));
            details.Children.Add(links);
            if (hasBackup || savedCopy) details.Children.Add(report);
        }
        selector.SelectionChanged += (_,_) => Draw();
        var header = Row(TitleText(Lang.Get("InstallRecords.ShowTasks.20")),
            ActionButton(Lang.Get("InstallRecords.ShowTasks.21"), () => { ShowTasks(area,flow); return Task.CompletedTask; }));
        if (jobs.Length == 0) area.Children.Add(Card(header,Note(Lang.Get("InstallRecords.ShowTasks.22"))));
        else { area.Children.Add(Card(header, selector, details)); Draw(); }
    }
}
