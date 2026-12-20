using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
namespace A7R5Toolbox;
public sealed partial class MainWindow
{
    private static string? ReadNodeService(string instance)
    {
        using var node=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\"+instance,false);
        return node?.GetValue("Service") as string;
    }
    private static Expander Diagram(string file,string title,string copy,bool open=false)
    {
        var image=new Image {Source=new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory,"Assets","Zadig",file))),MaxWidth=940,
            HorizontalAlignment=HorizontalAlignment.Stretch,Stretch=Microsoft.UI.Xaml.Media.Stretch.Uniform};
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(image,title+"。"+copy);
        return new Expander{Header=title,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Content=Stack(Note(copy),image),IsExpanded=open};
    }
    private static void Illustrate(StackPanel dest,bool eligible)
    {
        dest.Children.Clear();
        dest.Children.Add(Diagram("01-check.png","01    检查模式和连接","只连接一台 A7R V，机身选择「海量存储器」。图中是示例，实际结果以上方本次检查为准。",eligible));
        if(!eligible)return;
        dest.Children.Add(Note("仅在相机没有传输、更新或写卡任务时操作。请记录原驱动 USBSTOR，更换后原有盘符可能消失。工作台不会自动下载或更改驱动。"));
        dest.Children.Add(new HyperlinkButton{Content="打开 Zadig 官网 ↗",NavigateUri=new Uri("https://zadig.akeo.ie/")});
        dest.Children.Add(Diagram("02-list.png","02    显示设备列表","Options → List All Devices 会列出其他外设。只核对 ILCE-7RM5，名称相同仍要比对 USB ID。",true));
        dest.Children.Add(Diagram("03-match.png","03    逐项核对后再操作","核对 054C / 0E0A、无 MI 后缀、USBSTOR → WinUSB。若界面、原驱动或设备不一致，立即停止，不要试换其他接口。",true));
        dest.Children.Add(Diagram("04-recheck.png","04    返回工作台重新检查","完成后重新检查相机连接。盘符消失不代表成功。若误选设备或原功能异常，请停止，按原驱动记录寻求帮助。",true));
    }
}
