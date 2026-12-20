using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Text.Json;

using Windows.System;
using Windows.UI;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private readonly FilterBoard board = new();
    private bool draftLoaded;
    private sealed record Draft(int[] Slots, int Active, bool AsList, bool Insert);
    private Dictionary<string,byte[]> settings => board.Settings;
    private int Format => board.Format;
    private static string ExportNotes => Path.Combine(Path.GetDirectoryName(BankPath)!, "filter-exports");
    private sealed record Bank(int Revision,string?[] Ids,int Active,bool AsList,bool Insert,int Format,Dictionary<string,byte[]> Settings);
    private static string BankPath=>Path.Combine(Path.GetDirectoryName(DraftPath)!,"looks-workbench-091.json");
    private static string LegacyBank=>Path.Combine(Path.GetDirectoryName(DraftPath)!,"looks-workbench.json");
    private static string DraftPath
    {
        get
        {
#if DEBUG
            if (PreviewDir != null) return Path.Combine(PreviewDir, "looks.json");
#endif
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A7RVToolbox", "looks.json");
        }
    }
    private void LoadBoard()
    {
        if (draftLoaded) return;
        draftLoaded = true;
        try
        {
            var selectedBank=File.Exists(BankPath)?BankPath:LegacyBank;
            if(File.Exists(selectedBank))
            {
                var bank=JsonSerializer.Deserialize<Bank>(File.ReadAllBytes(selectedBank))!;
                if(bank.Revision!=1||bank.Format is <4 or >6 || bank.Format!=6 && bank.Settings.Count>0)throw new InvalidDataException();
                foreach(var (k,x) in bank.Settings){if(!Filters.Keys.Contains(k))throw new InvalidDataException();Filters.ValidateExtension(x);}
                int Resolve(string? id){if(id==null)return -1;int n=Array.IndexOf(Filters.Keys,id);return n>=0?n:throw new InvalidDataException();}
                board.Load(bank.Ids.Select(Resolve).ToArray(),bank.Active,bank.Format,bank.Settings);
                board.AsList=bank.AsList;board.Insert=bank.Insert;return;
            }
            if (!File.Exists(DraftPath)) return;
            using var stream=typeof(Filters).Assembly.GetManifestResourceStream("Filters.json")!;
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))!="52250A691AD71D18DFA0DBBD7E2E7541549F33EDE8FFA9ADA3065DFB4532EB01")throw new InvalidDataException();
            var raw = File.ReadAllBytes(DraftPath);
            using var doc = JsonDocument.Parse(raw);
            // v0.4.0 used only the array of library indexes.
            var saved = doc.RootElement.ValueKind == JsonValueKind.Array ? new Draft(JsonSerializer.Deserialize<int[]>(raw)!, 0, false, false) : JsonSerializer.Deserialize<Draft>(raw)!;
            if(saved.Slots.Any(i=>i>=168))throw new InvalidDataException();
            board.Load(saved.Slots, saved.Active, 0); board.AsList = saved.AsList; board.Insert = saved.Insert;
        }
        catch { draftLoaded=false;throw new InvalidDataException("无法安全恢复草稿，原稿已保留。请备份工作台草稿后检查目录版本。"); }
    }
    private void SaveBoard()
    {
        string file = BankPath;
        string temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Bank(1,board.Slots.Select(i=>i<0?null:Filters.Keys[i]).ToArray(),board.Active,board.AsList,board.Insert,Format,settings)));
            File.Move(temp, file, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static SolidColorBrush Paint(uint rgb) => new(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    private static (uint fg, uint bg) Tint(string brand) => brand switch
    {
        "富士" => (0x007450, 0xDCF5E9),
        "柯达" => (0x944C00, 0xFFEBBD),
        "徕卡" => (0xB42A25, 0xFFE0DD),
        "尼康" => (0x745700, 0xFCF1AA),
        "佳能" => (0xB22656, 0xFFE3EE),
        "理光" => (0x315CAC, 0xDFEAFE),
        "哈苏" => (0x7641A2, 0xF0E4FF),
        _ => (0x52525B, 0xECECF0)
    };
    private static TextBlock LabelLine(string text, double size = 13, bool strong = false, uint color = 0x222229)
    {
        var t = new TextBlock { Text = text, FontSize = size, Foreground = Paint(color), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (strong) t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        return t;
    }
    private static Border TagFor(string brand)
    {
        var (fg, bg) = Tint(brand);
        return new Border { Child = LabelLine(brand, 11, true, fg), Padding = new Thickness(6, 1, 6, 1), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center, Background = Paint(bg) };
    }
    private static Grid Split(FrameworkElement left, FrameworkElement right, double gap = 6)
    {
        var grid = new Grid { ColumnSpacing = gap };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(right, 1); grid.Children.Add(left); grid.Children.Add(right);
        return grid;
    }
    private static Button Small(string text, Action? action = null)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 5, 10, 5), FontSize = 13, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        if (action != null) b.Click += (_, _) => action();
        return b;
    }
    private async Task ExportLooks()
    {
        var data = Filters.Pack(board.Slots,Format,settings);
        var empty=string.Join("、",Enumerable.Range(0,24).Where(i=>board.Slots[i]<0).Select(i=>$"F{i+1:00}"));
        if(await Dialog("另存整套滤镜库",Stack(TitleText($"v{Format}   ·   已用 {board.Count} / 24"),
            Note(empty==""?"机内成功读取后会替换全部 24 槽。":"机内成功读取后将清空以下槽位\n"+empty),
            Note(Format==6?"需要支持 v6 的功能内容，如本版 4.47。恢复 4.44 后请换回旧库。":"请确认机身已启用兼容的自定义滤镜功能。")),
            Format==6?"确认支持 v6，另存":"另存 BIN")!=ContentDialogResult.Primary)return;
        if (!Filters.Unpack(data).SequenceEqual(board.Slots)) throw new InvalidDataException("编排校验失败。");
        if (await SelectFolder() is not string folder) return;
        LocalFolder(folder);
        var path = Path.Combine(folder, "R5NATIVE.BIN");
        if (File.Exists(path))
        {
            if (await Dialog("该目录已有滤镜文件", "保留原文件，新建子文件夹保存本次编排。", "另存一份") != ContentDialogResult.Primary) return;
            folder = Directory.CreateDirectory(Path.Combine(folder, "A7R5-滤镜-" + Guid.NewGuid().ToString("N")[..8])).FullName;
            path = Path.Combine(folder, "R5NATIVE.BIN");
        }
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) { stream.Write(data); stream.Flush(true); }
        if (!File.ReadAllBytes(path).SequenceEqual(data)) throw new IOException("导出文件读回不一致。");
        string note = "修改槽位无需重新生成固件。";
        if (Format == 6)
            note = FilterExport.Remember(ExportNotes,path,data,board.Slots,settings)
                ? "已在本机记录未调整的槽位。从原路径导回可保留高光设置的区别。"
                : "BIN 已核对。本机未能保存槽位记录，导回时请核对模式 0。";
        await Dialog("已导出并读回核对", Stack(Note(path), Note(note)));
    }
    private void FilterPage()
    {
        Header("滤镜库", "本机独立草稿   /   拖动调整顺序，导出时整库替换。");
        LoadBoard();
        var items = Filters.Items;
        bool moving = false, changing = false;
        int dragSlot = -1, dragRecipe = -1;
        string brand = "";
        var panel = new Grid { ColumnSpacing = 14, RowSpacing = 12 };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.56, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Microsoft.UI.Xaml.Input.Pointer? captured = null;
        Windows.Foundation.Point start = default;
        var compatible=Note("");
        Button editExtra=null!;
        var usage = LabelLine("", 13, true, 0x71717A);
        var count = LabelLine("", 13, true, 0x71717A);
        var status = LabelLine("", 13, true);
        var message = LabelLine("拖动卡片可调整顺序", 12, false, 0x71717A);
        var target = LabelLine("", 12, true, 0x53535C);
        var cards = Small("卡片");
        var list = Small("清单");
        var views = Row(cards, list); views.Spacing = 3;
        var mode = new ComboBox { ItemsSource = new[] { "交换位置", "插入并顺移" }, SelectedIndex = board.Insert ? 1 : 0, Width = 121, FontSize = 13 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(mode, "槽位移动方式");
        var layout = new MenuFlyout();
        var sort = new DropDownButton { Content = "自动整理", Flyout = layout, FontSize = 13, Padding = new Thickness(9, 4, 9, 4) };
        var undo = Small("撤销");
        ToolTipService.SetToolTip(undo, "撤销上一步  Ctrl+Z");
        var dedupe = Small("去重");
        ToolTipService.SetToolTip(dedupe, "清除重复配方，保留最靠前的槽位");
        var slots = new Button[24];
        var cells = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        var scroll = new ScrollViewer { Content = cells, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var clear = Small("清空此槽");
        var change = Small("点选换位");
        var search = new TextBox { PlaceholderText = "搜品牌、风格、名称或简称", FontSize = 13 };
        var pick = Small("挑滤镜");
        var earlier = Small("←");
        var later = Small("→");
        ToolTipService.SetToolTip(earlier, "前移一个槽位");
        ToolTipService.SetToolTip(later, "后移一个槽位");
        var actions = Row(earlier, later, pick, change, clear); actions.Spacing = 5;
        var category = new ComboBox { Width = 118, FontSize = 13 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(category, "配方分类");
        var brands = new Grid { ColumnSpacing = 5, RowSpacing = 5 };
        var options = new List<Button>();
        var catalog = new StackPanel { Spacing = 0 };
        var browse = new ScrollViewer { Content = catalog, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var catalogRows = new Dictionary<int, (Grid Row, Button Where, Button Put)>();
        var export = ActionButton("导出 R5NATIVE.BIN", ExportLooks, true);
        void MoveOne(int step)
        {
            if ((uint)(board.Active + step) >= 24 || board.Slots[board.Active] < 0) return;
            board.Move(board.Active, board.Active + step);
            Update("已移动至 " + Slot(board.Active));
            slots[board.Active].StartBringIntoView();
        }
        earlier.Click += (_, _) => MoveOne(-1);
        later.Click += (_, _) => MoveOne(1);
        cards.Click += (_, _) => SetView(false);
        list.Click += (_, _) => SetView(true);
        undo.Click += (_, _) => { board.Undo(); Update("已撤销上一步"); };
        dedupe.Click += (_, _) => { board.Dedupe(); Update("已保留每种配方最靠前的槽位"); };
        clear.Click += (_, _) => { board.Clear(); Update("已清空当前槽位"); };
        change.Click += (_, _) => { moving = !moving; Draw(); };
        pick.Click += (_, _) => { moving = false; Draw(); search.Focus(FocusState.Programmatic); };
        foreach (var (method, title) in new[] { (Arrange.Brand, "按品牌，再按滤镜全名"), (Arrange.Short, "按机内简称 A–Z"), (Arrange.Group, "按分类，再按简称"), (Arrange.Compact, "仅将空槽移到末尾") })
        {
            var choice = new MenuFlyoutItem { Text = title };
            choice.Click += (_, _) => { board.Sort(method); Update("已整理 · " + title); };
            layout.Items.Add(choice);
        }

        var reset = ActionButton("恢复默认", async () =>
        {
            if (await Dialog("恢复默认 24 槽", "将重置配方、扩展设置和撤销记录，建议先导出当前库。", "恢复默认") == ContentDialogResult.Primary) { board.Load(Filters.Defaults(),0,5); Update("已恢复随包精选"); }
        });
        reset.Padding = new Thickness(10, 5, 10, 5); reset.FontSize = 13;

        var tools = Row(mode, sort, dedupe, undo, reset); tools.Spacing = 6;

        var import = ActionButton("导入 BIN", async () =>
        {
            if (await SelectFile(".bin") is not string path) return;
            LocalFolder(Path.GetDirectoryName(path)!);
            if (new FileInfo(path).Length > Filters.Header + 24 * 2476) throw new InvalidDataException("文件过大。");
            var bytes=File.ReadAllBytes(path);
            var ids=Filters.ReadBank(bytes,out var format,out var extra);
            string note = "";
            if (format == 6 && !FilterExport.Restore(ExportNotes,path,bytes,ids,extra) && extra.Values.Any(Filters.AllZero))
                note = "\n\n这份 BIN 无法区分未设置和手动选择的模式 0。默认保留原值，同步时可选择改用 PT。";
            if(await Dialog("用文件替换当前草稿？",$"v{format}  ·  {ids.Count(i=>i>=0)} / 24 槽。原 BIN 不变，当前撤销记录将清空。"+note,"导入")!=ContentDialogResult.Primary)return;
            board.Load(ids,0,format,extra); Update("已导入 " + Path.GetFileName(path));
        });
        FilterActions.Visibility = Visibility.Visible;
        FilterActions.Children.Add(import); FilterActions.Children.Add(export);

        static string Slot(int i) => $"F{i + 1:00}";
        void Save()
        {
            try { SaveBoard(); }
            catch (Exception ex) { Tell("草稿未能保存", ex.Message, InfoBarSeverity.Warning); }
        }
        void Update(string text)
        {
            moving = false; message.Text = text; Save(); Draw();
        }
        void Select(int i, bool locate = false)
        {
            if (moving && !locate)
            {
                int origin = board.Active;
                board.Move(origin, i);
                Update(origin == i ? "已取消移动" : $"{Slot(origin)} 已移到 {Slot(i)}");
            }
            else
            {
                moving = false; board.Select(i); Draw(); Save();
            }
            if (locate) slots[i].StartBringIntoView();
        }
        void Place(int id, int to)
        {
            int from = Array.IndexOf(board.Slots, id);
            board.Place(id, to);
            Update(from >= 0 && from != to ? $"已将 {Slot(from)} 的配方移至 {Slot(to)}" : $"{items[id].Short} 已放入 {Slot(to)}");
        }
        void Highlight(int i, bool on)
        {
            var button = slots[i];
            bool selected = i == board.Active;
            bool dup = board.Slots[i] >= 0 && Array.IndexOf(board.Slots, board.Slots[i]) != i;
            button.Background = Paint(on ? 0xFFE2CCu : selected ? 0xFFF5ECu : dup ? 0xFFF0F0u : 0xFFFFFFu);
            button.BorderBrush = Paint(on || selected ? 0xEF6A11u : dup ? 0xDC4848u : 0xE0E0E5u);
            button.BorderThickness = new Thickness(on || selected ? 2 : 1);
            button.Padding = board.AsList ? new Thickness(10, 3, 10, 3) : new Thickness(selected || on ? 8 : 9, selected || on ? 4 : 5, selected || on ? 8 : 9, selected || on ? 4 : 5);
        }
        // Keep recipe moves inside this panel. No OLE or clipboard transfer.


        int hover = -1;
        bool dragging = false;
        var ghostText = LabelLine("", 13, true, 0xFFFFFF);
        var translation = new TranslateTransform();
        var ghost = new Border
        {
            Child = ghostText,
            Padding = new Thickness(12, 7, 12, 7),
            CornerRadius = new CornerRadius(8),
            Background = Paint(0x202025),
            Opacity = .93,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            RenderTransform = translation
        };
        void DragSource(UIElement surface, int slot, int id)
        {
            surface.PointerPressed += (_, e) =>
            {
                var point = e.GetCurrentPoint(panel);
                if (busy || captured != null || !point.Properties.IsLeftButtonPressed ||
                    e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse) return;
                if (!panel.CapturePointer(e.Pointer)) return;
                start = point.Position;
                captured = e.Pointer; dragSlot = slot; dragRecipe = id;
                e.Handled = true;
            };
        }
        bool Crossed(Windows.Foundation.Point p) => Math.Abs(p.X - start.X) > 5 || Math.Abs(p.Y - start.Y) > 5;
        bool Within(FrameworkElement box, Windows.Foundation.Point p)
        {
            var q = panel.TransformToVisual(box).TransformPoint(p);
            return q.X >= 0 && q.Y >= 0 && q.X < box.ActualWidth && q.Y < box.ActualHeight;
        }
        int Hit(Windows.Foundation.Point p) => Within(scroll, p) ? Array.FindIndex(slots, cell => Within(cell, p)) : -1;
        void Release()
        {
            var prior = captured; captured = null; dragSlot = dragRecipe = -1;
            ghost.Visibility = Visibility.Collapsed;
            if (hover >= 0) Highlight(hover, false);
            hover = -1; dragging = false;
            if (prior != null) panel.ReleasePointerCapture(prior);
        }
        panel.PointerMoved += (_, e) =>
        {
            if (captured?.PointerId != e.Pointer.PointerId) return;
            var p = e.GetCurrentPoint(panel).Position;
            if (!dragging && !Crossed(p)) return;
            int id = dragSlot >= 0 ? board.Slots[dragSlot] : dragRecipe;
            if (id < 0) return;
            if (!dragging)
            {
                dragging = true; moving = false;
                ghostText.Text = items[id].Brand + " · " + items[id].Title;
                ghost.Visibility = Visibility.Visible;
            }
            translation.X = p.X + 13; translation.Y = p.Y + 14;
            int dest = Hit(p);
            if (dest != hover)
            {
                if (hover >= 0) Highlight(hover, false);
                if (dest >= 0) Highlight(dest, true);
                hover = dest;
            }
            message.Text = dest < 0 ? "拖到目标槽位，Esc 取消" : (dragSlot < 0 ? "放入 " : board.Insert ? "插入并顺移至 " : "交换至 ") + Slot(dest);
            e.Handled = true;
        };
        panel.PointerReleased += (_, e) =>
        {
            if (captured?.PointerId != e.Pointer.PointerId) return;
            var p = e.GetCurrentPoint(panel).Position;
            int origin = dragSlot, id = dragRecipe, dest = Hit(p);
            bool moved = dragging || Crossed(p);
            Release();
            e.Handled = true;
            if (!moved)
            {
                if (origin >= 0) Select(origin);
                return;
            }
            if (busy || dest < 0 || dest == origin || (origin >= 0 && board.Slots[origin] < 0))
            {
                message.Text = "已取消拖动"; return;
            }
            if (origin >= 0)
            {
                board.Move(origin, dest);
                Update(Slot(origin) + " → " + Slot(dest));
            }
            else Place(id, dest);
        };
        panel.PointerCaptureLost += (_, e) => { if (captured?.PointerId == e.Pointer.PointerId) Release(); };
        panel.PointerCanceled += (_, e) => { if (captured?.PointerId == e.Pointer.PointerId) Release(); };
        panel.Unloaded += (_, _) => Release();
        for (int i = 0; i < 24; i++)
        {
            int at = i;
            var cell = slots[i] = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                CornerRadius = new CornerRadius(8)
            };
            cell.Click += (_, _) => Select(at);
            cells.Children.Add(cell);
        }
        void SetView(bool asList)
        {
            bool changed = board.AsList != asList;
            board.AsList = asList;
            int cols = asList ? 1 : 4;
            cells.RowDefinitions.Clear(); cells.ColumnDefinitions.Clear();
            for (int i = 0; i < cols; i++) cells.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 24 / cols; i++) cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < 24; i++) { Grid.SetRow(slots[i], i / cols); Grid.SetColumn(slots[i], i % cols); }
            foreach (var button in new[] { cards, list })
            {
                bool selected = (button == list) == asList;
                button.Background = ColorOf(selected ? "Ink" : "Slot"); button.Foreground = ColorOf(selected ? "Paper" : "Ink");
            }
            Draw(); if (changed) Save();
            slots[board.Active].StartBringIntoView();
        }
        FrameworkElement SlotContent(int at, Preset? item)
        {
            var number = LabelLine(Slot(at), 11, true, 0x666671);
            var name = LabelLine(item?.Title ?? "空槽", 13, true, item == null ? 0x909099u : 0x1B1B21u);
            var hint = LabelLine(item?.Hint ?? "拖入滤镜", 11, false, 0x696973);
            if (board.AsList)
            {
                var info = Row(number, TagFor(item?.Brand ?? "—"));
                var line = Split(name, LabelLine(item?.Short ?? "", 12, true, 0x52525B));
                var grid = new Grid { ColumnSpacing = 15, Height = 31 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(line, 1); Grid.SetColumn(hint, 2);
                grid.Children.Add(info); grid.Children.Add(line); grid.Children.Add(hint); return grid;
            }
            var head = Split(number, item == null ? new Border() : TagFor(item.Brand));
            var card = Stack(head, name, hint); card.Spacing = 1; return card;
        }
        editExtra=ActionButton("调整当前槽 · v6",async()=>
        {
            int i=board.Slots[board.Active];if(i<0)return;
            string id=Filters.Keys[i];byte[] extra=settings.GetValueOrDefault(id)??new byte[28];
            var curve=new ComboBox{Header="高光模式",ItemsSource=new[]{"0  默认","1  PT（REA）","2  自定义曲线"},SelectedIndex=extra[0],HorizontalAlignment=HorizontalAlignment.Stretch};
            var nums=Enumerable.Range(1,3).Select(n=>new TextBox{Header=new[]{"YGain","拐点","斜率"}[n-1],MaxLength=4,Width=110,Text=extra[0]==2?BitConverter.ToUInt16(extra,n*2).ToString():new[]{"512","3072","1024"}[n-1]}).ToArray();
            var controls=Row(nums);controls.Visibility=Show(curve.SelectedIndex==2);curve.SelectionChanged+=(_,_)=>controls.Visibility=Show(curve.SelectedIndex==2);
            var tune=new TextBox{Header="八项默认值 · 英文逗号分隔，留空表示未设置",Text=string.Join(",",Enumerable.Range(0,8).Select(j=>(extra[8]&(1<<j))!=0?unchecked((sbyte)extra[9+j]).ToString():""))};
            if(await Dialog("v6 参数 · "+items[i].Short,Stack(Note("随配方移动。需支持 v6 的固件。重置精选可恢复旧格式。"),curve,controls,Note("YGain 256–1024，拐点与斜率 256–4096。"),tune,Note("依次为 −9…9、−9…9、−9…9、0…9、−9…9、0…9、1…5、0…9。0 和留空含义不同。")),"应用至 v6 草稿")!=ContentDialogResult.Primary)return;
            var x=new byte[28];x[0]=(byte)curve.SelectedIndex;
            if(x[0]==2)for(int j=0;j<3;j++)BitConverter.GetBytes(ushort.Parse(nums[j].Text)).CopyTo(x,2+j*2);
            var fields=tune.Text.Replace('，',',').Split(',');
            if(fields.Length!=8)throw new InvalidDataException("需要 8 项，请保留 7 个逗号。");
            for(int j=0;j<8;j++)if(fields[j].Trim()!=""){x[8]|=(byte)(1<<j);x[9+j]=unchecked((byte)sbyte.Parse(fields[j]));}
            board.EditExtension(id,x); Update("已保存 v6 参数");
        });
        void Draw()
        {
            usage.Text = $"{board.Count} / 24";
            compatible.Text=$"v{Format}   ·   空槽 {24-board.Count} 个   /   "+(Format==6?"仅限支持 v6 的固件内容，保留扩展参数":"基础库，兼容完整 4.44 内容");
            editExtra.IsEnabled=board.Slots[board.Active]>=0;
            int active = board.Active, selected = board.Slots[active];
            bool empty = selected < 0;
            for (int i = 0; i < 24; i++)
            {
                int id = board.Slots[i]; var item = id < 0 ? null : items[id];
                var b = slots[i];
                var face = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Child = SlotContent(i, item) };
                DragSource(face, i, -1);
                b.Content = face; Highlight(i, false);
                string label = Slot(i) + "   " + (item?.Description ?? "空槽");
                ToolTipService.SetToolTip(b, label);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
            }
            earlier.IsEnabled = !empty && active > 0;
            later.IsEnabled = !empty && active < 23;
            clear.IsEnabled = change.IsEnabled = !empty; undo.IsEnabled = board.CanUndo;
            dedupe.IsEnabled = board.Duplicates > 0;
            dedupe.Content = board.Duplicates > 0 ? $"去重 {board.Duplicates}" : "去重";
            export.IsEnabled = board.Count > 0 && board.Duplicates == 0;
            change.Content = moving ? "取消移动" : board.Insert ? "点选插入" : "点选换位";
            string caption = empty ? "空槽" : items[selected].Brand + " · " + items[selected].Title;
            target.Text = "正在编辑   " + Slot(active) + "    " + caption;
            status.Text = moving ? "请点选目标槽位，Esc 取消" : Slot(active) + "   " + caption + (empty ? "" : "   /   " + items[selected].Short);
            ToolTipService.SetToolTip(status, empty ? "空槽" : items[selected].Description);
            if (board.Duplicates > 0) message.Text = "存在重复配方，请先去重再导出";
            foreach (var id in catalogRows.Keys) MarkRow(id);
        }
        void MarkRow(int id)
        {
            var (row, where, put) = catalogRows[id];
            int found = Array.IndexOf(board.Slots, id);
            bool active = board.Slots[board.Active] == id;
            where.Visibility = Show(found >= 0); where.Content = Slot(found);
            put.IsEnabled = !active;
            put.Content = active ? "当前" : found >= 0 && board.Slots[board.Active] >= 0 ? "换入" : "放入";
            row.Background = Paint(active ? 0xFFF6EFu : 0xFFFFFFu);
            ToolTipService.SetToolTip(put, active ? "已在当前槽位" : "放入 " + Slot(board.Active));
        }
        Grid CatalogRow(int id)
        {
            if (catalogRows.TryGetValue(id, out var found)) return found.Row;
            var item = items[id];
            var where = Small("", () => { int i = Array.IndexOf(board.Slots, id); if (i >= 0) Select(i, true); });
            where.Background = Paint(0xF1F2F5); where.BorderThickness = new Thickness(0); where.FontSize = 12;
            where.Padding = new Thickness(5, 3, 5, 3);
            ToolTipService.SetToolTip(where, "定位已用槽位");
            var put = Small("放入", () => Place(id, board.Active)); put.Padding = new Thickness(8, 4, 8, 4);
            var actions = Row(where, put); actions.Spacing = 5; actions.VerticalAlignment = VerticalAlignment.Center;
            var detail = LabelLine(string.Join("  ·  ", new[] { item.Hint, item.Category, item.Short }.Distinct()), 11, false, 0x6B6B76);
            var title = LabelLine(item.Title+(item.V6!=null?" · v6":""), 13, true);
            var info = Stack(title, detail); info.Spacing = 2;
            var data = new Grid { ColumnSpacing = 8 };
            data.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            data.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); data.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(info, 1); data.Children.Add(TagFor(item.Brand)); data.Children.Add(info);
            ToolTipService.SetToolTip(data, item.Description + " · 可直接拖动");
            var row = Split(data, actions);
            row.BorderBrush = Paint(0xEDEDF0); row.BorderThickness = new Thickness(0, 0, 0, 1); row.Padding = new Thickness(5, 8, 7, 8);
            DragSource(data, -1, id);
            data.DoubleTapped += (_, _) => Place(id, board.Active);
            catalogRows.Add(id, (row, where, put)); MarkRow(id);
            return row;
        }
        var legacy = new CheckBox{Content="含旧版",IsChecked=false};
        var results = new List<int>();
        int rendered = 0;
        void More()
        {
            int last = Math.Min(results.Count, rendered + 20);
            while (rendered < last) catalog.Children.Add(CatalogRow(results[rendered++]));
        }
        void Search()
        {
            if (changing) return;
            var words = search.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var group = category.SelectedIndex > 0 ? category.SelectedItem as string : null;
            results = Enumerable.Range(0, items.Length).Where(i => (i<24 || items[i].V6!=null || legacy.IsChecked==true) && (brand == "" || items[i].Brand == brand)
                && (group == null || items[i].Category == group) && items[i].Matches(words)).ToList();
            catalog.Children.Clear(); rendered = 0; More();
            count.Text = $"{results.Count} 款";
            if (results.Count == 0) catalog.Children.Add(Note("没有匹配的滤镜，试试其他品牌或关键词。"));
            browse.ChangeView(null, 0, null, true);
        }
        browse.ViewChanged += (_, _) => { if (browse.ScrollableHeight - browse.VerticalOffset < 180) More(); };
        void ChooseBrand(string value)
        {
            brand = value;
            foreach (var b in options)
            {
                var name = (string)b.Tag; bool selected = name == brand;
                var (color, bg) = Tint(name);
                b.Background = selected ? ColorOf("Ink") : Paint(bg);
                b.Foreground = selected ? ColorOf("Paper") : Paint(color);
            }
            changing = true;
            category.ItemsSource = new[] { "全部分类" }.Concat(items.Where(i => brand == "" || i.Brand == brand).Select(i => i.Category).Distinct().Order()).ToArray();
            category.SelectedIndex = 0; changing = false;
            Search();
        }
        for (int i = 0; i < 4; i++) brands.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) brands.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (string name in new[] { "" }.Concat(Preset.Brands))
        {
            int i = options.Count;
            var b = Small(name == "" ? "全部品牌" : name, () => ChooseBrand(name));
            b.Tag = name; b.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            b.Padding = new Thickness(3, 5, 3, 5); b.BorderThickness = new Thickness(0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(b, i % 4); Grid.SetRow(b, i / 4); brands.Children.Add(b); options.Add(b);
        }
        legacy.Click += (_,_)=>Search();
        category.SelectionChanged += (_, _) => Search();
        search.TextChanged += (_, _) => Search();
        mode.SelectionChanged += (_, _) => { board.Insert = mode.SelectedIndex == 1; Update(board.Insert ? "插入时，中间的槽位会依次顺移" : "交换时，仅对调两个槽位"); };
        var left = Card(Split(Row(TitleText("我的槽位"), usage), views), tools, scroll, Split(status, actions));
        var right = Card(Split(TitleText("滤镜目录"), Row(legacy,count)), brands, Split(search, category), target, browse);
        foreach (var box in new[] { left, right })
        {
            box.Padding = new Thickness(15, 13, 15, 13); ((StackPanel)box.Child).Spacing = 9;
        }
        panel.Children.Add(left); panel.Children.Add(right);
        Grid.SetColumnSpan(ghost, 2); Grid.SetRowSpan(ghost, 2); panel.Children.Add(ghost);
        void Resize(double width)
        {
            bool narrow = width < 920;
            panel.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(right, narrow ? 0 : 1); Grid.SetRow(right, narrow ? 1 : 0);
        }
        scroll.Height = 438; browse.Height = 356;
        Resize(Other.ActualWidth > 0 ? Other.ActualWidth : Root.ActualWidth - 66);
        panel.SizeChanged += (_, e) => Resize(e.NewSize.Width);
        var shortcut = new KeyboardAccelerator { Key = VirtualKey.Z, Modifiers = VirtualKeyModifiers.Control };
        shortcut.Invoked += (_, e) =>
        {
            if (busy || search.FocusState != FocusState.Unfocused || !board.CanUndo) return;
            board.Undo(); Update("已撤销上一步"); e.Handled = true;
        };
        panel.KeyboardAccelerators.Add(shortcut);
        panel.KeyDown += (_, e) => { if (e.Key == VirtualKey.Escape && (moving || captured != null)) { Release(); moving = false; Draw(); e.Handled = true; } };
        var sync = ActionButton("同步新版参数",async () =>
        {
            var next=Filters.Sync(board.Slots,settings);
            var zeros=Filters.ZeroSlots(next.Slots,next.Settings);
            if(next.Changed==0 && zeros.Length==0){message.Text="没有可同步的槽位。已有微调和未匹配项保持不变。";return;}
            var matched=next.Slots.Where(i=>i>=0 && items[i].V6!=null).Select(i=>next.Settings[Filters.Keys[i]]).ToArray();
            var stats=Note("");
            var pt=new CheckBox { Content=$"将 {zeros.Length} 个全零槽改用 PT", IsChecked=false };
            void PreviewModes()
            {
                int extra=pt.IsChecked==true?zeros.Length:0;
                stats.Text=$"同步后   PT {matched.Count(x=>x[0]==1)+extra} 槽  ·  模式 0 {matched.Count(x=>x[0]==0)-extra} 槽  ·  自定义曲线 {matched.Count(x=>x[0]==2)} 槽";
            }
            var details=Stack(Note($"匹配 {matched.Length} 槽，未匹配的配方保持原样。旧版哈苏会换成 C2 / F2。"),stats);
            if(zeros.Length>0)
            {
                details.Children.Add(pt);
                details.Children.Add(Note(string.Join("、",zeros.Select(Slot))+"\n这些槽的高光和微调参数全为零，可能包含手动选择的模式 0。默认保留。"));
                pt.Checked+=(_,_)=>PreviewModes(); pt.Unchecked+=(_,_)=>PreviewModes();
            }
            PreviewModes();
            details.Children.Add(Note("同步会清空撤销记录。旧版草稿和原 BIN 保持不变。"));
            if(await Dialog("同步到 v6 草稿",details,"同步")!=ContentDialogResult.Primary)return;
            if(pt.IsChecked==true) Filters.EnablePt(next.Slots,next.Settings);
            else if(next.Changed==0){message.Text="已保留模式 0，草稿未变。";return;}
            board.Load(next.Slots,board.Active,6,next.Settings);
            Update("已同步。"+stats.Text+"。导出后才会写入新 BIN。");
        });
        Other.Children.Add(Split(compatible,Row(sync,editExtra)));
        Other.Children.Add(panel);
        Other.Children.Add(Split(message, LabelLine(LooksSwitch.IsOn ? "本机草稿自动保存   ·   HNCS 为实验拟合" : "当前生成方案已关闭自定义滤镜", 12, false, 0x71717A)));
        SetView(board.AsList); ChooseBrand("");
#if DEBUG
        if (PreviewDir != null) previewFilter = (name, showList) => { ChooseBrand(name); SetView(showList); };
#endif
    }
#if DEBUG
    private Action<string, bool>? previewFilter;
#endif
}

