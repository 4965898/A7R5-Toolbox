using System.Text.Json;

namespace A7R5Toolbox;

internal sealed record FirstInstallChoice(int Schema, bool? Partition1Prepared, string? Guidance = null);

internal sealed class FirstInstallPreference(string folder)
{
    public const int InstallTab = 0, BuilderTab = 1, FiltersTab = 2, HomeTab = 7;
    public const string Completed = "completed", NotDone = "not-done", Unsure = "unsure", Skipped = "skipped";
    private readonly string path = Path.Combine(folder, "first-install.json");
    public bool Saved { get; private set; }
    public string? SaveError { get; private set; }
    public bool Asked => File.Exists(path);

    /// <summary>
    /// True when this launch should ask the one-time first-install question.
    /// A 0.8.x preference that explicitly said completed is honoured directly;
    /// missing, uncertain, old "not done", and broken records get the new choice.
    /// </summary>
    public bool NeedsChoice
    {
        get
        {
            var choice = Read();
            if (choice == null) return true;
            if (choice.Schema == 2 && IsGuidance(choice.Guidance)) return false;
            return !(choice.Schema == 1 && choice.Partition1Prepared == true);
        }
    }

    public int StartupTab
    {
        get
        {
            var choice = Read();
            if (choice == null) return InstallTab;
            if (choice.Schema == 2)
                return choice.Guidance == Completed ? BuilderTab : choice.Guidance == Skipped ? HomeTab : InstallTab;
            return choice.Partition1Prepared == true ? BuilderTab : InstallTab;
        }
    }

    public FirstInstallChoice? Read()
    {
        if (!Asked) return null;
        try
        {
            var result = JsonSerializer.Deserialize<FirstInstallChoice>(File.ReadAllText(path));
            if (result?.Schema == 1) return result;
            if (result?.Schema == 2 && IsGuidance(result.Guidance)) return result;
            return null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    public int Answer(bool? prepared) => Save(prepared, prepared switch
    {
        true => Completed,
        false => NotDone,
        _ => Unsure
    });

    public int Answer(string guidance)
    {
        if (!IsGuidance(guidance)) throw new ArgumentOutOfRangeException(nameof(guidance));
        return Save(guidance switch { Completed => true, NotDone => false, _ => null }, guidance);
    }

    private static bool IsGuidance(string? value) => value is Completed or NotDone or Unsure or Skipped;

    private int Save(bool? prepared, string guidance)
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
                File.WriteAllText(path, JsonSerializer.Serialize(new FirstInstallChoice(2, prepared, guidance)));
                Saved = true; SaveError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SaveError = ex.Message;
                if (attempt < 4) Thread.Sleep(150);
            }
        }
        return guidance switch { Completed => BuilderTab, Skipped => HomeTab, _ => InstallTab };
    }
}
