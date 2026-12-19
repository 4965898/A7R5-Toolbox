using A7R5Toolbox;

internal static class FirstInstallChecks
{
    public static void Run(Action<bool, string> check)
    {
        foreach (bool? answer in new bool?[] { true, false, null })
        {
            string folder = Path.Combine(Path.GetTempPath(), "A7R5-start-" + Guid.NewGuid().ToString("N"));
            try
            {
                var before = new FirstInstallPreference(folder);
                check(!before.Asked && before.Read() == null && before.StartupTab == FirstInstallPreference.InstallTab, "首次打开尚未回答 " + answer);
                int page = before.Answer(answer);
                check(page == (answer == true ? FirstInstallPreference.BuilderTab : FirstInstallPreference.InstallTab), "按准备状态首次跳转 " + answer);
                var again = new FirstInstallPreference(folder);
                check(again.Asked && again.Read()?.Partition1Prepared == answer && again.StartupTab == FirstInstallPreference.BuilderTab,
                    "重开后记住选择并进入生成固件 " + answer);
                again.Answer(answer != true);
                check(again.Read()?.Partition1Prepared == (answer != true), "可手动更正首次准备状态 " + answer);
                File.WriteAllText(Path.Combine(folder, "first-install.json"), "broken");
                check(again.Asked && again.Read() == null && again.StartupTab == FirstInstallPreference.BuilderTab, "异常本地记录不反复提问 " + answer);
                again.Answer(true);
                File.SetAttributes(Path.Combine(folder, "first-install.json"), FileAttributes.ReadOnly);
                var readOnly = new FirstInstallPreference(folder);
                check(readOnly.Answer(false) == FirstInstallPreference.InstallTab && readOnly.Saved
                      && readOnly.Read()?.Partition1Prepared == false, "只读旧偏好可修复并保存 " + answer);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
        string blocked = Path.Combine(Path.GetTempPath(), "A7R5-start-blocked-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(blocked, "first-install.json"));
            var preference = new FirstInstallPreference(blocked);
            check(preference.Answer(true) == FirstInstallPreference.BuilderTab && !preference.Saved,
                "偏好写入失败仍可继续");
        }
        finally
        {
            if (Directory.Exists(blocked)) Directory.Delete(blocked, true);
        }
    }
}
