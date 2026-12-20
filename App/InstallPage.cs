using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
#if DEBUG
    private ComboBox? demoInstall;
    private Func<string, Task>? demoReview;
#endif
    private readonly SetupClient setup = new(Path.Combine(AppContext.BaseDirectory, "A7R5Setup.exe"));
    private static string InstallData()
    {
#if DEBUG
        if (PreviewDir != null) return PreviewDir;
#endif
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"A7RVToolbox");
    }
    private string? installBatch;
    private async Task Visit(int index)
    {
        // Called from Guard. Navigate ignores the programmatic selection while busy.
        Nav.SelectedIndex = index;
        await OpenPage(index);
    }
    private Task ShowInstall(string batch)
    {
        installBatch = batch;
        return Visit(FirstInstallPreference.InstallTab);
    }
    private async Task InstallPage()
    {
        Header("首次安装", "Sony A7R V   ·   完成更新器准备，再从存储卡安装固件。");
        string? preferred = installBatch;
        installBatch = null;
        var mode = new ComboBox
        {
            ItemsSource = new[] { "原厂 4.00 首次安装准备", "已确认兼容，准备日常卡刷", "已开始更新、结果不明或无法开机" },
            SelectedIndex = 0, MinWidth = 326, VerticalAlignment = VerticalAlignment.Center
        };
#if DEBUG
        if (PreviewDir != null) demoInstall = mode;
#endif
        var content = Stack();
        var choice = InstallPreference.Read();
        string recorded = choice?.Guidance switch
        {
            FirstInstallPreference.Completed => "已完成首次安装",
            FirstInstallPreference.NotDone => "尚未进行首次安装",
            FirstInstallPreference.Unsure => "不确定",
            FirstInstallPreference.Skipped => "暂时跳过",
            _ => choice?.Partition1Prepared switch { true => "已完成（旧版记录）", false => "还没完成（旧版记录）", _ => "尚未确认" }
        };
        Other.Children.Add(Card(Row(TitleText("首次安装引导"), Note("用户自述  ·  " + recorded), ActionButton("更改选择", CorrectFirstInstall))));
        Other.Children.Add(Card(Row(TitleText("机身状态"), mode, ActionButton("检查说明", async () =>
            {
                await Dialog("首次安装说明", Stack(
                    Note("原厂 4.00 先完成更新器备份和安装准备，再从槽 1 更新。"),
                    Note("首次准备使用独立引擎，管理员权限由 Windows 确认。任务结果不明时保留现场。")));
            }))));
        Other.Children.Add(content);
        async Task Intro()
        {
            static Border Tag(string label) => new()
            {
                Background = ColorOf("Slot"),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 5, 10, 5),
                Child = new TextBlock { Text = label, FontSize = 12, Foreground = ColorOf("Dim") }
            };
            static Grid Panel(FrameworkElement left, FrameworkElement right)
            {
                var grid = new Grid { ColumnSpacing = 16 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.Children.Add(left);
                Grid.SetColumn(right, 1);
                grid.Children.Add(right);
                return grid;
            }
            static StackPanel LabelRow(string glyph, string title) =>
                Row(new FontIcon { Glyph = glyph, FontSize = 18, Foreground = ColorOf("Ink") }, TitleText(title));

            var flow = NewFlow();
            var bundled = InstallRuntime.BundledArchive(AppContext.BaseDirectory);
            var tasks = Stack();
            var nativeText = Note(flow.Runtime.Installed ? "组件已在本机。使用前会核对完整性。" :
                bundled != null ? (flow.Runtime.Exists ? "组件不完整，可用随包副本修复。" : "可直接使用随包组件，无需联网。") :
                flow.Runtime.Exists ? "组件不完整。请导入原版 ZIP 修复，已有任务和备份会保留。" :
                "获取一次组件后，可离线完成后续操作。也可导入大葱 v1.0 原版 ZIP。");
            var nativeStatus = Tag("");
            bool verified = false, broken = flow.Runtime.Exists && !flow.Runtime.Installed;
            var nativeActions = Stack();
            var stage = new ProgressBar { IsIndeterminate = true, Visibility = Visibility.Collapsed };
            bool connected = false;
            Button install = null!;
            var pictures=Stack();
            var evidence=Note("尚未检查。机身连接有变化时请重新检查。");
            var freshness=new DispatcherTimer{Interval=TimeSpan.FromMinutes(2)};
            void ResetEvidence()
            {
                freshness.Stop();
                connected=install.IsEnabled=false;
                install.Visibility=Visibility.Collapsed;
                Illustrate(pictures,false);
                evidence.Text="未保留连接状态。请重新检查。";
            }
            async Task SelfCheck()
            {
                ResetEvidence(); verified=false;
                try
                {
                    nativeText.Text = "正在检查本机运行组件…";
                    var result = await flow.Run("info", s => nativeText.Text = s);
                    nativeText.Text = result.TextOf("message");
                    verified = result.GetProperty("task_complete").GetBoolean();
                    if (!verified) throw new InvalidDataException(nativeText.Text);
                    broken = false;
                }
                catch (IOException e) when ((e.InnerException?.HResult & 0xffff) is 32 or 33)
                { nativeText.Text = e.Message; throw; }
                catch
                {
                    broken = true;
                    nativeText.Text = "组件检查未通过。可用原版 ZIP 修复，原目录会保留。";
                    throw;
                }
                finally { ComponentButtons(); }
            }
            async Task Acquire(bool fromFile)
            {
                string? zip = fromFile ? null : bundled;
                if (fromFile)
                {
                    zip = await SelectFile(".zip");
                    if (zip == null) return;
                    LocalFolder(Path.GetDirectoryName(zip)!);
                }
                bool repair = flow.Runtime.Exists;
                if (repair && await Dialog("修复运行组件", "先验证新副本，再切换使用。旧组件目录会单独保留，不改动本机备份和安装记录。", "修复") != ContentDialogResult.Primary) return;
                stage.Visibility = Visibility.Visible;
                ResetEvidence(); verified=false;
                try
                {
                    await flow.Runtime.Acquire(zip, new Progress<int>(n => { if (!verified) nativeText.Text = $"正在获取组件   {n}%"; }), CancellationToken.None, repair);
                    await SelfCheck();
                }
                catch
                {
                    if (!verified && !flow.Runtime.Installed)
                        nativeText.Text = "组件未就绪。请检查文件完整性，或选择大葱 v1.0 原版 ZIP。";
                    throw;
                }
                finally { stage.Visibility = Visibility.Collapsed; ComponentButtons(); }
            }
            void ComponentButtons()
            {
                nativeActions.Children.Clear();
                ((TextBlock)nativeStatus.Child).Text = verified ? "已验证" : broken ? "需要修复" :
                    flow.Runtime.Installed ? "待自检" : "待获取";
                if (broken || !flow.Runtime.Installed)
                    nativeActions.Children.Add(Row(ActionButton(bundled != null ?
                        (flow.Runtime.Exists ? "用随包组件修复" : "使用随包组件") :
                        (flow.Runtime.Exists ? "重新获取组件" : "获取安装组件"), () => Acquire(false), true),
                        ActionButton(flow.Runtime.Exists ? "导入 ZIP 修复" : "导入原版 ZIP", () => Acquire(true))));
                if (flow.Runtime.Installed)
                    nativeActions.Children.Add(ActionButton("检查运行组件", SelfCheck));
            }
            ComponentButtons();
            content.Children.Add(Card(Panel(LabelRow("\uE8B7", "安装组件"), nativeStatus), nativeText, nativeActions, stage,
                Note("组件独立在后台运行。所有操作和结果保留在当前窗口。采用大葱 v1.0 引擎，保留 GPL 及原组件声明。")));

            var installText = Note("仅适用于能正常开机的原厂 4.00 机身。请充满电，选择 USB 海量存储模式后直连电脑。");
            var pending = flow.Records().FirstOrDefault(job => job.Affects(active));
            var live = Tag(pending == null ? "待检查" : "上次结果待核实");
            if (pending != null)
                installText.Text = pending.Feedback != null ? pending.Message : "请先查看下方的安装任务，核实上次结果。";
            var proceed = Stack();
            install = ActionButton("备份并完成首次准备", async () =>
            {
                flow.RequireClear(active);
                if (active == null || profiles[active] != "4.00")
                    throw new InvalidDataException("当前本地记录并非原厂 4.00。请核对所选机身，已兼容机身可选择日常卡刷。");
                if (!flow.Runtime.Installed || !connected || broken) throw new InvalidDataException("先获取组件并检查连接。");
                if (await Dialog("确认首次安装准备", Stack(TitleText((active ?? "未关联机身") + "   ·   原厂 4.00"),
                    Note("请确认当前相机为你的这台 A7R V、菜单中的机身版本为 4.00，并且电量充足。整个过程保持供电与 USB 连接。"),
                    Note("将先备份约 24 MB 的更新器，再修改其中 258 个扇区并完整读回。准备完成后可安装我们的卡刷包。后续索尼官方更新可能需要恢复原厂更新器。"),
                    Note("过程中断或失败可能导致更新器损坏，需要 RP2040 等额外恢复手段。Windows 将请求管理员权限。"),
                    Note("备份与日志保存在本机，可在下方打开任务目录。")), "确认并开始") != ContentDialogResult.Primary) return;
                if(!connected || flow.Blocked(active)) throw new InvalidDataException("本次检查已过期，请重新检查。");
                ResetEvidence();
                proceed.Children.Clear();
                ((TextBlock)live.Child).Text = "进行中";
                try
                {
                    await flow.Run("install", s => installText.Text = s, approved:true, camera:active);
                    bool complete = flow.LastInstall?.IsPrepared == true;
                    ((TextBlock)live.Child).Text = complete ? "准备完成" : "未完成";
                    installText.Text = flow.LastInstall?.Message ?? "无法核实本次任务。请保留连接和任务目录，勿重复安装。";
                    if (complete)
                        proceed.Children.Add(ActionButton("继续准备存储卡", async () =>
                        {
                            if (await Dialog("确认机身状态", Stack(
                                Note("请确认首次准备已结束，机身已恢复正常菜单，并且当前仍是同一台相机。"),
                                Note("若仍黑屏、闪灯或报错，请取消并查看恢复引导。")),
                                "菜单已恢复，继续") != ContentDialogResult.Primary) return;
                            InstallPreference.Answer(true);
                            mode.SelectedIndex = 1;
                            content.Children.Clear();
                            await CardGuide(content, preferred);
                        }, true));
                }
                catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
                { ((TextBlock)live.Child).Text = "已取消"; installText.Text = "已取消管理员授权，没有开始机身操作。"; }
                catch
                { ((TextBlock)live.Child).Text = "未核实"; installText.Text = "请保留连接、供电与任务。检查结果后再决定下一步。"; throw; }
                finally { ShowTasks(tasks, flow); }
            }, true);
            freshness.Tick+=(_,_)=>{ResetEvidence(); ((TextBlock)live.Child).Text="结果已过期";installText.Text="请重新检查当前连接。";};
            pictures.Unloaded+=(_,_)=>freshness.Stop();
            async Task CheckNow()
            {
                ResetEvidence();
                proceed.Children.Clear();
                flow.RequireClear(active);
                if(!verified && flow.Runtime.Installed && !broken) await SelfCheck();
                if (broken) throw new InvalidDataException("请先修复安装组件。");
                ((TextBlock)live.Child).Text = "检查中";
                if (!flow.Runtime.Installed)
                { ((TextBlock)live.Child).Text="待获取组件"; throw new InvalidDataException("请先获取安装组件。"); }
                try
                {
                    var result = await flow.Run("probe", s => installText.Text = s, camera:active);
                    var check=ConnectionEvidence.Inspect(flow.CurrentProbe,result.TextOf("state"),ReadNodeService);
                    bool clear=!flow.Blocked(active);
                    connected = check.Ready && clear;
                    ((TextBlock)live.Child).Text=check.Status;
                    evidence.Text=$"{DateTime.Now:HH:mm:ss}   ·   {check.Evidence}";
                    bool stock=active!=null && profiles[active]=="4.00";
                    installText.Text=!stock?"请先在本地记录中选择实际为原厂 4.00 的机身。":!clear?"请先核对未完成的任务。":check.Status;
                    install.IsEnabled = connected && stock;
                    install.Visibility=Show(install.IsEnabled);
                    bool guide=stock && clear && check.Guide && !flow.Interrupted;
                    Illustrate(pictures,guide);
                    if(guide)pictures.Children.Add(ActionButton("已返回，重新检查连接",CheckNow,true));
                    if(connected||guide) freshness.Start();
                }
                catch { ResetEvidence(); ((TextBlock)live.Child).Text = "检查失败"; installText.Text = "请检查 USB 模式和数据线，只连接一台机身。请勿试换驱动。"; throw; }
            }
            ResetEvidence();
            var probe=ActionButton("只读检查相机连接",CheckNow,true);
            probe.IsEnabled=pending==null;
            install.Content="备份并首次准备 · 写入机身";
            content.Children.Add(Card(Panel(LabelRow("\uE722", "原厂 4.00 首次安装准备"), live), Note("本地机身    " + (active ?? "未关联") + "    ·    更换机身或重连后，请重新检查"), installText,evidence, proceed, Row(probe,install),pictures,
                new Expander { Header="查看备份与异常处理说明",HorizontalAlignment=HorizontalAlignment.Stretch,Content=
                Note("USB 检查只确认连接。若备份读取预加载配置出现 0x10000006，主机会只记为原因未知，随后只尝试要求机内真实 open()==ENOENT 的缺失专用备份模板；本地副本保存成功后才记录配置状态，清理、任务完成和连接恢复分别记录，其他结果仍停止。若更新器整分区前像与内置参考值不同，会先在主机端核对关键文件、符号和校验清单，再从这台相机自己的备份生成目标；该逐设备路径目前仅覆盖缺失预加载的正常非强制安装。这些路径尚未实机验收，失败时请保留现场，到下方查看步骤，勿重复安装。") },
                ActionButton("查看本机安装任务", async () =>
                {
                    if (!Directory.Exists(flow.Tasks)) { await Dialog("还没有安装任务","首次检查或安装后会在本机保存结果。"); return; }
                    await OpenFolder(flow.Tasks);
                })));
            ShowTasks(tasks,flow);
            content.Children.Add(tasks);
            if (flow.Blocked(active)) content.Children.Add(Note("检测到上次首次安装未确认完成。请保留原任务，先看恢复引导，勿重复安装。"));
            var records = Stack();
            var historyStatus = Tag("可选");
            var countLabel = (TextBlock)historyStatus.Child;
            async Task Review(string directory)
            {
                records.Children.Clear();
                countLabel.Text = "正在读取";
                var picker = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
                var message = Note("");
                try
                {
                    var data = await setup.List(directory);
                    string[] ids = data.GetProperty("jobs").EnumerateArray().Select(x => x.GetString()!).ToArray();
                    int total = data.GetProperty("total").GetInt32();
                    if (ids.Length == 0)
                    {
                        countLabel.Text = "未找到";
                        records.Children.Add(Note("此目录没有可识别的备份或任务记录。可选择原程序目录、tasks 或单次任务目录。"));
                        return;
                    }
                    countLabel.Text = $"{total} 条记录" + (total > ids.Length ? " · 最近 100 条" : "");
                    picker.ItemsSource = ids.Select((id, i) =>
                        $"{id[..4]}-{id[4..6]}-{id[6..8]}   {id[9..11]}:{id[11..13]}:{id[13..15]}     ·     " +
                        (id.EndsWith("-backup") ? "更新器备份" : "准备记录") + (i == 0 ? "     ·     最新" : "")).ToArray();
                    picker.SelectedIndex = 0;
                    async Task ReadItem()
                    {
                        string id = ids[picker.SelectedIndex];
                        message.Text = "后台正在核对这条记录…";
                        try
                        {
                            var record = await setup.Check(directory, id);
                            if (record.TextOf("id") != id) throw new InvalidDataException("任务已变化，请刷新目录。");
                            message.Text = (record.GetProperty("latest").GetBoolean() ? "" : "历史记录，不能替代最新结果。  ") +
                                (record.TextOf("state") switch
                                {
                                    "backup" => "原厂更新器备份长度与 SHA-256 均匹配。仅覆盖更新器分区，请单独保管。",
                                    "modified-backup" => "文件完整，回执标记为已修改的更新器。请保留较早的原厂备份。",
                                    "report" => "该回执报告准备完成及完整读回。尚未确认当前机身身份和实际版本。",
                                    _ => "记录类型未知，无法确认。"
                                });
                        }
                        catch (InvalidDataException e) { message.Text = "无法核实这条记录。  " + e.Message; }
                        catch { message.Text = "检查未完成，请保留记录与备份。"; throw; }
                    }
                    picker.SelectionChanged += async (_, _) =>
                    {
                        if (!busy && picker.SelectedIndex >= 0) await Guard(ReadItem);
                    };
                    records.Children.Add(Panel(picker, ActionButton("刷新目录", () => Review(directory))));
                    records.Children.Add(message);
                    await ReadItem();
                }
                catch { countLabel.Text = "未完成"; throw; }
            }
#if DEBUG
            if (PreviewDir != null) demoReview = Review;
#endif
            var pick = ActionButton("选择任务目录", async () =>
            {
                if (await SelectFolder() is not string folder) return;
                LocalFolder(folder);
                await Review(folder);
            });
            var controls = Row(pick);
            var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "A7RVToolbox", "Studio", "v1.0", "A7R5-Studio");
#if DEBUG
            if (PreviewDir != null) legacy = Path.Combine(PreviewDir, "old");
#endif
            if (Directory.Exists(legacy)) controls.Children.Add(ActionButton("读取旧版记录", () => Review(legacy)));
            content.Children.Add(Card(Panel(LabelRow("\uE8B7", "导入大葱旧版任务"), historyStatus),
                Note("兼容大葱 A7R5 Studio v1.0 的本地记录。可检查已有备份的完整性，或查看上次任务的回执。"), controls, records));
            content.Children.Add(Card(Panel(LabelRow("\uE8A5", "功能包与机身版本"),
                    Tag(preferred == null ? "本地文件" : "批次  " + preferred[..8])),
                Note("首次准备完成后，再按本批功能包的目标版本进行存储卡更新。"),
                Row(ActionButton("核对功能包", () => Visit(5)), ActionButton("查看本地记录", () => Visit(4)),
                    ActionButton("更新中断或黑屏", () => Visit(3)))));
            // Local preparation only. Never probe a device or start a download on navigation.
            await Task.CompletedTask;
        }
        mode.SelectionChanged += async (_, _) =>
        {
            if (busy) return;
            await Guard(async () =>
            {
                content.Children.Clear();
                if (mode.SelectedIndex == 0) await Intro();
                else if (mode.SelectedIndex == 1) await CardGuide(content, preferred);
                else content.Children.Add(Card(TitleText("暂停复制和更新"),
                    Note("还在更新或结果不明时保持供电与卡位，勿拔线、重启或再次安装。先看相机提示和原任务结果。"),
                    Row(ActionButton("查看恢复引导", () => Visit(3), true), ActionButton("核对本地记录", () => Visit(4)))));
            });
        };
        await Intro();
    }

    private async Task CardGuide(StackPanel content, string? preferred)
    {
        if (active == null)
        {
            content.Children.Add(Card(TitleText("还没有选中本地机身"),
                Note("在生成页选机身，按菜单中的实际版本登记。请保留同批的两份文件与 pair.json。"),
                Row(ActionButton("生成固件", () => Visit(FirstInstallPreference.BuilderTab), true), ActionButton("选择机身记录", () => Visit(4)))));
            return;
        }
        string camera = active;
        var flow = NewFlow();
        if (flow.Blocked(camera))
        {
            content.Children.Add(Card(TitleText("首次准备尚未核实"),
                Note("暂停准备存储卡和机身更新。请先查看任务回执。仍可单独核对电脑上的固件文件。"),
                Row(ActionButton("查看恢复引导", () => Visit(3)), ActionButton("校验固件", () => Visit(5)))));
            var tasks = Stack();
            ShowTasks(tasks, flow);
            content.Children.Add(tasks);
            return;
        }
        var history = await core.Call(["history", "--camera=" + camera]);
        string current = history.GetProperty("camera").TextOf("current");
        var all = history.GetProperty("packages").EnumerateArray().Reverse().ToArray();
        var rows = all.Where(i => i.TextOf("role") == "main" && i.TextOf("status") != "unchanged").ToArray();
        bool pending = all.Any(i => i.TextOf("status") == "installed" && string.CompareOrdinal(i.TextOf("version"), current) > 0);
        var profile = Stack(Row(TitleText($"{camera}    ·    本地登记 {current}"), ActionButton("更换机身或核对版本", () => Visit(4))),
            Note("请对照相机 MENU → 设置 → 设置选项 → 版本 → 机身。选错机身或版本有出错风险。"));
        content.Children.Add(Card(profile));
        if (rows.Length == 0)
        {
            content.Children.Add(Card(TitleText("还没有功能包"), Note("在电脑上生成两份固件后再回来。"),
                ActionButton("去生成固件", () => Visit(FirstInstallPreference.BuilderTab), true)));
            return;
        }
        int index = Array.FindIndex(rows, p => p.TextOf("batch") == preferred);
        var choose = new ComboBox {
            ItemsSource = rows.Select(p => $"功能包 {p.TextOf("version")}   ·   {ContentLabel(p.TextOf("baseline"))}   ·   {Phase(p.TextOf("status"))}   ·   {p.TextOf("batch")[..8]}").ToArray(),
            HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = Math.Max(0, index) };
        var detail = Stack();
        content.Children.Add(Card(TitleText("1    选本次功能包"), choose, detail));
        var next = Stack();
        content.Children.Add(next);
        void ShowChoice()
        {
            detail.Children.Clear();
            next.Children.Clear();
            Notice.IsOpen = false;
            if (choose.SelectedIndex < 0) return;
            var main = rows[choose.SelectedIndex];
            string target = main.TextOf("version"), batch = main.TextOf("batch");
            if (CardPrep.Problem(main, current, pending) is string message)
            {
                detail.Children.Add(Note(message));
                detail.Children.Add(Row(ActionButton("生成固件", () => Visit(FirstInstallPreference.BuilderTab)), ActionButton("本地记录", () => Visit(4)),
                    ActionButton("恢复引导", () => Visit(3))));
                return;
            }
            try {LocalFolder(main.TextOf("folder"));CardPrep.Pair(main,all,camera);}
            catch(Exception ex){detail.Children.Add(Note("无法核对该批次，暂停写卡。"+ex.Message));return;}
            string source = Path.Combine(main.TextOf("folder"), "main_" + target, "BODYDATA.DAT");
            detail.Children.Add(Note($"只取 main_{target} 中的 BODYDATA.DAT。恢复包留在电脑上。不能用 A7CR 原件或接着装备用包。"));
            var status = Note("先备份卡内照片。请使用在该机格式化过的存储卡和读卡器。工具箱不会格式化、删除或覆盖文件。");
            var actions = Stack();
            void ContinueOnCamera()
            {
                flow.RequireClear(camera);
                next.Children.Clear();
                next.Children.Add(Note(actions.Children.Count == 0 ? status.Text : "根据上次复制记录继续。此次没有重新检查卡。"));
                next.Children.Add(Card(TitleText($"3    机身更新    ·    {current} → {target}"),
                    Note("等电脑读写结束，安全弹出卡。充满 NP-FZ100 电池，取下竖拍手柄，机身关机后将卡放入槽 1，再开机。"),
                    Note($"MENU → 设置 → 设置选项 → 版本 → 机身 → 软件更新。确认屏幕显示 {current} → {target} 才执行。若拒绝、版本不同或找不到更新，请停止。"),
                    Note("更新中黑屏、存取灯分组闪 1、3、5 次可能是正常进度。保持供电，不拨开关、不取电池或卡。灯灭本身不能证明完成。"),
                    Row(ActionButton("查看异常与恢复", () => Visit(3)), ActionButton("更新后核实版本", async () =>
                    {
                        var text = new TextBox { Header = "请填写相机当前显示的机身版本", MaxLength = 4, PlaceholderText = "4.xx" };
                        if (await Dialog("确认相机已完成更新", Stack(TitleText(camera), text, Note("仅在看到完成提示并恢复正常菜单后登记。黑屏或未核实请取消。")), "确认记录") != ContentDialogResult.Primary) return;
                        if (text.Text != target) throw new InvalidDataException("实际版本与本次目标不一致。没有更新本地记录。");
                        await core.Call(["record", "--camera=" + camera, "--role", "main", "--batch", batch, "--status", "confirmed"]);
                        await Reload(camera);
                        await Visit(4);
                        Tell("已按机主确认登记", camera + "   ·   " + target, InfoBarSeverity.Success);
                    }))));
            }
            async Task CheckCard(bool allowCopy)
            {
                if (await SelectFolder() is not string root) return;
                string label = CardPrep.CheckDrive(root);uint serial=CardPrep.Volume(root);
                if (allowCopy && await Dialog("确认准备存储卡", Stack(TitleText(label), Note($"{camera}   ·   {current} → {target}\n仅在兼容环境下使用。请确认盘符是读卡器，而非 USB 连接的相机。"),
                    Note("只将本批全功能包写到根目录。已有同名文件时只核对，不覆盖。自定义固件可能导致机身无法启动。")), "核对并复制") != ContentDialogResult.Primary) return;
                try
                {
                    using var lease = flow.Reserve();
                    flow.RequireClear(camera);
                    var latest = await core.Call(["history", "--camera=" + camera]);
                    if (latest.GetProperty("camera").TextOf("current") != current || latest.GetProperty("packages").EnumerateArray()
                        .Any(i => i.TextOf("status") == "installed" && string.CompareOrdinal(i.TextOf("version"), current) > 0))
                        throw new InvalidDataException("机身记录有变化。请返回「本地记录」重新核实。");
                    LocalFolder(Path.GetDirectoryName(source)!);
                    status.Text = "正在核对电脑上的功能包与本次记录…";
                    var verified = await core.Call(["verify", source, "--role", "main", "--version", target]);
                    CardPrep.Match(main, verified);
                    CardPrep.Pair(main,latest.GetProperty("packages").EnumerateArray().ToArray(),camera);
                    flow.RequireClear(camera);
                    if (CardPrep.Volume(root)!=serial || CardPrep.CheckDrive(root) != label) throw new IOException("存储卡发生变化，请重新选择。");
                    status.Text = allowCopy ? "正在准备卡并读回。请勿拔卡…" : "正在读取卡根目录中的文件…";
                    bool wrote = await Task.Run(() => CardPrep.CopyOrVerify(source, root, main.TextOf("sha256"), allowCopy));
                    if(CardPrep.Volume(root)!=serial)throw new IOException("卷已变化，暂停后续步骤。");
                    if (main.TextOf("status") == "generated")
                        await core.Call(["record", "--camera=" + camera, "--role", "main", "--batch", batch, "--status", "copied"]);
                    status.Text = (wrote ? "已复制并读回" : "卡上已有相同文件，核对通过") + $"   ·   功能包 {target}   ·   机身版本尚未更新。";
                    actions.Children.Clear();
                    ContinueOnCamera();
                    Scroller.ChangeView(null, Scroller.ScrollableHeight, null, true);
                }
                catch
                {
                    status.Text = "没有完成全部核对，请勿安装。保留已有文件，确认卡和记录后可单独检查，不要连续重试。";
                    throw;
                }
            }
            actions.Children.Add(Row(ActionButton("选择读卡器并复制", () => CheckCard(true), true),
                ActionButton("只核对已复制的卡", () => CheckCard(false))));
            next.Children.Add(Card(TitleText("2    准备存储卡"), status, actions));
            if (main.TextOf("status") == "generated")
                next.Children.Add(new Expander { Header = "提前查看卡刷步骤", HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = Note($"核对通过后，安全弹出卡。机身关机，将卡放入槽 1，装满电电池。开机后进入菜单 → 设置 → 设置选项 → 版本 → 机身 → 软件更新。请核对 {current} → {target}。更新中请勿取卡、断电或重启。") });
            if (main.TextOf("status") == "copied")
                next.Children.Add(Card(TitleText("上次已登记复制"), Note("若卡已插入机身，请勿为检查而取卡。已开始更新请保持供电，按相机提示等待完成。"),
                    Row(ActionButton("继续查看机身步骤", () => { using var lease = flow.Reserve(); ContinueOnCamera(); return Task.CompletedTask; }),
                        ActionButton("查看恢复引导", () => Visit(3)))));
        }
        choose.SelectionChanged += (_, _) => { if (!busy) ShowChoice(); };
        ShowChoice();
    }
}
