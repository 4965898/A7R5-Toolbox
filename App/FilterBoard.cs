using System.Globalization;
using System.Text.RegularExpressions;

namespace A7R5Toolbox;

internal sealed partial record Preset
{
    public static readonly string[] Brands = ["富士", "柯达", "徕卡", "尼康", "佳能", "理光", "哈苏", "黑白", "其他"];
    public string Aliases => Brand switch
    {
        "富士" => "Fuji Fujifilm",
        "柯达" => "Kodak",
        "徕卡" => "Leica",
        "尼康" => "Nikon",
        "佳能" => "Canon",
        "理光" => "Ricoh",
        "哈苏" => "HNCS Hasselblad",
        _ => ""
    };
    public string Category => Group switch
    {
        "Fuji Negative" => Lang.Get("FilterBoard.Category.1"),
        "Fuji Positive" => Lang.Get("FilterBoard.Category.2"),
        "富士数码" => Lang.Get("FilterBoard.Category.3"),
        "富士数码-gfx100s2" => "GFX100S II",
        "富士数码-xe5" => "X-E5",
        "Classic BW" => Lang.Get("FilterBoard.Category.4"),
        "Niche BW" => Lang.Get("FilterBoard.Category.5"),
        "Other" => Lang.Get("FilterBoard.Category.6"),
        "HNCS" => Lang.Get("FilterBoard.Category.7"),
        "Kodachrome" => Lang.Get("FilterBoard.Category.8"),
        _ => Lang.Message(Group)
    };
    public string Title => Lang.Message(FormatTitle(true));
    internal string SortTitle => FormatTitle(false);
    private string FormatTitle(bool display)
    {
        string Label(string key) => display ? Lang.Get(key) : Lang.Original(key);
        if (Group == "HNCS")
        {
            var suffix = Name.Split(" / ")[^1];
            return Short+" · "+(display ? Lang.Message(suffix) : suffix);
        }
        if (Group == "随包精选")
        {
            var title = Name.Split('·')[0][2..].Trim();
            if (Short == "NRTP") return Label("FilterBoard.Title.1");
            return title == "GR" ? "GR " + Short[2..] : title;
        }
        var result = Regex.Replace(Name, @"^(Elite )?(Canon|Nikon|Ricoh|Leica|Kodak|Fuji|LL)\s+|^理光", "", RegexOptions.IgnoreCase);
        return Regex.Replace(result, @"(Portra|Ektachrome|Provia|Velvia|Superia|Gold|Ektar|Pro)(?=\d)", "$1 ", RegexOptions.IgnoreCase)
            .Replace("(linear)", Label("FilterBoard.Title.2")).Trim();
    }
    public string Hint => Group switch
    {
        "随包精选" => Lang.Message(Name.Split('·')[^1].Trim()),
        "HNCS" => Short.StartsWith("HNCS-C") ? Lang.Get("FilterBoard.Hint.1") : Lang.Get("FilterBoard.Hint.2"),
        _ => Title.ToLowerInvariant() switch
        {
            "portrait" => Lang.Get("FilterBoard.Hint.3"),
            "portrait snapshot" => Lang.Get("FilterBoard.Hint.4"),
            "portrait studio" => Lang.Get("FilterBoard.Hint.5"),
            "rich tone portrait" => Lang.Get("FilterBoard.Title.1"),
            "landscape" => Lang.Get("FilterBoard.Hint.6"),
            "neutral" => Lang.Get("FilterBoard.Hint.7"),
            "standard" => Lang.Get("FilterBoard.Hint.8"),
            "faithful" => Lang.Get("FilterBoard.Hint.9"),
            "fine detail" => Lang.Get("FilterBoard.Hint.10"),
            "nostalgia" => Lang.Get("FilterBoard.Hint.11"),
            "bleach bypass" => Lang.Get("FilterBoard.Hint.12"),
            "flat" => Lang.Get("FilterBoard.Hint.13"),
            "vivid" => Lang.Get("FilterBoard.Hint.14"),
            "dream" => Lang.Get("FilterBoard.Hint.15"),
            "twilight" => Lang.Get("FilterBoard.Hint.16"),
            "autumn hues" => Lang.Get("FilterBoard.Hint.17"),
            "bleached" => Lang.Get("FilterBoard.Hint.18"),
            "denim" => Lang.Get("FilterBoard.Hint.19"),
            "chrome" => Lang.Get("FilterBoard.Hint.20"),
            "teal" => Lang.Get("FilterBoard.Hint.21"),
            "nostalgic neg." => Lang.Get("FilterBoard.Hint.22"),
            "classic neg." => Lang.Get("FilterBoard.Hint.23"),
            _ => Category
        }
    };
    public string Description => string.Join(" · ", new[] { Lang.Message(Brand), Title, Hint, Category, Short }.Distinct());
    public bool Matches(string[] words) => words.Length == 0 || words.All(word =>
        $"{Description} {Brand} {Group} {Name} {Aliases}".Contains(word, StringComparison.OrdinalIgnoreCase));
}

