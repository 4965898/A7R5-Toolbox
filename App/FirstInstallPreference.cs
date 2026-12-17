using System.Text.Json;

namespace A7R5Toolbox;

internal sealed record FirstInstallChoice(int Schema, bool? Partition1Prepared);

internal sealed class FirstInstallPreference(string folder)
{
    public const int InstallTab = 0, BuilderTab = 1, FiltersTab = 2;
    private readonly string path = Path.Combine(folder, "first-install.json");
    public bool Asked => File.Exists(path);
    public int StartupTab => Asked ? BuilderTab : InstallTab;

    public FirstInstallChoice? Read()
    {
        if (!Asked) return null;
        try
        {
            var result = JsonSerializer.Deserialize<FirstInstallChoice>(File.ReadAllText(path));
            return result?.Schema == 1 ? result : null;
        }
        catch (JsonException) { return null; }
    }

    public int Answer(bool? prepared)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, JsonSerializer.Serialize(new FirstInstallChoice(1, prepared)));
        return prepared == true ? BuilderTab : InstallTab;
    }
}
