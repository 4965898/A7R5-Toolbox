using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private int Selection => (AutoSwitch.IsOn ? 1 : 0) | (AspectSwitch.IsOn ? 2 : 0)
        | (LooksSwitch.IsOn ? 4 : 0) | (LensSwitch.IsOn ? 8 : 0);
    private static string FeatureLabel(int mask)
    {
        string[] names = ["Auto", "画幅", "滤镜", "A 口对焦"];
        return mask == 0 ? "仅保留公共改动" : string.Join("、", names.Where((_, i) => (mask & (1 << i)) != 0));
    }
    private static string ContentLabel(string baseline) =>
        baseline.StartsWith("4.44-M") && int.TryParse(baseline[6..], out int mask)
            ? "自选 · " + FeatureLabel(mask) + "（未上机）"
            : baseline == "4.44" ? "4.44 · 全部功能" : "4.38 · 备用";
    private void FeatureChange(object s, RoutedEventArgs e)
    {
        if (ready) Refresh();
    }
    private void SetAll(object s, RoutedEventArgs e) => AutoSwitch.IsOn = AspectSwitch.IsOn = LooksSwitch.IsOn = LensSwitch.IsOn = true;
    private void UpdateFeatures()
    {
        int mask = Selection;
        int n = System.Numerics.BitOperations.PopCount((uint)mask);
        MainHint.Text = n == 4 ? "全部功能" : $"自选 {n} 项";
        FeatureSummary.Text = n == 4 ? "4.44 完整方案   ·   已有实机反馈" : $"自选 {n} / 4 项   ·   仅离线验证";
        FeatureNotice.Text = n == 4 ? "滤镜文件可在「滤镜库」单独导出。切换配方无需重新生成固件。" :
            (n == 0 ? "全关仍保留公共修改，不是索尼原厂固件。" : "本组合尚未实机验证。") + "仅供研究，请勿直接安装。";
    }
    private async Task RecoveryPage()
    {
        Header("恢复引导", "先看屏幕与存取灯。这里仅检查电脑上的文件，不会连接或重启相机。");
        var status = new ComboBox
        {
            ItemsSource = new[] { "还在闪灯，或不确定更新是否结束", "能进入菜单或已恢复取景", "已确认更新结束，仍然黑屏", "异常闪灯、报错或反复重启" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var steps = Stack();
        Other.Children.Add(Card(TitleText("相机现在是什么状态？"), status, steps));
        var docs = new HyperlinkButton { Content = "查看索尼 A7R V 升级说明  ↗", NavigateUri = new Uri(Firmware.R5.Official), Padding = new Thickness(0, 4, 0, 4) };
        var picker = new ComboBox { ItemsSource = profiles.Keys.ToArray(), SelectedItem = active ?? profiles.Keys.FirstOrDefault(), MinWidth = 185 };
        var list = Stack();
        async Task Find()
        {
            list.Children.Clear();
            if (picker.SelectedItem is not string name) return;
            var snapshot = await core.Call(["history", "--camera=" + name]);
            var current = snapshot.GetProperty("camera").TextOf("current");
            list.Children.Add(Note($"本地登记 {current}。请以机身实际版本为准，黑屏时无法从记录推断当前版本。"));
            var packages = snapshot.GetProperty("packages").EnumerateArray().ToArray();
            var rows = packages
                .Where(p => p.TextOf("role") == "rescue" && p.TextOf("status") != "unchanged" && string.CompareOrdinal(p.TextOf("version"), current) > 0)
                .Reverse().ToArray();
            if (rows.Length == 0) list.Children.Add(Note("没有高于登记版本的备用包。如果文件已移到别处，可在「校验固件」中手动选择。"));
            foreach (var item in rows)
            {
                string v = item.TextOf("version"), dir = item.TextOf("folder");
                var line = Row(TitleText("恢复包 " + v), Note("4.38 内容  ·  " + item.TextOf("batch")[..8]));
                var main = packages.FirstOrDefault(p => p.TextOf("batch") == item.TextOf("batch") && p.TextOf("role") == "main");
                var details = Stack(line);
                if (main.ValueKind == JsonValueKind.Object)
                    details.Children.Add(Note($"同批功能包 {main.TextOf("version")}    ·    {ContentLabel(main.TextOf("baseline"))}"));
                else
                    details.Children.Add(Note("记录中未找到同批功能包。请先核实来源。"));
                var result = Stack();
                var check = ActionButton("检查备用文件", async () =>
                {
                    result.Children.Clear();
                    string? path = dir.Length == 0 ? await SelectFile(".dat") : Path.Combine(dir, "rescue_" + v, "BODYDATA.DAT");
                    if (path == null) return;
                    LocalFolder(Path.GetDirectoryName(path)!);
                    if (!File.Exists(path)) throw new IOException("文件已移走。请使用「校验固件」手动选择恢复包。");
                    var verified = await core.Call(["verify", path, "--role", "rescue", "--version", v]);
                    if (verified.TextOf("sha256") != item.TextOf("sha256"))
                        throw new InvalidDataException("文件与该机身的本地记录不符。");
                    result.Children.Add(Note("备用包签名、版本和本地摘要一致。此结果仅说明文件完整。"));
                    result.Children.Add(ActionButton("打开所在文件夹", () => OpenFolder(Path.GetDirectoryName(path)!)));
                });
                line.Children.Add(check);
                details.Children.Add(result);
                list.Children.Add(details);
            }
        }
        picker.SelectionChanged += async (_, _) => { if (!busy) await Guard(Find); };
        var backup = Card(TitleText("查找配套恢复包"), Note("备用包基于 4.38，使用研究签名。只适用于兼容的更新环境，不能当作原厂降级包。"),
            profiles.Count > 0 ? picker : Note("暂无机身记录。可以去「本地记录」导入已有记录，或直接在「校验固件」中检查文件。"), list);
        Other.Children.Add(backup);
        Other.Children.Add(Card(TitleText("仍不确定时"), Note("保留生成目录、机身专属备份和更新记录。记下最后一屏、灯的节奏与时间。不要使用别人的分区镜像。"), docs));
        void Describe()
        {
            steps.Children.Clear();
            backup.Visibility = Show(status.SelectedIndex is 1 or 2 or 3);
            string[] lines = status.SelectedIndex switch
            {
                1 => ["先到 MENU → 设置 → 设置选项 → 版本，核对机身版本。", "如果能正常取景、拍摄和重启，无需再装恢复包。请在「本地记录」登记实际版本。"],
                2 => ["灯灭和黑屏本身不能证明更新结束。若没有完成提示或其他依据，先回到第一项。", "仅在已确认更新结束时，轻触快门一次尝试唤醒。项目的 4.37 曾这样恢复取景。", "仍无响应时，普通菜单更新可能不可用。可以先核对下方备用包。RP2040 辅助恢复需要另行诊断、匹配本机备份。此处不会发送命令或写入分区。"],
                3 => ["请记录报错、灯的节奏与已过时间，停止反复试装。若需准备备用文件，请到「校验固件」选择恢复包。", "如果仍有写入迹象，保持供电和卡位。参考对应型号的索尼说明，必要时联系支持。"],
                _ => ["保持供电，勿拨动开关、拔电池或取卡。", "升级时黑屏并按单闪、三闪、五闪重复，可能属于正常进度。请等待重启和完成提示。", "灯灭也可能只是显示器休眠。未确认更新结束前，请勿尝试强制重启。"]
            };
            foreach (var line in lines) steps.Children.Add(Note(line));
        }
#if DEBUG
        if (PreviewDir != null) demoStatus = status;
#endif
        status.SelectionChanged += (_, _) => Describe();
        Describe();
        await Find();
    }
}
