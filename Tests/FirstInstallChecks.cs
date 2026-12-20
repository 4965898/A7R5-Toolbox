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
                check(!before.Asked && before.Read() == null && before.NeedsChoice, "首次打开尚未回答 " + answer);
                int page = before.Answer(answer);
                string expected = answer == true ? FirstInstallPreference.Completed : answer == false ? FirstInstallPreference.NotDone : FirstInstallPreference.Unsure;
                check(page == (answer == true ? FirstInstallPreference.BuilderTab : FirstInstallPreference.InstallTab), "按准备状态首次跳转 " + answer);
                var again = new FirstInstallPreference(folder);
                check(again.Asked && again.Read()?.Schema == 2 && again.Read()?.Partition1Prepared == answer
                      && again.Read()?.Guidance == expected && !again.NeedsChoice && again.StartupTab == page,
                    "重开后记住选择并进入对应页面 " + answer);
                bool next = answer != true;
                int changed = again.Answer(next);
                check(changed == (next ? FirstInstallPreference.BuilderTab : FirstInstallPreference.InstallTab)
                      && again.Read()?.Partition1Prepared == next, "可手动更正首次准备状态 " + answer);
                File.WriteAllText(Path.Combine(folder, "first-install.json"), "broken");
                check(again.Asked && again.Read() == null && again.NeedsChoice, "异常本地记录重新询问 " + answer);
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

        foreach (var (guidance, page) in new[]
                 {
                     (FirstInstallPreference.Completed, FirstInstallPreference.BuilderTab),
                     (FirstInstallPreference.NotDone, FirstInstallPreference.InstallTab),
                     (FirstInstallPreference.Unsure, FirstInstallPreference.InstallTab),
                     (FirstInstallPreference.Skipped, FirstInstallPreference.HomeTab)
                 })
        {
            string folder = Path.Combine(Path.GetTempPath(), "A7R5-guide-" + Guid.NewGuid().ToString("N"));
            try
            {
                var preference = new FirstInstallPreference(folder);
                check(preference.Answer(guidance) == page && preference.Read()?.Guidance == guidance
                      && !preference.NeedsChoice && preference.StartupTab == page, "四选一引导跳转 " + guidance);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        foreach (bool? legacy in new bool?[] { true, false, null })
        {
            string folder = Path.Combine(Path.GetTempPath(), "A7R5-legacy-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "first-install.json"),
                    System.Text.Json.JsonSerializer.Serialize(new { Schema = 1, Partition1Prepared = legacy }));
                var preference = new FirstInstallPreference(folder);
                check(preference.Read()?.Partition1Prepared == legacy, "读取 0.8.x 首启记录 " + legacy);
                check(legacy == true ? !preference.NeedsChoice && preference.StartupTab == FirstInstallPreference.BuilderTab
                                     : preference.NeedsChoice, "旧版已完成直接进生成页，未完成/不确定重新选择 " + legacy);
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
