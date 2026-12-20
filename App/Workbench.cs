using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static A7R5Toolbox.Values;
namespace A7R5Toolbox;

public sealed partial class MainWindow
{
    private void MakeTabs()
    {
        foreach(var (index,caption,icon) in new[]{(7,"首页","\uE80F"),(1,"固件","\uE74C"),(2,"滤镜","\uE790"),(8,"声音","\uE8D6")})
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
        Header("我的工作台","ILCE-7RM5    /    本机记录    ·    未连接检查，版本以相机菜单为准");
        var jobs=NewFlow().Records().ToArray();
        var pending=jobs.FirstOrDefault(j=>j.Affects(active))??jobs.FirstOrDefault(j=>j.Unresolved);
        var receipt=jobs.FirstOrDefault(j=>active!=null && j.Camera==active && j.IsPrepared);
        var choice=InstallPreference.Read();
        string hint=choice?.Partition1Prepared switch {true=>"曾自述已准备",false=>"曾自述未准备",_=>"未确认"};
        bool updating=false; string last="尚无已关联的固件记录";
        if(pending!=null)
            Other.Children.Add(Card(TitleText("上次首次准备尚未核实，请暂停重试"),Note(pending.Description),Note(pending.Message),
                Row(ActionButton("查看恢复引导",()=>Visit(3),true),ActionButton("核对任务",()=>Visit(0)))));
        if(active!=null)
        {
            var h=await core.Call(["history","--camera="+active]);
            var all=h.GetProperty("packages").EnumerateArray().Reverse().ToArray();
            var waiting=all.FirstOrDefault(p=>p.TextOf("status")=="installed" && string.CompareOrdinal(p.TextOf("version"),profiles[active])>0);
            updating=waiting.ValueKind==System.Text.Json.JsonValueKind.Object;
            if(all.Length>0)
            {
                var p=updating?waiting:all.FirstOrDefault(x=>x.TextOf("role")=="main",all[0]);
                last=$"{(p.TextOf("role")=="main"?"功能":"备用")}包   ·   显示 {p.TextOf("version")}   ·   {ContentLabel(p.TextOf("baseline"))}   ·   {Phase(p.TextOf("status"))}";
            }
        }
        var state=TitleText(updating?"请核对更新结果":active==null?"先登记你的 A7R V":active+"   /   "+profiles[active]);
        state.FontSize=26;
        var profile=Stack(LabelLine("01    机身与安装进度",14,true,0xAD4908),state,
            Note(receipt!=null ? "本机准备回执   ·   "+receipt.Description+"。仍需确认当前机身。":"没有已关联的成功回执。旧版全局偏好为「"+hint+"」，不证明这台机身已准备。"),
            Note(last),Row(ActionButton(updating?"核对机身版本":active==null?"添加本地机身":"管理本地记录",async()=>{if(active==null){await Visit(4);await ProfileEditor(null);}else await Visit(4);},true),
            ActionButton("检查已有文件",()=>Visit(5))));
        if(profiles.Count>1)
        {
            var pick=new ComboBox{ItemsSource=profiles.Keys.ToArray(),SelectedItem=active,Header="切换本地机身",MinWidth=210};
            pick.SelectionChanged+=async (_,_)=>{if(!busy && pick.SelectedItem is string name)await Guard(async()=>{ChooseName(name);await Visit(7);});};
            profile.Children.Insert(2,pick);
        }
        Other.Children.Add(Card(profile));
        Other.Children.Add(Columns(Card(LabelLine("02    固件",14,true,0xAD4908),TitleText("4.48 功能包与 4.50 备用包"),
            Note("用两份官方原件离线生成，可自定义编号。备用包恢复 4.44 功能。"),
            ActionButton("查看固件方案",()=>Visit(9))),
            Card(LabelLine("03    首次准备与更新",14,true,0xAD4908),TitleText(pending!=null||updating?"先核对上一次操作":"根据机身状态选择步骤"),
            Note("首次准备涉及机身写入。已完成准备的用户可直接进入存储卡流程。复制不代表更新完成。"),
            ActionButton(pending!=null||updating?"查看恢复引导":"选择安装步骤",()=>Visit(pending!=null||updating?3:0)))));
        Other.Children.Add(Columns(Card(TitleText("24 槽滤镜库"),Note("248 款 REA 配方与两款新版哈苏拟合。可同步旧草稿并保留微调。"),ActionButton("编排滤镜",()=>Visit(2))),
            Card(TitleText("快门声音"),Note("剪裁 WAV、试听 R5S。导出前请确认固件支持。"),ActionButton("打开声音编辑器",()=>Visit(8)))));
    }
}
