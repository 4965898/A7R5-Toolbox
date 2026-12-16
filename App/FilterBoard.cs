using System.Globalization;
using System.Text.RegularExpressions;

namespace A7R5Toolbox;

internal sealed partial record Preset
{
    public static readonly string[] Brands = ["富士", "柯达", "徕卡", "尼康", "佳能", "理光", "哈苏"];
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
        "Fuji Negative" => "胶片负片",
        "Fuji Positive" => "胶片正片",
        "富士数码" => "数码模拟",
        "HNCS" => "本地拟合",
        "Kodachrome" => "Kodachrome 系列",
        _ => Group
    };
    public string Title
    {
        get
        {
            if (Group == "HNCS") return "HNCS · " + Name.Split(" / ")[^1];
            if (Group == "随包精选")
            {
                var title = Name.Split('·')[0][2..].Trim();
                if (Short == "NRTP") return "丰富色调人像";
                return title == "GR" ? "GR " + Short[2..] : title;
            }
            var result = Regex.Replace(Name, @"^(Elite )?(Canon|Nikon|Ricoh|Leica|Kodak|Fuji|LL)\s+|^理光", "", RegexOptions.IgnoreCase);
            return Regex.Replace(result, @"(Portra|Ektachrome|Provia|Velvia|Superia|Gold|Ektar|Pro)(?=\d)", "$1 ", RegexOptions.IgnoreCase)
                .Replace("(linear)", "（线性）").Trim();
        }
    }
    public string Hint => Group switch
    {
        "随包精选" => Name.Split('·')[^1].Trim(),
        "HNCS" => Short == "HNCS-C" ? "保留中灰亮度" : "中间调更深",
        _ => Title.ToLowerInvariant() switch
        {
            "portrait" => "人像",
            "portrait snapshot" => "人像抓拍",
            "portrait studio" => "影棚人像",
            "rich tone portrait" => "丰富色调人像",
            "landscape" => "风光",
            "neutral" => "中性",
            "standard" => "标准",
            "faithful" => "忠实",
            "fine detail" => "精细细节",
            "nostalgia" => "怀旧",
            "bleach bypass" => "漂白旁路",
            "flat" => "平淡",
            "vivid" => "鲜明",
            "dream" => "梦幻",
            "twilight" => "暮色",
            "autumn hues" => "秋色",
            "bleached" => "漂白",
            "denim" => "丹宁",
            "chrome" => "铬色",
            "teal" => "青色",
            "nostalgic neg." => "怀旧负片",
            "classic neg." => "经典负片",
            _ => Category
        }
    };
    public string Description => string.Join(" · ", new[] { Brand, Title, Hint, Category, Short }.Distinct());
    public bool Matches(string[] words) => words.Length == 0 || words.All(word =>
        $"{Description} {Group} {Name} {Aliases}".Contains(word, StringComparison.OrdinalIgnoreCase));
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
    private readonly List<(int[], int)> history = [];
    public bool CanUndo => history.Count > 0;
    public void Select(int at)
    {
        if ((uint)at >= 24) throw new ArgumentOutOfRangeException(nameof(at));
        Active = at;
    }
    public void Set(int[] next, int at = 0, bool restore = false)
    {
        if (next.Length != 24 || next.Any(i => i < -1 || i >= Filters.Items.Length) || (uint)at >= 24)
            throw new InvalidDataException("无效的滤镜编排。");
        if (restore) history.Clear();
        else if (!Slots.SequenceEqual(next))
        {
            history.Add((Slots, Active));
            if (history.Count > 40) history.RemoveAt(0);
        }
        Slots = next.ToArray();
        Active = at;
    }
    public void Undo()
    {
        if (!CanUndo) return;
        (Slots, Active) = history[^1]; history.RemoveAt(history.Count - 1);
    }
    public void Place(int id, int dest)
    {
        var next = Slots.ToArray();
        int from = next[dest] == id ? dest : Array.IndexOf(next, id);
        for (int i = 0; i < 24; i++) if (next[i] == id) next[i] = -1;
        if (from >= 0 && from != dest) next[from] = Slots[dest];
        next[dest] = id;
        Set(next, dest);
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
            Arrange.Brand => ids.OrderBy(i => Get(i).Brand, ByName).ThenBy(i => Get(i).Title, ByName),
            Arrange.Short => ids.OrderBy(i => Get(i).Short, ByName).ThenBy(i => Get(i).Name, ByName),
            Arrange.Group => ids.OrderBy(i => Get(i).Group, ByName).ThenBy(i => Get(i).Short, ByName).ThenBy(i => Get(i).Name, ByName),
            _ => ids
        }).ToList();
        int at = order.IndexOf(Active);
        Set(order.Select(i => Slots[i]).Concat(Enumerable.Repeat(-1, 24 - order.Count)).ToArray(), at < 0 ? Math.Min(order.Count, 23) : at);
    }
}
