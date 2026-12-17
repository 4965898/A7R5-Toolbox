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
            details.Children.Add(Note(job.Message));
            if (job.Unresolved && job.Feedback == null)
                details.Children.Add(Note("请保留本机日志和备份。核对备份只能证明文件完整，无法确认机身写入结果。"));
            if (job.Feedback is string feedback)
            {
                var status = Note("只复制错误码、步骤和状态。不要发送原始回执或备份。");
                details.Children.Add(Stack(ActionButton("复制脱敏反馈", () =>
                {
                    var data = new DataPackage();
                    data.SetText(feedback);
                    Clipboard.SetContent(data);
                    status.Text = "已复制  " + feedback;
                    return Task.CompletedTask;
                }), status));
            }
            var report = Note("");
            var links = Row(ActionButton("打开本次目录", () => OpenFolder(job.Folder)));
            var hasBackup = job.HasBackup;
            var savedCopy = !hasBackup && job.HasSavedCopy;
            if (savedCopy)
                links.Children.Add(ActionButton("仅核对已保存的副本", async () =>
                {
                    report.Text = "正在核对本地副本…";
                    try { report.Text = await Task.Run(job.VerifySavedCopy); }
                    catch { report.Text = "无法确认副本完整。请保留原目录，安装仍暂停。"; throw; }
                }));
            if (hasBackup)
                links.Children.Add(ActionButton("核对更新器备份", async () =>
                {
                    report.Text = "正在核对本机备份…";
                    try
                    {
                        var state = await Task.Run(job.VerifyBackup);
                        report.Text = (state == StudioStep.Backup ? "原厂更新器" : "已修改的更新器")
                            + "备份长度与回执 SHA-256 一致。此备份只覆盖更新器分区。";
                    }
                    catch { report.Text = "未通过核对。保留原目录，勿使用受损备份。"; throw; }
                }));
            if (job.Unresolved && job.Camera.Length == 0 && active is string alias)
                links.Children.Add(ActionButton("关联到当前机身", async () =>
                {
                    if (await Dialog("核对这条历史任务归属", Stack(TitleText(alias), Note(job.Description),
                        Note("只有确定这是该机身的任务时才能关联。关联后仍会暂停这台机身的安装，其他机身可独立处理。无法确认请取消。")),
                        "确认归属") != ContentDialogResult.Primary) return;
                    using var lease = flow.Reserve();
                    var current = InstallJob.Load(job.Folder) ?? throw new InvalidDataException("任务已变化，请刷新。");
                    current.Associate(alias);
                    ShowTasks(area, flow);
                }));
            details.Children.Add(links);
            if (hasBackup || savedCopy) details.Children.Add(report);
        }
        selector.SelectionChanged += (_,_) => Draw();
        var header = Row(TitleText("工具箱首次准备记录"),
            ActionButton("刷新记录", () => { ShowTasks(area,flow); return Task.CompletedTask; }));
        if (jobs.Length == 0) area.Children.Add(Card(header,Note("暂无首次准备记录。组件自检和连接检查不会列在这里。")));
        else { area.Children.Add(Card(header, selector, details)); Draw(); }
    }
}
