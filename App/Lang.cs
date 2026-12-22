using System.Globalization;
using System.Text.Json;

namespace A7R5Toolbox;

/// <summary>One display language per session. Stored separately from camera and first-run data.</summary>
internal static class Lang
{
    internal const string Auto = "auto", Hans = "zh-Hans", Hant = "zh-Hant", English = "en";
    internal static readonly string[] Languages = [Hans, Hant, English];
    private static readonly IReadOnlyDictionary<string, string> Source = Read(Hans);
    private static readonly Dictionary<string, string> SourceKeys =
        Source.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
    // Only these core messages contain a single dynamic filename or member.
    private static readonly (string Key, string Prefix, string Suffix)[] CoreMessages =
        new[] { "Engine.19", "Engine.89", "Engine.108", "Engine.110" }.Select(key =>
        {
            var parts = Source[key].Split("{0}", StringSplitOptions.None);
            return (key, parts[0], parts[1]);
        }).ToArray();

    // Some known messages contain several sentences. Match the longest complete text first.
    private static readonly string[] BackendMessages = Source
        .Where(p => p.Key.StartsWith("Backend.", StringComparison.Ordinal) && p.Value.EndsWith('。'))
        .Select(p => p.Value).OrderByDescending(text => text.Length).ToArray();
    private static IReadOnlyDictionary<string, string> current = Source;
    private static string path = "";
    internal static string Active { get; private set; } = Hans;
    internal static string Preference { get; private set; } = Auto;

    internal static IReadOnlyDictionary<string, string> Read(string tag)
    {
        using var stream = typeof(Lang).Assembly.GetManifestResourceStream($"Toolbox.{tag}.json")
            ?? throw new InvalidDataException(tag);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidDataException(tag);
    }

    internal static string Resolve(string preference, string system)
    {
        if (Languages.Contains(preference)) return preference;
        var parts = system.Replace('_', '-').ToLowerInvariant().Split('-');
        if (parts[0] != "zh") return English;
        if (parts.Contains("hans")) return Hans;
        return parts.Any(x => x is "hant" or "tw" or "hk" or "mo" or "cht") ? Hant : Hans;
    }

    internal static void Initialize(string folder, string system)
    {
        path = Path.Combine(folder, "ui-language.txt");
        Preference = Auto;
        try
        {
            var tag = File.ReadAllText(path).Trim();
            if (Languages.Contains(tag)) Preference = tag;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Active = Resolve(Preference, system);
        current = Source;
        if (Active == Hans) return;
        try { current = Read(Active); }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException) { Active = Hans; }
    }

    internal static bool Save(string tag)
    {
        if (tag != Auto && !Languages.Contains(tag)) return false;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, tag);
            File.Move(temp, path, true);
            Preference = tag;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    internal static string Original(string key) => Source[key];

    internal static string Get(string key) =>
        current.TryGetValue(key, out var value) ? value : Source.GetValueOrDefault(key, key);

    internal static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    // Only for known display labels and diagnostics produced outside the UI.
    // Never translate filenames, user input, receipt fields used for decisions, or protocol values.
    internal static string Message(string value)
    {
        if (Active == Hans) return value;
        if (SourceKeys.TryGetValue(value, out var key)) return Get(key);
        foreach (var (id, prefix, suffix) in CoreMessages)
        {
            if (value.Length > prefix.Length + suffix.Length &&
                value.StartsWith(prefix, StringComparison.Ordinal) && value.EndsWith(suffix, StringComparison.Ordinal))
                return F(id, value[prefix.Length..^suffix.Length]);
        }

        if (!value.Contains('。')) return value;
        var result = new System.Text.StringBuilder();
        while (value.Length != 0)
        {
            var known = BackendMessages.FirstOrDefault(text => value.StartsWith(text, StringComparison.Ordinal));
            if (result.Length != 0 && Active == English) result.Append(' ');
            if (known == null)
            {
                // A translated failure may be followed by a reason label and raw detail.
                if (result.Length != 0 && value.StartsWith(Source["Backend.35"], StringComparison.Ordinal))
                {
                    result.Append(Get("Backend.35"));
                    value = value[Source["Backend.35"].Length..];
                }
                result.Append(value); // Preserve the complete unknown diagnostic, including paths.
                break;
            }
            result.Append(Get(SourceKeys[known]));
            value = value[known.Length..];
        }
        return result.ToString();
    }

    internal static IEnumerable<string> MarkupKeys => Source.Keys.Where(k => k.StartsWith("Builder.", StringComparison.Ordinal));
}
