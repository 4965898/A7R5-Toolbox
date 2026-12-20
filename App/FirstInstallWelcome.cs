using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private FirstInstallPreference InstallPreference => new(InstallData());

    private async Task<int> AskFirstInstall()
    {
        string? guidance = null;
        ContentDialog? dialog = null;
        var choices = new StackPanel { Spacing = 8 };

        Button Choice(string title, string detail, string value)
        {
            var detailText = Note(detail);
            detailText.IsTextSelectionEnabled = false;
            var text = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock
                    {
                        Text = title, FontSize = 15,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    },
                    detailText
                }
            };
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = text,
                Padding = new Thickness(12, 9, 12, 9)
            };
            button.Click += (_, _) => { guidance = value; dialog?.Hide(); };
            choices.Children.Add(button);
            return button;
        }

        Choice("已完成首次安装", "这台相机已经使用过旧版自定义固件，或已完成首次准备。", FirstInstallPreference.Completed);
        Choice("尚未进行首次安装", "这台相机一直使用原厂固件，未进行过首次准备。", FirstInstallPreference.NotDone);
        Choice("不确定", "忘记了之前的操作，或曾经安装中断。", FirstInstallPreference.Unsure);
        Choice("暂时跳过", "我想先体验工作台，编辑滤镜或快门声音。", FirstInstallPreference.Skipped);

        dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "这台相机之前完成过首次安装吗？",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    Note("包括使用旧版 A7R5 Toolbox 完成的首次安装。更新工作台或更换电脑后，请根据相机的实际状态选择。"),
                    choices,
                    Note("此选择仅用于调整工作台引导，不会对相机进行任何操作，之后可随时更改。")
                }
            },
            CloseButtonText = "关闭",
            DefaultButton = ContentDialogButton.None
        };
        await dialog.ShowAsync();
        int page = InstallPreference.Answer(guidance ?? FirstInstallPreference.Skipped);
        if (!InstallPreference.Saved)
            Tell("本机偏好未保存",
                "本次选择仍会生效，但无法写入 first-install.json，下次可能再次询问。"
                + "请确认没有同时运行两个 Toolbox，或检查该目录权限。"
                + (InstallPreference.SaveError is { Length: > 0 } detail ? "\n" + detail : ""),
                InfoBarSeverity.Warning);
        return page;
    }

    private async Task FirstLaunch()
    {
        if (InstallPreference.NeedsChoice)
        {
            await Visit(await AskFirstInstall());
            return;
        }
        await Visit(InstallPreference.StartupTab);
    }

    private async Task CorrectFirstInstall()
    {
        await Visit(await AskFirstInstall());
    }
}
