using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;
namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private void MakeTabs()
    {
        foreach(var (index,caption,icon) in new[]{(7,Lang.Get("Workbench.MakeTabs.1"),"\uE80F"),(1,Lang.Get("Workbench.MakeTabs.2"),"\uE74C"),(2,Lang.Get("RecoveryPage.FeatureLabel.2"),"\uE790"),(8,Lang.Get("Workbench.MakeTabs.3"),"\uE8D6"),(10,Lang.Get("Workbench.MakeTabs.4"),"\uE8B7")})
        {
            var tab=new Button { Tag=index, MinHeight=44, Padding=new Thickness(15,8,15,8), BorderThickness=new Thickness(0),
                Content=Row(new FontIcon{Glyph=icon,FontSize=16},LabelLine(caption,15,true)) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tab,caption);
            tab.Click+=async (_,_)=>await Guard(()=>Visit(index==1?9:index));
            Tabs.Children.Add(tab);
        }
    }
    private void Highlight(int to)
    {
        foreach(Button btn in Tabs.Children)
            btn.Background=Paint((int)btn.Tag==(to is 0 or 9?1:to)?0xFFE6D3u:0xFFFFFFu);
    }
    private async void GoRecovery(object sender,RoutedEventArgs e)=>await Guard(()=>Visit(3));
    private async void MorePage(object sender,RoutedEventArgs e)=>await Guard(()=>Visit(int.Parse((string)((MenuFlyoutItem)sender).Tag)));
    private static Grid Columns(FrameworkElement left,FrameworkElement right)
    {
        var grid=new Grid{ColumnSpacing=14};
        grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right,1);grid.Children.Add(left);grid.Children.Add(right);return grid;
    }
    private async Task Home()
    {
        Header(Lang.Get("Workbench.Home.1"),Lang.Get("Workbench.Home.2"));
        var jobs=NewFlow().Records().ToArray();
        var pending=jobs.FirstOrDefault(j=>j.Affects(active))??jobs.FirstOrDefault(j=>j.Unresolved);
        var receipt=jobs.FirstOrDefault(j=>active!=null && j.Camera==active && j.IsPrepared);
        var choice=InstallPreference.Read();
        string hint=choice?.Partition1Prepared switch {true=>Lang.Get("Workbench.Home.3"),false=>Lang.Get("Workbench.Home.4"),_=>Lang.Get("Workbench.Home.5")};
        bool updating=false; string last=Lang.Get("Workbench.Home.6");
        if(pending!=null)
            Other.Children.Add(Card(TitleText(Lang.Get("Workbench.Home.7")),Note(TaskLabel(pending) + "   ·   " + pending.Stage),Note(Lang.Get("InstallPage.Pending.Keep1")),
                Row(ActionButton(Lang.Get("Workbench.Home.8"),()=>Visit(0),true),ActionButton(Lang.Get("InstallPage.InstallPage.124"),()=>Visit(3)))));
        if(active!=null)
        {
            var h=await core.Call(["history","--camera="+active]);
            var all=h.GetProperty("packages").EnumerateArray().Reverse().ToArray();
            var waiting=all.FirstOrDefault(p=>p.TextOf("status")=="installed" && string.CompareOrdinal(p.TextOf("version"),profiles[active])>0);
            updating=waiting.ValueKind==System.Text.Json.JsonValueKind.Object;
            if(all.Length>0)
            {
                var p=updating?waiting:all.FirstOrDefault(x=>x.TextOf("role")=="main",all[0]);
                last=Lang.F("Workbench.Home.9", (p.TextOf("role")=="main"?Lang.Get("Workbench.Home.10"):Lang.Get("Workbench.Home.11")), p.TextOf("version"), ContentLabel(p.TextOf("baseline")), Phase(p.TextOf("status")));
            }
        }
        var state=TitleText(updating?Lang.Get("Workbench.Home.12"):active==null?Lang.Get("Workbench.Home.13"):active+"   /   "+profiles[active]);
        state.FontSize=26;
        var profile=Stack(LabelLine(Lang.Get("Workbench.Home.14"),14,true,0xAD4908),state,
            Note(receipt!=null ? Lang.Get("Workbench.Home.15")+receipt.Description+Lang.Get("Workbench.Home.16"):Lang.Get("Workbench.Home.17")+hint+Lang.Get("Workbench.Home.18")),
            Note(last),Row(ActionButton(updating?Lang.Get("Workbench.Home.19"):active==null?Lang.Get("HistoryPage.ProfileEditor.5"):Lang.Get("Workbench.Home.20"),async()=>{if(active==null){await Visit(4);await ProfileEditor(null);}else await Visit(4);},true),
            ActionButton(Lang.Get("Builder.3"),()=>Visit(5))));
        if(profiles.Count>1)
        {
            var pick=new ComboBox{ItemTemplate=Camera.ItemTemplate,ItemsSource=profiles.Keys.ToArray(),SelectedItem=active,Header=Lang.Get("Workbench.Home.21"),MinWidth=210};
            pick.SelectionChanged+=async (_,_)=>{if(!busy && pick.SelectedItem is string name)await Guard(async()=>{ChooseName(name);await Visit(7);});};
            profile.Children.Insert(2,pick);
        }
        Other.Children.Add(Card(profile));
        Other.Children.Add(Columns(Card(LabelLine(Lang.Get("Workbench.Home.22"),14,true,0xAD4908),TitleText(Lang.Get("Workbench.Home.23")),
            Note(Lang.Get("Workbench.Home.24")),
            ActionButton(Lang.Get("Workbench.Home.25"),()=>Visit(9))),
            Card(LabelLine(Lang.Get("Workbench.Home.26"),14,true,0xAD4908),TitleText(pending!=null||updating?Lang.Get("Workbench.Home.27"):Lang.Get("Workbench.Home.28")),
            Note(Lang.Get("Workbench.Home.29")),
            ActionButton(pending!=null||updating?Lang.Get("InstallPage.InstallPage.124"):Lang.Get("Workbench.Home.30"),()=>Visit(pending!=null||updating?3:0)))));
        Other.Children.Add(Columns(Card(TitleText(Lang.Get("Workbench.Home.31")),Note(Lang.Get("Workbench.Home.32")),ActionButton(Lang.Get("Workbench.Home.33"),()=>Visit(2))),
            Card(TitleText(Lang.Get("SoundPage.SoundPage.1")),Note(Lang.Get("Workbench.Home.34")),ActionButton(Lang.Get("Workbench.Home.35"),()=>Visit(8)))));
    }
}
