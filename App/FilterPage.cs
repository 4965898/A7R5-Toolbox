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
        catch { draftLoaded=false;throw new InvalidDataException(Lang.Get("FilterPage.LoadBoard.1")); }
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
        return new Border { Child = LabelLine(Lang.Message(brand), 11, true, fg), Padding = new Thickness(6, 1, 6, 1), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center, Background = Paint(bg) };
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
    // A curve selection can expand after the dialog has already measured its content.
    private async Task<ContentDialogResult> FilterDialog(string title, FrameworkElement content, string? yes = null)
    {
        var body = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 12, 0)
        };
        void Fit() => body.MaxHeight = Math.Clamp(Root.ActualHeight - (TextScale > 1.5 ? 275 : 205), 140, 560);
        void Resized(object sender, SizeChangedEventArgs args) => Fit();
        Fit();
        Root.SizeChanged += Resized;
        try { return await Dialog(title, body, yes); }
        finally { Root.SizeChanged -= Resized; }
    }

    private async Task ExportLooks()
    {
        var data = Filters.Pack(board.Slots,Format,settings);
        var empty=string.Join("、",Enumerable.Range(0,24).Where(i=>board.Slots[i]<0).Select(i=>$"F{i+1:00}"));
        if(await FilterDialog(Lang.Get("FilterPage.ExportLooks.1"),Stack(TitleText(Lang.F("FilterPage.ExportLooks.2", Format, board.Count)),
            Note(empty==""?Lang.Get("FilterPage.ExportLooks.3"):Lang.Get("FilterPage.ExportLooks.4")+empty),
            Note(Format==6?Lang.Get("FilterPage.ExportLooks.5"):Lang.Get("FilterPage.ExportLooks.6"))),
            Format==6?Lang.Get("FilterPage.ExportLooks.7"):Lang.Get("FilterPage.ExportLooks.8"))!=ContentDialogResult.Primary)return;
        if (!Filters.Unpack(data).SequenceEqual(board.Slots)) throw new InvalidDataException(Lang.Get("FilterPage.ExportLooks.9"));
        if (await SelectFolder() is not string folder) return;
        LocalFolder(folder);
        var path = Path.Combine(folder, "R5NATIVE.BIN");
        if (File.Exists(path))
        {
            if (await Dialog(Lang.Get("FilterPage.ExportLooks.10"), Lang.Get("FilterPage.ExportLooks.11"), Lang.Get("FilterPage.ExportLooks.12")) != ContentDialogResult.Primary) return;
            folder = Directory.CreateDirectory(Path.Combine(folder, "A7R5-滤镜-" + Guid.NewGuid().ToString("N")[..8])).FullName;
            path = Path.Combine(folder, "R5NATIVE.BIN");
        }
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) { stream.Write(data); stream.Flush(true); }
        if (!File.ReadAllBytes(path).SequenceEqual(data)) throw new IOException(Lang.Get("FilterPage.ExportLooks.13"));
        string note = Lang.Get("FilterPage.ExportLooks.14");
        if (Format == 6)
            note = FilterExport.Remember(ExportNotes,path,data,board.Slots,settings)
                ? Lang.Get("FilterPage.ExportLooks.15")
                : Lang.Get("FilterPage.ExportLooks.16");
        await FilterDialog(Lang.Get("FilterPage.ExportLooks.17"), Stack(Note(path), Note(note)));
    }
    private void FilterPage()
    {
        Header(Lang.Get("FilterPage.FilterPage.1"), Lang.Get("FilterPage.FilterPage.2"));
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
        status.TextWrapping = TextWrapping.WrapWholeWords;
        status.MaxLines = 2;
        var message = LabelLine(Lang.Get("FilterPage.FilterPage.3"), 12, false, 0x71717A);
        var target = LabelLine("", 12, true, 0x53535C);
        var cards = Small(Lang.Get("FilterPage.FilterPage.4"));
        var list = Small(Lang.Get("FilterPage.FilterPage.5"));
        var views = Row(cards, list); views.Spacing = 3;
        // Reserve the arrow and padding even when the selected item is the shortest one.
        static double PickerWidth(IEnumerable<string> labels, double minimum)
        {
            const double chrome = 56;
            var text = new TextBlock { FontSize = 13 };
            foreach (var label in labels.Distinct())
            {
                text.Text = label;
                text.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                minimum = Math.Max(minimum, Math.Ceiling(text.DesiredSize.Width) + chrome);
            }
            return minimum;
        }
        var modes = new[] { Lang.Get("FilterPage.FilterPage.6"), Lang.Get("FilterPage.FilterPage.7") };
        var mode = new ComboBox { ItemsSource = modes, SelectedIndex = board.Insert ? 1 : 0, Width = PickerWidth(modes, 121), FontSize = 13 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(mode, Lang.Get("FilterPage.FilterPage.8"));
        var layout = new MenuFlyout();
        var sort = new DropDownButton { Content = Lang.Get("FilterPage.FilterPage.9"), Flyout = layout, FontSize = 13, Padding = new Thickness(9, 4, 9, 4) };
        var undo = Small(Lang.Get("FilterPage.FilterPage.10"));
        ToolTipService.SetToolTip(undo, Lang.Get("FilterPage.FilterPage.11"));
        var dedupe = Small(Lang.Get("FilterPage.FilterPage.12"));
        ToolTipService.SetToolTip(dedupe, Lang.Get("FilterPage.FilterPage.13"));
        var slots = new Button[24];
        var cells = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        var scroll = new ScrollViewer { Content = cells, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var clear = Small(Lang.Get("FilterPage.FilterPage.14"));
        var change = Small(Lang.Get("FilterPage.FilterPage.15"));
        var search = new TextBox { PlaceholderText = Lang.Get("FilterPage.Search"), FontSize = 13 };
        var searchHint = Lang.Get("FilterPage.FilterPage.16");
        ToolTipService.SetToolTip(search, searchHint);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(search, searchHint);
        var pick = Small(Lang.Get("FilterPage.FilterPage.17"));
        var earlier = Small("←");
        var later = Small("→");
        ToolTipService.SetToolTip(earlier, Lang.Get("FilterPage.FilterPage.18"));
        ToolTipService.SetToolTip(later, Lang.Get("FilterPage.FilterPage.19"));
        var actions = Row(earlier, later, pick, change, clear); actions.Spacing = 5;
        var categories = items.Select(item => item.Category).Prepend(Lang.Get("FilterPage.FilterPage.85"));
        var category = new ComboBox { Width = PickerWidth(categories, 118), FontSize = 13 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(category, Lang.Get("FilterPage.FilterPage.20"));
        var brands = new Grid { ColumnSpacing = 5, RowSpacing = 5 };
        var options = new List<Button>();
        var catalog = new StackPanel { Spacing = 0 };
        var browse = new ScrollViewer { Content = catalog, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var catalogRows = new Dictionary<int, (Grid Row, Button Where, Button Put)>();
        var export = ActionButton(Lang.Get("FilterPage.FilterPage.21"), ExportLooks, true);
        void MoveOne(int step)
        {
            if ((uint)(board.Active + step) >= 24 || board.Slots[board.Active] < 0) return;
            board.Move(board.Active, board.Active + step);
            Update(Lang.Get("FilterPage.FilterPage.22") + Slot(board.Active));
            slots[board.Active].StartBringIntoView();
        }
        earlier.Click += (_, _) => MoveOne(-1);
        later.Click += (_, _) => MoveOne(1);
        cards.Click += (_, _) => SetView(false);
        list.Click += (_, _) => SetView(true);
        undo.Click += (_, _) => { board.Undo(); Update(Lang.Get("FilterPage.FilterPage.23")); };
        dedupe.Click += (_, _) => { board.Dedupe(); Update(Lang.Get("FilterPage.FilterPage.24")); };
        clear.Click += (_, _) => { board.Clear(); Update(Lang.Get("FilterPage.FilterPage.25")); };
        change.Click += (_, _) => { moving = !moving; Draw(); };
        pick.Click += (_, _) => { moving = false; Draw(); search.Focus(FocusState.Programmatic); };
        foreach (var (method, title) in new[] { (Arrange.Brand, Lang.Get("FilterPage.FilterPage.26")), (Arrange.Short, Lang.Get("FilterPage.FilterPage.27")), (Arrange.Group, Lang.Get("FilterPage.FilterPage.28")), (Arrange.Compact, Lang.Get("FilterPage.FilterPage.29")) })
        {
            var choice = new MenuFlyoutItem { Text = title };
            choice.Click += (_, _) => { board.Sort(method); Update(Lang.Get("FilterPage.FilterPage.30") + title); };
            layout.Items.Add(choice);
        }

        var reset = ActionButton(Lang.Get("Builder.Content.11"), async () =>
        {
            if (await Dialog(Lang.Get("FilterPage.FilterPage.31"), Lang.Get("FilterPage.FilterPage.32"), Lang.Get("Builder.Content.11")) == ContentDialogResult.Primary) { board.Load(Filters.Defaults(),0,5); Update(Lang.Get("FilterPage.FilterPage.33")); }
        });
        reset.Padding = new Thickness(10, 5, 10, 5); reset.FontSize = 13;

        var tools = Row(mode, sort, dedupe, undo, reset); tools.Spacing = 6;

        var import = ActionButton(Lang.Get("FilterPage.FilterPage.34"), async () =>
        {
            if (await SelectFile(".bin") is not string path) return;
            LocalFolder(Path.GetDirectoryName(path)!);
            if (new FileInfo(path).Length > Filters.Header + 24 * 2476) throw new InvalidDataException(Lang.Get("FilterPage.FilterPage.35"));
            var bytes=File.ReadAllBytes(path);
            var ids=Filters.ReadBank(bytes,out var format,out var extra);
            string note = "";
            if (format == 6 && !FilterExport.Restore(ExportNotes,path,bytes,ids,extra) && extra.Values.Any(Filters.AllZero))
                note = Lang.Get("FilterPage.FilterPage.36");
            if(await Dialog(Lang.Get("FilterPage.FilterPage.37"),Lang.F("FilterPage.FilterPage.38", format, ids.Count(i=>i>=0))+note,Lang.Get("FilterPage.FilterPage.39"))!=ContentDialogResult.Primary)return;
            board.Load(ids,0,format,extra); Update(Lang.Get("FilterPage.FilterPage.40") + Path.GetFileName(path));
        });
        FilterActions.Visibility = Visibility.Visible;
        FilterActions.Children.Add(import); FilterActions.Children.Add(export);

        static string Slot(int i) => $"F{i + 1:00}";
        void Save()
        {
            try { SaveBoard(); }
            catch (Exception ex) { Tell(Lang.Get("FilterPage.FilterPage.41"), ex.Message, InfoBarSeverity.Warning); }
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
                Update(origin == i ? Lang.Get("FilterPage.FilterPage.42") : Lang.F("FilterPage.FilterPage.43", Slot(origin), Slot(i)));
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
            Update(from >= 0 && from != to ? Lang.F("FilterPage.FilterPage.44", Slot(from), Slot(to)) : Lang.F("FilterPage.FilterPage.45", items[id].Short, Slot(to)));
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
                ghostText.Text = Lang.Message(items[id].Brand) + " · " + items[id].Title;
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
            message.Text = dest < 0 ? Lang.Get("FilterPage.FilterPage.46") : (dragSlot < 0 ? Lang.Get("FilterPage.FilterPage.47") : board.Insert ? Lang.Get("FilterPage.FilterPage.48") : Lang.Get("FilterPage.FilterPage.49")) + Slot(dest);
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
                message.Text = Lang.Get("FilterPage.FilterPage.50"); return;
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
        void ArrangeSlots()
        {
            int cols = board.AsList ? 1 : TextScale >= 1.7 ? 2 : TextScale > 1.2 ? 3 : 4;
            cells.RowDefinitions.Clear(); cells.ColumnDefinitions.Clear();
            for (int i = 0; i < cols; i++) cells.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 24 / cols; i++) cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < 24; i++) { Grid.SetRow(slots[i], i / cols); Grid.SetColumn(slots[i], i % cols); }
        }
        void SetView(bool asList)
        {
            bool changed = board.AsList != asList;
            board.AsList = asList;
            ArrangeSlots();
            foreach (var button in new[] { cards, list })
            {
                bool selected = (button == list) == asList;
                button.Background = ColorOf(selected ? "Ink" : "Slot"); button.Foreground = ColorOf(selected ? "Paper" : "Ink");
            }
            Draw(); if (changed) Save();
            slots[board.Active].StartBringIntoView();
        }
        static string ExtraCode(Preset? item) =>
            item == null || item.Title == item.Short || item.Title.StartsWith(item.Short + " · ", StringComparison.Ordinal)
                ? "" : item.Short;
        FrameworkElement SlotContent(int at, Preset? item)
        {
            var number = LabelLine(Slot(at), 11, true, 0x666671);
            var name = LabelLine(item?.Title ?? Lang.Get("FilterPage.FilterPage.51"), 13, true, item == null ? 0x909099u : 0x1B1B21u);
            var hint = LabelLine(item?.Hint ?? Lang.Get("FilterPage.FilterPage.52"), 11, false, 0x696973);
            hint.TextWrapping = TextWrapping.WrapWholeWords;
            hint.MaxLines = 2;
            name.TextWrapping = TextWrapping.WrapWholeWords;
            name.MaxLines = 2;
            if (board.AsList)
            {
                var info = Row(number, TagFor(item?.Brand ?? "—"));
                var code = ExtraCode(item);
                FrameworkElement line = code.Length == 0 ? name : Split(name, LabelLine(code, 12, true, 0x52525B));
                var grid = new Grid { ColumnSpacing = 15, MinHeight = 31 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(line, 1); Grid.SetColumn(hint, 2);
                grid.Children.Add(info); grid.Children.Add(line); grid.Children.Add(hint); return grid;
            }
            var head = Split(number, item == null ? new Border() : TagFor(item.Brand));
            var card = Stack(head, name, hint); card.Spacing = 1; return card;
        }
        editExtra=ActionButton(Lang.Get("FilterPage.FilterPage.53"),async()=>
        {
            int i=board.Slots[board.Active];if(i<0)return;
            string id=Filters.Keys[i];byte[] extra=settings.GetValueOrDefault(id)??new byte[28];
            var curve=new ComboBox{Header=Lang.Get("FilterPage.FilterPage.54"),ItemsSource=new[]{Lang.Get("FilterPage.FilterPage.55"),"1  PT（REA）",Lang.Get("FilterPage.FilterPage.56")},SelectedIndex=extra[0],HorizontalAlignment=HorizontalAlignment.Stretch};
            var nums=Enumerable.Range(1,3).Select(n=>new TextBox{Header=new[]{"YGain",Lang.Get("FilterPage.FilterPage.57"),Lang.Get("FilterPage.FilterPage.58")}[n-1],MaxLength=4,Width=110,Text=extra[0]==2?BitConverter.ToUInt16(extra,n*2).ToString():new[]{"512","3072","1024"}[n-1]}).ToArray();
            var controls=Row(nums);controls.Visibility=Show(curve.SelectedIndex==2);curve.SelectionChanged+=(_,_)=>controls.Visibility=Show(curve.SelectedIndex==2);
            var tune=new TextBox{Header=Lang.Get("FilterPage.FilterPage.59"),Text=string.Join(",",Enumerable.Range(0,8).Select(j=>(extra[8]&(1<<j))!=0?unchecked((sbyte)extra[9+j]).ToString():""))};
            if(await FilterDialog(Lang.Get("FilterPage.FilterPage.60")+items[i].Short,Stack(Note(Lang.Get("FilterPage.FilterPage.61")),curve,controls,Note(Lang.Get("FilterPage.FilterPage.62")),tune,Note(Lang.Get("FilterPage.FilterPage.63"))),Lang.Get("FilterPage.FilterPage.64"))!=ContentDialogResult.Primary)return;
            var x=new byte[28];x[0]=(byte)curve.SelectedIndex;
            if(x[0]==2)for(int j=0;j<3;j++)BitConverter.GetBytes(ushort.Parse(nums[j].Text)).CopyTo(x,2+j*2);
            var fields=tune.Text.Replace('，',',').Split(',');
            if(fields.Length!=8)throw new InvalidDataException(Lang.Get("FilterPage.FilterPage.65"));
            for(int j=0;j<8;j++)if(fields[j].Trim()!=""){x[8]|=(byte)(1<<j);x[9+j]=unchecked((byte)sbyte.Parse(fields[j]));}
            board.EditExtension(id,x); Update(Lang.Get("FilterPage.FilterPage.66"));
        });
        void Draw()
        {
            usage.Text = $"{board.Count} / 24";
            compatible.Text=Lang.F("FilterPage.FilterPage.67", Format, 24-board.Count)+(Format==6?Lang.Get("FilterPage.FilterPage.68"):Lang.Get("FilterPage.FilterPage.69"));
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
                string label = Slot(i) + "   " + (item?.Description ?? Lang.Get("FilterPage.FilterPage.51"));
                ToolTipService.SetToolTip(b, label);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
            }
            earlier.IsEnabled = !empty && active > 0;
            later.IsEnabled = !empty && active < 23;
            clear.IsEnabled = change.IsEnabled = !empty; undo.IsEnabled = board.CanUndo;
            dedupe.IsEnabled = board.Duplicates > 0;
            dedupe.Content = board.Duplicates > 0 ? Lang.F("FilterPage.FilterPage.70", board.Duplicates) : Lang.Get("FilterPage.FilterPage.12");
            export.IsEnabled = board.Count > 0 && board.Duplicates == 0;
            change.Content = moving ? Lang.Get("FilterPage.FilterPage.71") : board.Insert ? Lang.Get("FilterPage.FilterPage.72") : Lang.Get("FilterPage.FilterPage.15");
            string caption = empty ? Lang.Get("FilterPage.FilterPage.51") : Lang.Message(items[selected].Brand) + " · " + items[selected].Title;
            target.Text = Lang.Get("FilterPage.FilterPage.73") + Slot(active) + "    " + caption;
            var code = empty ? "" : ExtraCode(items[selected]);
            status.Text = moving ? Lang.Get("FilterPage.FilterPage.74") : Slot(active) + "   " + caption + (code.Length > 0 ? "   /   " + code : "");
            ToolTipService.SetToolTip(status, empty ? Lang.Get("FilterPage.FilterPage.51") : items[selected].Description);
            if (board.Duplicates > 0) message.Text = Lang.Get("FilterPage.FilterPage.75");
            foreach (var id in catalogRows.Keys) MarkRow(id);
        }
        void MarkRow(int id)
        {
            var (row, where, put) = catalogRows[id];
            int found = Array.IndexOf(board.Slots, id);
            bool active = board.Slots[board.Active] == id;
            where.Visibility = Show(found >= 0); where.Content = Slot(found);
            put.IsEnabled = !active;
            put.Content = active ? Lang.Get("FilterPage.FilterPage.76") : found >= 0 && board.Slots[board.Active] >= 0 ? Lang.Get("FilterPage.FilterPage.77") : Lang.Get("FilterPage.FilterPage.78");
            row.Background = Paint(active ? 0xFFF6EFu : 0xFFFFFFu);
            ToolTipService.SetToolTip(put, active ? Lang.Get("FilterPage.FilterPage.79") : Lang.Get("FilterPage.FilterPage.47") + Slot(board.Active));
        }
        Grid CatalogRow(int id)
        {
            if (catalogRows.TryGetValue(id, out var found)) return found.Row;
            var item = items[id];
            var where = Small("", () => { int i = Array.IndexOf(board.Slots, id); if (i >= 0) Select(i, true); });
            where.Background = Paint(0xF1F2F5); where.BorderThickness = new Thickness(0); where.FontSize = 12;
            where.Padding = new Thickness(5, 3, 5, 3);
            ToolTipService.SetToolTip(where, Lang.Get("FilterPage.FilterPage.80"));
            var put = Small(Lang.Get("FilterPage.FilterPage.78"), () => Place(id, board.Active)); put.Padding = new Thickness(8, 4, 8, 4);
            var actions = Row(where, put); actions.Spacing = 5; actions.VerticalAlignment = VerticalAlignment.Center;
            var detail = LabelLine(string.Join("  ·  ", new[] { item.Hint, item.Category, item.Short }.Distinct()), 11, false, 0x6B6B76);
            var title = LabelLine(item.Title+(item.V6!=null?" · v6":""), 13, true);
            title.TextWrapping = detail.TextWrapping = TextWrapping.WrapWholeWords;
            title.MaxLines = detail.MaxLines = 2;
            var info = Stack(title, detail); info.Spacing = 2;
            var data = new Grid { ColumnSpacing = 8 };
            data.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            data.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); data.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(info, 1); data.Children.Add(TagFor(item.Brand)); data.Children.Add(info);
            ToolTipService.SetToolTip(data, item.Description + Lang.Get("FilterPage.FilterPage.81"));
            var row = Split(data, actions);
            row.BorderBrush = Paint(0xEDEDF0); row.BorderThickness = new Thickness(0, 0, 0, 1); row.Padding = new Thickness(5, 8, 7, 8);
            DragSource(data, -1, id);
            data.DoubleTapped += (_, _) => Place(id, board.Active);
            catalogRows.Add(id, (row, where, put)); MarkRow(id);
            return row;
        }
        var legacy = new CheckBox{Content=Lang.Get("FilterPage.FilterPage.82"),IsChecked=false};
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
            count.Text = Lang.F("FilterPage.FilterPage.83", results.Count);
            if (results.Count == 0) catalog.Children.Add(Note(Lang.Get("FilterPage.FilterPage.84")));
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
            category.ItemsSource = new[] { Lang.Get("FilterPage.FilterPage.85") }.Concat(items.Where(i => brand == "" || i.Brand == brand).Select(i => i.Category).Distinct().Order()).ToArray();
            category.SelectedIndex = 0; changing = false;
            Search();
        }
        for (int i = 0; i < 4; i++) brands.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) brands.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (string name in new[] { "" }.Concat(Preset.Brands))
        {
            int i = options.Count;
            var b = Small(name == "" ? Lang.Get("FilterPage.FilterPage.86") : Lang.Message(name), () => ChooseBrand(name));
            b.Tag = name; b.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            b.Padding = new Thickness(3, 5, 3, 5); b.BorderThickness = new Thickness(0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(b, i % 4); Grid.SetRow(b, i / 4); brands.Children.Add(b); options.Add(b);
        }
        legacy.Click += (_,_)=>Search();
        category.SelectionChanged += (_, _) => Search();
        search.TextChanged += (_, _) => Search();
        mode.SelectionChanged += (_, _) => { board.Insert = mode.SelectedIndex == 1; Update(board.Insert ? Lang.Get("FilterPage.FilterPage.87") : Lang.Get("FilterPage.FilterPage.88")); };
        target.TextWrapping = TextWrapping.Wrap;
        var footer = Split(status, actions);
        footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var left = Card(Split(Row(TitleText(Lang.Get("FilterPage.FilterPage.89")), usage), views), tools, scroll, footer);
        var right = Card(Split(TitleText(Lang.Get("FilterPage.FilterPage.90")), Row(legacy,count)), brands, Split(search, category), target, browse);
        foreach (var box in new[] { left, right })
        {
            box.Padding = new Thickness(15, 13, 15, 13); ((StackPanel)box.Child).Spacing = 9;
        }
        panel.Children.Add(left); panel.Children.Add(right);
        Grid.SetColumnSpan(ghost, 2); Grid.SetRowSpan(ghost, 2); panel.Children.Add(ghost);
        void Resize(double width)
        {
            bool narrow = width < 920 + 700 * (TextScale - 1);
            bool wrapActions = TextScale >= 1.35;
            Grid.SetRow(actions, wrapActions ? 1 : 0);
            Grid.SetColumn(actions, wrapActions ? 0 : 1);
            Grid.SetColumnSpan(status, wrapActions ? 2 : 1);
            footer.RowSpacing = wrapActions ? 6 : 0;
            panel.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(right, narrow ? 0 : 1); Grid.SetRow(right, narrow ? 1 : 0);
        }
        scroll.Height = 438; browse.Height = 356;
        Resize(Other.ActualWidth > 0 ? Other.ActualWidth : Root.ActualWidth - 66);
        panel.SizeChanged += (_, e) => Resize(e.NewSize.Width);
        reflowPage = () =>
        {
            mode.Width = PickerWidth(modes, 121);
            category.Width = PickerWidth(categories, 118);
            Resize(panel.ActualWidth);
            ArrangeSlots();
        };
        var shortcut = new KeyboardAccelerator { Key = VirtualKey.Z, Modifiers = VirtualKeyModifiers.Control };
        shortcut.Invoked += (_, e) =>
        {
            if (busy || search.FocusState != FocusState.Unfocused || !board.CanUndo) return;
            board.Undo(); Update(Lang.Get("FilterPage.FilterPage.23")); e.Handled = true;
        };
        panel.KeyboardAccelerators.Add(shortcut);
        panel.KeyDown += (_, e) => { if (e.Key == VirtualKey.Escape && (moving || captured != null)) { Release(); moving = false; Draw(); e.Handled = true; } };
        var sync = ActionButton(Lang.Get("FilterPage.FilterPage.91"),async () =>
        {
            var next=Filters.Sync(board.Slots,settings);
            var zeros=Filters.ZeroSlots(next.Slots,next.Settings);
            if(next.Changed==0 && zeros.Length==0){message.Text=Lang.Get("FilterPage.FilterPage.92");return;}
            var matched=next.Slots.Where(i=>i>=0 && items[i].V6!=null).Select(i=>next.Settings[Filters.Keys[i]]).ToArray();
            var stats=Note("");
            var pt=new CheckBox { Content=Lang.F("FilterPage.FilterPage.93", zeros.Length), IsChecked=false };
            void PreviewModes()
            {
                int extra=pt.IsChecked==true?zeros.Length:0;
                stats.Text=Lang.F("FilterPage.FilterPage.94", matched.Count(x=>x[0]==1)+extra, matched.Count(x=>x[0]==0)-extra, matched.Count(x=>x[0]==2));
            }
            var details=Stack(Note(Lang.F("FilterPage.FilterPage.95", matched.Length)),stats);
            if(zeros.Length>0)
            {
                details.Children.Add(pt);
                details.Children.Add(Note(string.Join("、",zeros.Select(Slot))+Lang.Get("FilterPage.FilterPage.96")));
                pt.Checked+=(_,_)=>PreviewModes(); pt.Unchecked+=(_,_)=>PreviewModes();
            }
            PreviewModes();
            details.Children.Add(Note(Lang.Get("FilterPage.FilterPage.97")));
            if(await FilterDialog(Lang.Get("FilterPage.FilterPage.98"),details,Lang.Get("FilterPage.FilterPage.99"))!=ContentDialogResult.Primary)return;
            if(pt.IsChecked==true) Filters.EnablePt(next.Slots,next.Settings);
            else if(next.Changed==0){message.Text=Lang.Get("FilterPage.FilterPage.100");return;}
            board.Load(next.Slots,board.Active,6,next.Settings);
            Update(Lang.Get("FilterPage.FilterPage.101")+stats.Text+Lang.Get("FilterPage.FilterPage.102"));
        });
        Other.Children.Add(Split(compatible,Row(sync,editExtra)));
        Other.Children.Add(panel);
        Other.Children.Add(Split(message, LabelLine(LooksSwitch.IsOn ? Lang.Get("FilterPage.FilterPage.103") : Lang.Get("FilterPage.FilterPage.104"), 12, false, 0x71717A)));
        SetView(board.AsList); ChooseBrand("");
#if DEBUG
        if (PreviewDir != null) previewFilter = (name, showList) => { ChooseBrand(name); SetView(showList); };
#endif
    }
#if DEBUG
    private Action<string, bool>? previewFilter;
#endif
}

