using Microsoft.UI.Xaml.Controls;

namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private FirstInstallPreference InstallPreference => new(InstallData());

    private async Task<int> AskFirstInstall()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "这台相机已完成首次安装准备吗？",
            Content = "这里指分区 1（更新器）的刷写准备，包括已经用 REA 或大葱工具完成的情况。\n\n已完成可直接生成固件；还没完成或不确定，先看首次安装。这个问题只在首次打开时出现，回答会保存在本机，也可在首次安装页更正。",
            PrimaryButtonText = "已完成，去生成固件",
            SecondaryButtonText = "还没完成",
            CloseButtonText = "不确定",
            DefaultButton = ContentDialogButton.Secondary
        };
        var answer = await dialog.ShowAsync();
        int page = InstallPreference.Answer(answer switch
        {
            ContentDialogResult.Primary => true,
            ContentDialogResult.Secondary => false,
            _ => null
        });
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
        await Visit(InstallPreference.Asked ? InstallPreference.StartupTab : await AskFirstInstall());
    }

    private async Task CorrectFirstInstall()
    {
        await Visit(await AskFirstInstall());
    }
}
