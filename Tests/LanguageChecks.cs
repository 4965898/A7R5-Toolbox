using A7R5Toolbox;
using System.Text.RegularExpressions;

internal static class LanguageChecks
{
    internal static void Run(Action<bool, string> check)
    {
        string folder = Directory.CreateTempSubdirectory("toolbox-i18n-").FullName;
        try
        {
            string file = Path.Combine(folder, "ui-language.txt");
            string first = Path.Combine(folder, "first-install.json");
            var simplified = Lang.Read(Lang.Hans);
            var presets = Filters.Items.Select(p => (p.Short, p.Brand, p.Title)).ToArray();
            var original = Filters.Pack(Filters.Defaults());
            static string Slots()
            {
                var board = new FilterBoard();
                board.Sort(Arrange.Brand);
                return string.Join(",", board.Slots);
            }
            string sorted = Slots();
            check(new[]{"zh", "zh-CN", "zh-SG", "zh-Hans-HK"}.All(t => Lang.Resolve("auto", t) == Lang.Hans)
                && new[]{"zh-TW","zh-HK", "zh_MO", "zh-Hant", "zh-Hant-US"}.All(t => Lang.Resolve("auto", t) == Lang.Hant)
                && new[]{"en-US", "ja-JP", "de", ""}.All(t => Lang.Resolve("auto", t) == Lang.English), "系统语言与脚本回退");
            Lang.Initialize(folder, "zh-CN");
            check(!File.Exists(file) && !File.Exists(first) && Lang.Preference == Lang.Auto, "首次读取不创建任何偏好");
            static string Symbols(string s) => string.Join(",", Regex.Matches(s, @"\{\d+(?:[^}]*)\}").Select(m => m.Value).Order());
            foreach (string tag in Lang.Languages)
            {
                var table = Lang.Read(tag);
                check(table.Count == simplified.Count && simplified.All(kv =>
                    table.TryGetValue(kv.Key, out var value) && !string.IsNullOrWhiteSpace(value)
                    && Symbols(value) == Symbols(kv.Value)), $"{tag} 语言资源键及占位符一致，共 {table.Count} 条");
                string previous = Lang.Active;
                check(Lang.Save(tag) && Lang.Active == previous && Lang.Preference == tag, tag+" 保存不改变当前会话");
                Lang.Initialize(folder, tag == Lang.Hans ? "en" : "zh-CN");
                check(Lang.Active == tag && table.All(kv => Lang.Get(kv.Key) == kv.Value)
                    && Lang.Message("未知原始信息 · 0x10") == "未知原始信息 · 0x10"
                    && Lang.Message("4.48 规则摘要不符") == table[simplified.Single(x => x.Value=="4.48 规则摘要不符").Key],
                    tag+" 手动语言及原始诊断回退");
                void Refused(string message, string key)
                {
                    var error = ConnectionEvidence.Inspect(null, "incomplete", _ => throw new Exception(), message);
                    check(!error.Ready && !error.Guide && error.Status == table[key] &&
                          error.Evidence.EndsWith(table["ConnectionEvidence.Inspect.1"], StringComparison.Ordinal) &&
                          !error.Evidence.Contains("PRIVATE"), tag + " 预检停止 " + key);
                }
                Refused("仅支持A7R5（ILCE-7RM5），当前报告为：'USB 大容量存储设备'", "Connection.Generic");
                Refused("仅支持A7R5（ILCE-7RM5），当前报告为：'USB Mass Storage Device'", "Connection.Generic");
                Refused("仅支持A7R5（ILCE-7RM5），当前报告为：'ILCE-7M4'", "ConnectionEvidence.Inspect.6");
                Refused("请只连接一台Sony相机", "Connection.Multiple");
                Refused("当前USB模式未适配，请在相机上选择MSC", "Connection.Mode");
                Refused("USB端口信息不完整", "Connection.Port");
                Refused("[WinError 5] Access is denied PRIVATE", "Connection.Access");
                Refused("libusb 后端不可用", "Connection.Runtime");
                Refused("另一次首次准备尚无最终回执", "InstallPage.InstallPage.45");
                Refused(@"C:\Users\PRIVATE\unknown", "ConnectionEvidence.Inspect.2");
                Refused("", "ConnectionEvidence.Inspect.2");
                Refused("请只连接一台" + new string('x', 1024), "ConnectionEvidence.Inspect.2");
                foreach (var pair in table)
                    if (Symbols(pair.Value).Length != 0) _ = Lang.F(pair.Key, 1,2,3,4,5,6,7,8,9,10);
                const string path = @"C:\Demo {0}\样片。A & B\out";
                check(Lang.Message($"两包已验收并保存在 {path}，本地记录写入失败") == Lang.F("Engine.19", path)
                    && Lang.Message("内部文件不匹配 " + path) == Lang.F("Engine.108", path)
                    && Lang.Message("成员重建失败 " + path) == Lang.F("Engine.110", path)
                    && Lang.Message("4.48 成员重建失败 " + path) == Lang.F("Engine.89", path)
                    && Lang.Message("两包已验收并保存在 " + path) == "两包已验收并保存在 " + path,
                    tag+" 动态提示保留完整路径、标点和花括号，缺少后缀时保留原文");
                string diagnostic = "备份已核对，USB 恢复未确认，未进入写入。请保留连接、供电和备份。请查看任务 backup/result.json 的 preimage_error。";
                string gap = tag == Lang.English ? " " : "";
                check(Lang.Message(diagnostic + path) == Lang.Get("Backend.32") + gap + Lang.Get("Backend.33") + gap + path,
                    tag+" 多句提示按完整段落翻译，保留追加的原始诊断");
                check(Lang.Message(simplified["Backend.26"] + "原因：" + path) ==
                    table["Backend.26"] + gap + table["Backend.35"] + path, tag+" 已知原因标签与原始详情分开显示");
                string main = Lang.F("HistoryPage.Record.5", Lang.Get("Builder.14"), "4.48");
                string rescue = Lang.F("HistoryPage.Record.5", Lang.Get("Builder.16"), "4.50");
                check(tag == Lang.English ? main == "Record Main 4.48" && rescue == "Record Rescue 4.50"
                    : main.EndsWith("功能包 4.48", StringComparison.Ordinal) && rescue.EndsWith("包 4.50", StringComparison.Ordinal),
                    tag+" 登记标题保留用途、版本和词间空格");
                check(presets.SequenceEqual(Filters.Items.Select(p => (p.Short, p.Brand, p.SortTitle)))
                    && sorted == Slots() && Filters.Pack(Filters.Defaults()).SequenceEqual(original),
                    tag+" 品牌、排序与滤镜导出一致");
                var report = Lang.Message("首次准备及读回完成。USB 恢复尚未确认。请确认机身已恢复正常菜单。");
                check(report == string.Join(tag == Lang.English ? " " : "",
                    Lang.Get("Backend.4"), Lang.Get("Backend.17"), Lang.Get("Backend.6"))
                    && Lang.Message("备份尚未开始。TEST-0x1234").EndsWith("TEST-0x1234", StringComparison.Ordinal),
                    tag+" 组合提示保留未确认状态和原始诊断");
                if (tag == Lang.English)
                {
                    var pending = Filters.Items.SelectMany(p => new[] { p.Title, p.Category, p.Hint, Lang.Message(p.Brand) })
                        .Where(s => Regex.IsMatch(s, @"[\u3400-\u9fff]")).Distinct().ToArray();
                    check(pending.Length == 0, "英文滤镜名称、分类、提示、品牌 " + string.Join(", ",pending));
                    check(table.Where(p => !p.Key.StartsWith("Language.", StringComparison.Ordinal))
                        .All(p => !Regex.IsMatch(p.Value, @"[\u3400-\u9fff]")), "英文资源仅语言菜单保留中文");
                }
                bool routes = true;
                foreach (var (value, expected) in new[]{("completed", 1), ("not-done",0), ("unsure",0), ("skipped",7)})
                {
                    var choice = new FirstInstallPreference(folder);
                    routes &= choice.Answer(value) == expected && choice.StartupTab == expected && choice.Read()?.Guidance == value;
                    var before = File.ReadAllBytes(first);
                    routes &= Lang.Save(Lang.Auto) && Lang.Save(tag) && File.ReadAllBytes(first).SequenceEqual(before);
                }
                check(routes, tag+" 四项首次引导和语言偏好互不覆盖");
            }
            check(Lang.Save(Lang.Auto) && !Lang.Save("invalid"), "恢复自动并拒绝未知语言");
            File.WriteAllText(file, "invalid");
            Lang.Initialize(folder, "zh-TW");
            check(Lang.Active == Lang.Hant && Lang.Preference == Lang.Auto, "损坏偏好回退系统语言");
            File.Delete(file);
            Directory.CreateDirectory(file);
            check(!Lang.Save("en") && Lang.Preference == Lang.Auto && !Directory.EnumerateFiles(folder,"*.tmp").Any(), "保存失败保留选择并清理临时文件");
            Directory.Delete(file);
            Lang.Initialize(folder, "zh-CN");
        }
        finally { Directory.Delete(folder, true); }
    }
}