internal enum Arrange { Brand, Short, Group, Compact }
internal sealed class FilterBoard
{
    public int[] Slots { get; private set; } = Filters.Defaults();
    public int Active { get; private set; }
    public bool AsList { get; set; }
    public bool Insert { get; set; }
    public int Count => Slots.Count(i => i >= 0);
    public int Duplicates => Count - Slots.Where(i => i >= 0).Distinct().Count();
    private int version;
    public int Format => version == 6 ? 6 : version == 5 || Slots.Skip(12).Any(i => i >= 0) ? 5 : 4;
    public Dictionary<string, byte[]> Settings { get; private set; } = new();
    private sealed record Snapshot(int[] Slots, int Active, int Version, Dictionary<string, byte[]> Settings);
    private readonly List<Snapshot> history = [];
    private void Remember()
    {
        // Slots and extensions are replaced on edit. Keep a separate map for later placements.
        history.Add(new(Slots, Active, version, new(Settings)));
        if (history.Count > 40) history.RemoveAt(0);
    }
    public void Load(int[] slots, int active, int format, Dictionary<string, byte[]>? settings = null)
    {
        Set(slots, active, true);
        version = format;
        Settings = settings?.ToDictionary(p => p.Key, p => p.Value.ToArray()) ?? new();
    }
    public void EditExtension(string id, byte[] value)
    {
        Filters.ValidateExtension(value);
        if (Settings.TryGetValue(id, out var old) && old.SequenceEqual(value)) return;
        Remember();
        Settings[id] = value.ToArray();
        version = 6;
    }
    public bool CanUndo => history.Count > 0;
    public void Select(int at)
    {
        if ((uint)at >= 24) throw new ArgumentOutOfRangeException(nameof(at));
        Active = at;
    }
    public void Set(int[] next, int at = 0, bool restore = false)
    {
        if (next.Length != 24 || next.Any(i => i < -1 || i >= Filters.Items.Length) || (uint)at >= 24)
            throw new InvalidDataException(Lang.Get("FilterBoard.Set.1"));
        if (restore) history.Clear();
        else if (!Slots.SequenceEqual(next)) Remember();
        Slots = next.ToArray();
        Active = at;
    }
    public void Undo()
    {
        if (!CanUndo) return;
        (Slots, Active, version, Settings) = history[^1];
        history.RemoveAt(history.Count - 1);
    }
    public void Place(int id, int dest)
    {
        var next = Slots.ToArray();
        int from = next[dest] == id ? dest : Array.IndexOf(next, id);
        for (int i = 0; i < 24; i++) if (next[i] == id) next[i] = -1;
        if (from >= 0 && from != dest) next[from] = Slots[dest];
        next[dest] = id;
        Set(next, dest);
        if (from < 0 && Filters.Items[id].V6 != null)
        {
            Settings.TryAdd(Filters.Keys[id], Filters.Pt());
            version = 6;
        }
    }
    public void Move(int from, int dest)
    {
        if (Slots[from] < 0 || from == dest) return;
        var next = Slots.ToArray();
        if (Insert)
        {
            if (from < dest) Array.Copy(next, from + 1, next, from, dest - from);
            else Array.Copy(next, dest, next, dest + 1, from - dest);
            next[dest] = Slots[from];
        }
        else (next[from], next[dest]) = (next[dest], next[from]);
        Set(next, dest);
    }
    public void Clear()
    {
        var next = Slots.ToArray(); next[Active] = -1;
        Set(next, Active);
    }
    public void Dedupe()
    {
        var seen = new HashSet<int>();
        Set(Slots.Select(i => seen.Add(i) ? i : -1).ToArray(), Active);
    }
    private static readonly CompareInfo Chinese = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
    private static readonly IComparer<string> ByName = Comparer<string>.Create((a, b) =>
        Chinese.Compare(Regex.Replace(a, @"\d+", m => m.Value.PadLeft(8, '0')),
                        Regex.Replace(b, @"\d+", m => m.Value.PadLeft(8, '0')), CompareOptions.IgnoreCase));
    public void Sort(Arrange method)
    {
        var ids = Enumerable.Range(0, 24).Where(i => Slots[i] >= 0);
        Preset Get(int i) => Filters.Items[Slots[i]];
        var order = (method switch
        {
            Arrange.Brand => ids.OrderBy(i => Get(i).Brand, ByName).ThenBy(i => Get(i).SortTitle, ByName),
            Arrange.Short => ids.OrderBy(i => Get(i).Short, ByName).ThenBy(i => Get(i).Name, ByName),
            Arrange.Group => ids.OrderBy(i => Get(i).Group, ByName).ThenBy(i => Get(i).Short, ByName).ThenBy(i => Get(i).Name, ByName),
            _ => ids
        }).ToList();
        int at = order.IndexOf(Active);
        Set(order.Select(i => Slots[i]).Concat(Enumerable.Repeat(-1, 24 - order.Count)).ToArray(), at < 0 ? Math.Min(order.Count, 23) : at);
    }
}
