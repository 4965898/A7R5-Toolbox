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
        dest.Children.Add(Diagram("01-check.png",Lang.Get("DriverGuide.Illustrate.1"),Lang.Get("DriverGuide.Illustrate.2"),eligible));
        if(!eligible)return;
        dest.Children.Add(Note(Lang.Get("DriverGuide.Illustrate.3")));
        dest.Children.Add(new HyperlinkButton{Content=Lang.Get("DriverGuide.Illustrate.4"),NavigateUri=new Uri("https://zadig.akeo.ie/")});
        dest.Children.Add(Diagram("02-list.png",Lang.Get("DriverGuide.Illustrate.5"),Lang.Get("DriverGuide.Illustrate.6"),true));
        dest.Children.Add(Diagram("03-match.png",Lang.Get("DriverGuide.Illustrate.7"),Lang.Get("DriverGuide.Illustrate.8"),true));
        dest.Children.Add(Diagram("04-recheck.png",Lang.Get("DriverGuide.Illustrate.9"),Lang.Get("DriverGuide.Illustrate.10"),true));
    }
}
