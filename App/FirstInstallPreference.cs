using System.Text.Json;

namespace A7R5Toolbox;

internal sealed record FirstInstallChoice(int Schema, bool? Partition1Prepared);

internal sealed class FirstInstallPreference(string folder)
{
    public const int InstallTab = 0, BuilderTab = 1, FiltersTab = 2;
    private readonly string path = Path.Combine(folder, "first-install.json");
    public bool Saved { get; private set; }
    public string? SaveError { get; private set; }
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
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    public int Answer(bool? prepared)
    {
        // The first-launch answer is only a local preference. A transient
        // sharing/ACL error (for example from two old Toolbox instances or a
        // read-only leftover) must not make the firmware page unusable.
        for (int attempt = 0; attempt < 5 && !Saved; attempt++)
        {
            try
            {
                Directory.CreateDirectory(folder);
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, FileAttributes.Normal);
                File.WriteAllText(path, JsonSerializer.Serialize(new FirstInstallChoice(1, prepared)));
                Saved = true; SaveError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SaveError = ex.Message;
                if (attempt < 4) Thread.Sleep(150);
            }
        }
        return prepared == true ? BuilderTab : InstallTab;
    }
}
