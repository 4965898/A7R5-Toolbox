using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private static StackPanel DownloadLinks()
    {
        var body = Stack(Note("分别下载到两个文件夹。原件都叫 BODYDATA.DAT，请保留两份文件。A7CR 只提供识别模型等素材。"));
        foreach (var m in new[] { Firmware.R5, Firmware.Cr })
            body.Children.Add(new HyperlinkButton { Content = $"索尼中国  ·  {m.Model} {m.Version}   ↗", NavigateUri = new Uri(m.Official), Padding = new Thickness(0, 5, 0, 5) });
        body.Children.Add(Note("仅点击链接时才会打开浏览器。若官网提供了其他版本，请勿替代。不要将 A7CR 原件装入 A7R V。"));
        return body;
    }
    private void HelpPage()
    {
        Header("使用帮助", "适用于 Sony A7R V（ILCE-7RM5）。仅供个人非商业研究。");
        Other.Children.Add(Card(TitleText("准备官方固件"), Note("1. 完整解压便携包，打开 A7R5 Toolbox.exe。准备两份对应版本的官方文件。\n2. 在「固件 → 生成固件」中点击机型卡片选择文件，可多选或拖入 DAT 及所在文件夹。填写相机上实际显示的机身版本，默认标准编号，也可选自动递增，原先用自定版本的用户可改选「自定义编号」。\n3. 选择电脑上的保存位置。确认后等待两份固件都通过校验，分别打开对应目录。"), DownloadLinks()));
        Other.Children.Add(Card(TitleText("两份成品怎么区分？"), Note("main 是功能包，使用 4.48 完整内容。上版 4.48 备用包与本版同号，不能混用。rescue 恢复 4.44 功能，不支持快门声音和 v6 滤镜。两个文件同名，建议保留生成目录和 pair.json 回执。正常使用时无需接着安装恢复包。"),
            Note("自动递增从机身已确认版本开始。例如当前 4.44，将生成 4.45 和 4.46。已生成但没安装的版本不占用后续版本号。自定义时需满足机身编号低于功能包，功能包低于备用包。4.99 预留。")));
        Other.Children.Add(Card(TitleText("工具会修改相机吗？"), Note("生成固件只处理本机文件。首次准备会与机身通信，驱动需另行配置。「首次安装」可完成原厂 4.00 的备份与首次准备，通过独立后台与机身通信。请保留原厂备份。只在你选择读卡器并确认后复制功能包，最后由相机菜单执行更新。黑屏时先看「恢复引导」。"),
            Note("自定义固件可能导致数据丢失或机身无法启动。备用包不能恢复原厂签名，也无法保证黑屏时还能进入升级。")));
        Other.Children.Add(Card(TitleText("关于 A7R5 Toolbox"), Note("Windows 版 0.9.5 体验版   ·   R5 Core 0.5.1\n本项目与 Sony 无隶属关系。原创部分采用 PolyForm Noncommercial 1.0.0。REA 等第三方组件保留各自声明，详见随附的 LICENSE 与 THIRD_PARTY.md。")));
    }

    private void VerifyPage()
    {
        Header("校验固件", "可核对本版标准或自定义编号的 DAT。旧版请用原工作台核对。");
        string? path = null;
        var location = Note("尚未选择文件");
        var role = new ComboBox
        {
            Header = "固件用途",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "功能包（4.48 内容）", "恢复包（4.44 内容）" },
            SelectedIndex = 0
        };
        var version = new TextBox { Header = "文件的显示版本", MaxLength = 4, PlaceholderText = "例如 4.48" };
        var panel = Stack();
        var pick = ActionButton("选择固件文件", async () =>
        {
            var file = await SelectFile(".dat");
            if (file == null) return;
            path = file; location.Text = file; panel.Children.Clear();
            string parent = Path.GetFileName(Path.GetDirectoryName(file)) ?? "";
            var fields = parent.Split('_');
            if (fields.Length == 2 && fields[0] is "main" or "rescue" && VersionOk(fields[1]))
            { role.SelectedIndex = fields[0] == "main" ? 0 : 1; version.Text = fields[1]; }
            else version.Text = "";
        });
        var check = ActionButton("开始校验", async () =>
        {
            panel.Children.Clear();
            if (path == null) throw new IOException("请先选择要校验的 BODYDATA.DAT。");
            if (!VersionOk(version.Text)) throw new InvalidDataException("请输入文件的显示版本，如 4.48。");
            panel.Children.Add(Note("正在核对文件签名和完整性，请稍候…"));
            try
            {
                var item = await core.Call(["verify", path, "--role", role.SelectedIndex == 0 ? "main" : "rescue", "--version", version.Text]);
                panel.Children.Clear();
                panel.Children.Add(Card(TitleText("校验通过"), Details(item), Note("文件内容匹配所选用途和版本。机身能否安装仍取决于实际更新环境。")));
            }
            catch (Exception ex)
            {
                panel.Children.Clear();
                Tell("校验未通过", "请确认用途和显示版本，并检查文件是否完整。" + ex.Message, InfoBarSeverity.Error);
            }
        }, true);
        role.SelectionChanged += (_, _) => { panel.Children.Clear(); Notice.IsOpen = false; };
        version.TextChanged += (_, _) => { panel.Children.Clear(); Notice.IsOpen = false; };
        Other.Children.Add(ActionButton("核对项目 4.48 与 4.50",()=>Visit(9)));
        Other.Children.Add(Card(TitleText("选择要核对的成品"), pick, location, Note("保留原目录时可自动填写下列信息。原厂固件请放到生成页识别。"), role, version, check));
        Other.Children.Add(panel);
    }
}
