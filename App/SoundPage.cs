using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace A7R5Toolbox;
public sealed partial class MainWindow
{
    private readonly List<SoundClip> sounds=[];
    private SoundClip? chosen;
    private readonly List<string> soundLog=[];
    private GCHandle playing;
    [DllImport("winmm.dll",EntryPoint="PlaySoundW")]
    private static extern bool PlayWav(nint pcm,nint module,uint flags);
    private void StopAudio()
    {
        if(!playing.IsAllocated)return;
        PlayWav(0,0,0);playing.Free();
    }
    private void SoundPage()
    {
        Header("快门声音","本地编辑   /   WAV 与 R5S   ·   24 kHz 单声道，导出含全部十档音量");
        var find=new TextBox{PlaceholderText="搜索素材名称",HorizontalAlignment=HorizontalAlignment.Stretch};
        var list=new ListView{Height=245,SelectionMode=ListViewSelectionMode.Single};
        var status=Note("");
        var journal=Note(string.Join("\n",soundLog.TakeLast(40)));
        var edit=Stack();
        var support=new CheckBox{Content="已确认机身固件支持 R5S 快门声",MinHeight=44};
        void Log(string message)
        {
            soundLog.Add(message);journal.Text=string.Join("\n",soundLog.TakeLast(40));
        }
        async Task Export(SoundClip[] clips)
        {
            if(support.IsChecked!=true||clips.Length==0)throw new InvalidOperationException("先确认机身功能并选择素材。");
            var folder=await SelectFolder();if(folder==null)return;LocalFolder(folder);
            var root=Path.Combine(folder,"A7R5-Sounds-"+Guid.NewGuid().ToString("N")[..8]);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var audio=new HashSet<string>();
            int saved=0;Directory.CreateDirectory(root);
            foreach(var clip in clips)
            {
                try
                {
                    var stem=Path.GetFileNameWithoutExtension(clip.Name);
                    if(!Regex.IsMatch(stem,@"\A[A-Za-z0-9_-]{1,24}\z")||Regex.IsMatch(stem,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$",RegexOptions.IgnoreCase))
                        throw new InvalidDataException("请先将源文件改为 1–24 位英文、数字、短横线或下划线。");
                    var data=await Task.Run(clip.Encode);
                    string name=stem+".R5S";
                    _=SoundClip.Read(name,data);
                    var hash=Convert.ToHexString(SHA256.HashData(data.AsSpan(416)));
                    if(names.Contains(name))throw new IOException("同名文件，已跳过。");
                    if(audio.Contains(hash))throw new IOException("与已导出的声音相同，已跳过。");
                    string path=Path.Combine(root,name);
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){output.Write(data);output.Flush(true);}
                    if(!File.ReadAllBytes(path).SequenceEqual(data))throw new IOException("读回不符，请勿使用。");
                    audio.Add(hash);names.Add(name);saved++;Log("已核对    "+name);
                }
                catch(Exception e){Log("未导出    "+clip.Name+"    "+e.Message);}
            }
            await Dialog("已读回 "+saved+" / "+clips.Length+" 个文件",Stack(Note(root), Note("仅保存到电脑。"+(saved<clips.Length?"请展开任务记录查看未导出原因。":"导出不会自动在机身启用。"))));
        }
        void Editor()
        {
            StopAudio();edit.Children.Clear();
            if(chosen is not SoundClip clip)
            {
                edit.Children.Add(TitleText("先导入一段声音"));
                edit.Children.Add(Note("支持 8–192 kHz、单声道或立体声整数 PCM WAV，以及已有 R5S。素材只在本次会话中保留。"));
                edit.Children.Add(Note("最长 60 秒、16 MiB。编码前请将片段剪至 2 秒与 1 MiB 以内，超限不会自动截断。"));
                return;
            }
            int peak=Math.Max(1,clip.Mono.Max(x=>Math.Abs(x)));
            var graph=new Canvas{Height=94,Background=Paint(0xF6F7F9)};
            var title=TitleText(clip.Name);
            var info=Note("");
            var level=new Slider{Minimum=1,Maximum=10,StepFrequency=1,Value=2,Header="试听音量 · 2 / 10"};
            level.ValueChanged+=(_,_)=>level.Header=$"试听音量 · {level.Value:0} / 10";
            Slider Cut(string label,int value)=>new(){Minimum=0,Maximum=clip.Mono.Length,StepFrequency=1,Value=value,Header=label,IsThumbToolTipEnabled=false};
            var start=Cut("起点",clip.Start);var end=Cut("终点",clip.End);
            void Render()
            {
                int length=clip.Mono.Length;
                start.Header=$"起点    {clip.Start/(double)clip.Rate:0.000} s";
                end.Header=$"终点    {clip.End/(double)clip.Rate:0.000} s";
                info.Text=$"{clip.Rate:N0} Hz   /   共 {length/(double)clip.Rate:0.000} s   /   "+(clip.Duration is <=0 or >2?"请选取 0 至 2 秒内的有效片段":$"已选 {clip.Duration:0.000} s");
                graph.Children.Clear();
                int bars=Math.Min(180,(int)(graph.ActualWidth/3));
                for(int i=0;i<bars;i++){
                    int at=(int)((long)i*length/bars),right=(int)((long)(i+1)*length/bars),max=0;
                    for(int j=at;j<right;j+=Math.Max(1,(right-at)/200))max=Math.Max(max,Math.Abs(clip.Mono[j]));
                    int h=2+78*max/peak;
                    var bar=new Border{Width=Math.Max(1,graph.ActualWidth/bars-1),Height=h,Background=Paint(at>=clip.Start&&at<clip.End?0xCB530Au:0xBFC3CDu)};
                    Canvas.SetLeft(bar,i*graph.ActualWidth/bars);Canvas.SetTop(bar,(94-h)/2);graph.Children.Add(bar);
                }
            }
            void Change(){StopAudio();clip.Start=(int)start.Value;clip.End=(int)end.Value;Render();}
            start.ValueChanged+=(_,_)=>Change();end.ValueChanged+=(_,_)=>Change();
            graph.SizeChanged+=(_,_)=>Render();
            graph.PointerPressed+=(_,e)=>{
                int at=(int)(e.GetCurrentPoint(graph).Position.X*clip.Mono.Length/Math.Max(graph.ActualWidth,1));
                if(Math.Abs(at-clip.Start)<Math.Abs(at-clip.End))start.Value=at;else end.Value=at;
            };
            async Task Listen(bool final)
            {
                StopAudio();int v=(int)level.Value;
                var sample=await Task.Run(()=>clip.Preview(v,final));
                playing=GCHandle.Alloc(sample,GCHandleType.Pinned);
                if(!PlayWav(playing.AddrOfPinnedObject(),0,7)){StopAudio();throw new IOException("无法播放，请检查电脑音频输出。");}
            }
            foreach (var child in new UIElement[]{title,info,graph,Columns(start,end),level,
                Row(ActionButton("听原音",()=>Listen(false)),ActionButton("听成品",()=>Listen(true),true),
                    ActionButton("停止",()=>{StopAudio();return Task.CompletedTask;})),
                Note("轻点波形移动较近的端点，滑块可细调。电脑试听与机身扬声器有差异。")}) edit.Children.Add(child);
            Render();
        }
        SoundClip[] visible=[];
        var one=ActionButton("另存当前",()=>Export(chosen==null?[]:[chosen]),true);
        var all=ActionButton("另存筛选结果",()=>Export(visible));
        Button remove=null!;
        remove=ActionButton("移出列表",()=>{if(chosen!=null)sounds.Remove(chosen);RefreshList();return Task.CompletedTask;});
        void UpdateActions()
        {
            bool supported = support.IsChecked == true;
            remove.IsEnabled = chosen != null;
            one.IsEnabled = supported && chosen != null;
            all.IsEnabled = supported && visible.Length != 0;
        }
        support.Checked += (_,_) => UpdateActions();
        support.Unchecked += (_,_) => UpdateActions();
        bool changing=false;
        void RefreshList()
        {
            changing=true;visible=sounds.Where(c=>c.Name.Contains(find.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource=visible.Select(c=>$"{c.Name}    ·    {c.Mono.Length/(double)c.Rate:0.000} s").ToArray();
            if(chosen==null||!visible.Contains(chosen))chosen=visible.FirstOrDefault();
            list.SelectedIndex=Array.FindIndex(visible,x=>x==chosen);
            status.Text=$"显示 {visible.Length} / {sounds.Count} 段   ·   来源为本地文件";changing=false;UpdateActions();Editor();
        }
        list.SelectionChanged+=(_,_)=>{
            if(changing)return;
            chosen=list.SelectedIndex<0?null:visible[list.SelectedIndex];
            UpdateActions();Editor();
        };
        find.TextChanged+=(_,_)=>RefreshList();
        var import=ActionButton("导入声音",async()=>{
            var pick=new FileOpenPicker(AppWindow.Id);pick.FileTypeFilter.Add(".wav");pick.FileTypeFilter.Add(".r5s");
            var files=await pick.PickMultipleFilesAsync();int failed=0;
            foreach(var file in files){
                try{
                    LocalFolder(Path.GetDirectoryName(file.Path)!);
                    if(sounds.Count>=64||new FileInfo(file.Path).Length>16777216||sounds.Sum(s=>(long)s.Source.Length+4L*s.Mono.Length)>128L*1024*1024)
                        throw new InvalidDataException("文件过大或素材列表已满，请分批导入。");
                    var clip=await Task.Run(()=>SoundClip.Read(Path.GetFileName(file.Path),File.ReadAllBytes(file.Path)));
                    if(sounds.Any(c=>c.Source.AsSpan().SequenceEqual(clip.Source)))throw new InvalidDataException("已存在相同内容。");
                    if(sounds.Any(c=>string.Equals(Path.GetFileNameWithoutExtension(c.Name),Path.GetFileNameWithoutExtension(clip.Name),StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("名称相同但内容不同，请先改名。");
                    sounds.Add(clip);chosen=clip;Log("已导入    "+clip.Name);
                }catch(Exception e){failed++;Log("未导入    "+Path.GetFileName(file.Path)+"    "+e.Message);}
            }
            find.Text="";RefreshList();if(failed>0)Tell("有素材未导入","请展开下方任务记录核对原因。",InfoBarSeverity.Warning);
        },true);
        Other.Children.Add(Columns(Card(Split(TitleText("声音素材"),import),find,list,status,remove),Card(edit)));
        Other.Children.Add(Card(TitleText("导出到电脑"),Note("项目 4.46、4.47、4.48 功能内容支持快门声。本版备用包的 4.44 内容不支持，请勿只看编号。"),
            Split(support,Row(one,all))));
        Other.Children.Add(new Expander{Header="任务记录 · 可选中复制",HorizontalAlignment=HorizontalAlignment.Stretch,Content=journal});
        Other.Children.Add(new Expander{Header="机内启用与试听",HorizontalAlignment=HorizontalAlignment.Stretch,Content=Note(
            "将所需 R5S 放在槽 1 存储卡根目录。首次导入需冷启动，休眠唤醒不重载。关闭静音模式，在设置 → 声音选项开启音频信号，选择自定义快门声并确认。无历史设置时默认关闭，音量第五档，首次建议降到 10% 再单拍。连拍声音可能合并。")});
        RefreshList();
    }
}
