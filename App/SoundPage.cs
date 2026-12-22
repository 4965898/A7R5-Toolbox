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
        Header(Lang.Get("SoundPage.SoundPage.1"),Lang.Get("SoundPage.SoundPage.2"));
        var find=new TextBox{PlaceholderText=Lang.Get("SoundPage.SoundPage.3"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var list=new ListView{Height=245,ItemTemplate=(DataTemplate)Root.Resources["CameraNameTemplate"],SelectionMode=ListViewSelectionMode.Single};
        var status=Note("");
        var journal=Note(string.Join("\n",soundLog.TakeLast(40)));
        var edit=Stack();
        var support=new CheckBox{Content=Lang.Get("SoundPage.SoundPage.4"),MinHeight=44};
        void Log(string message)
        {
            soundLog.Add(message);journal.Text=string.Join("\n",soundLog.TakeLast(40));
        }
        async Task Export(SoundClip[] clips)
        {
            if(support.IsChecked!=true||clips.Length==0)throw new InvalidOperationException(Lang.Get("SoundPage.SoundPage.5"));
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
                        throw new InvalidDataException(Lang.Get("SoundPage.SoundPage.6"));
                    var data=await Task.Run(clip.Encode);
                    string name=stem+".R5S";
                    _=SoundClip.Read(name,data);
                    var hash=Convert.ToHexString(SHA256.HashData(data.AsSpan(416)));
                    if(names.Contains(name))throw new IOException(Lang.Get("SoundPage.SoundPage.7"));
                    if(audio.Contains(hash))throw new IOException(Lang.Get("SoundPage.SoundPage.8"));
                    string path=Path.Combine(root,name);
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){output.Write(data);output.Flush(true);}
                    if(!File.ReadAllBytes(path).SequenceEqual(data))throw new IOException(Lang.Get("SoundPage.SoundPage.9"));
                    audio.Add(hash);names.Add(name);saved++;Log(Lang.Get("SoundPage.SoundPage.10")+name);
                }
                catch(Exception e){Log(Lang.Get("SoundPage.SoundPage.11")+clip.Name+"    "+e.Message);}
            }
            await Dialog(Lang.Get("SoundPage.SoundPage.12")+saved+" / "+clips.Length+Lang.Get("SoundPage.SoundPage.13"),Stack(Note(root), Note(Lang.Get("SoundPage.SoundPage.14")+(saved<clips.Length?Lang.Get("SoundPage.SoundPage.15"):Lang.Get("SoundPage.SoundPage.16")))));
        }
        void Editor()
        {
            StopAudio();edit.Children.Clear();
            if(chosen is not SoundClip clip)
            {
                edit.Children.Add(TitleText(Lang.Get("SoundPage.SoundPage.17")));
                edit.Children.Add(Note(Lang.Get("SoundPage.SoundPage.18")));
                edit.Children.Add(Note(Lang.Get("SoundPage.SoundPage.19")));
                return;
            }
            int peak=Math.Max(1,clip.Mono.Max(x=>Math.Abs(x)));
            var graph=new Canvas{Height=94,Background=Paint(0xF6F7F9)};
            var title=TitleText(clip.Name);
            var info=Note("");
            var level=new Slider{Minimum=1,Maximum=10,StepFrequency=1,Value=2,Header=Lang.Get("SoundPage.SoundPage.20")};
            level.ValueChanged+=(_,_)=>level.Header=Lang.F("SoundPage.SoundPage.21", level.Value);
            Slider Cut(string label,int value)=>new(){Minimum=0,Maximum=clip.Mono.Length,StepFrequency=1,Value=value,Header=label,IsThumbToolTipEnabled=false};
            var start=Cut(Lang.Get("SoundPage.SoundPage.22"),clip.Start);var end=Cut(Lang.Get("SoundPage.SoundPage.23"),clip.End);
            void Render()
            {
                int length=clip.Mono.Length;
                start.Header=Lang.F("SoundPage.SoundPage.24", clip.Start/(double)clip.Rate);
                end.Header=Lang.F("SoundPage.SoundPage.25", clip.End/(double)clip.Rate);
                info.Text=Lang.F("SoundPage.SoundPage.26", clip.Rate, length/(double)clip.Rate)+(clip.Duration is <=0 or >2?Lang.Get("SoundPage.SoundPage.27"):Lang.F("SoundPage.SoundPage.28", clip.Duration));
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
                if(!PlayWav(playing.AddrOfPinnedObject(),0,7)){StopAudio();throw new IOException(Lang.Get("SoundPage.SoundPage.29"));}
            }
            foreach (var child in new UIElement[]{title,info,graph,Columns(start,end),level,
                Row(ActionButton(Lang.Get("SoundPage.SoundPage.30"),()=>Listen(false)),ActionButton(Lang.Get("SoundPage.SoundPage.31"),()=>Listen(true),true),
                    ActionButton(Lang.Get("SoundPage.SoundPage.32"),()=>{StopAudio();return Task.CompletedTask;})),
                Note(Lang.Get("SoundPage.SoundPage.33"))}) edit.Children.Add(child);
            Render();
        }
        SoundClip[] visible=[];
        var one=ActionButton(Lang.Get("SoundPage.SoundPage.34"),()=>Export(chosen==null?[]:[chosen]),true);
        var all=ActionButton(Lang.Get("SoundPage.SoundPage.35"),()=>Export(visible));
        Button remove=null!;
        remove=ActionButton(Lang.Get("SoundPage.SoundPage.36"),()=>{if(chosen!=null)sounds.Remove(chosen);RefreshList();return Task.CompletedTask;});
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
            status.Text=Lang.F("SoundPage.SoundPage.37", visible.Length, sounds.Count);changing=false;UpdateActions();Editor();
        }
        list.SelectionChanged+=(_,_)=>{
            if(changing)return;
            chosen=list.SelectedIndex<0?null:visible[list.SelectedIndex];
            UpdateActions();Editor();
        };
        find.TextChanged+=(_,_)=>RefreshList();
        var import=ActionButton(Lang.Get("SoundPage.SoundPage.38"),async()=>{
            var pick=new FileOpenPicker(AppWindow.Id);pick.FileTypeFilter.Add(".wav");pick.FileTypeFilter.Add(".r5s");
            var files=await pick.PickMultipleFilesAsync();int failed=0;
            foreach(var file in files){
                try{
                    LocalFolder(Path.GetDirectoryName(file.Path)!);
                    if(sounds.Count>=64||new FileInfo(file.Path).Length>16777216||sounds.Sum(s=>(long)s.Source.Length+4L*s.Mono.Length)>128L*1024*1024)
                        throw new InvalidDataException(Lang.Get("SoundPage.SoundPage.39"));
                    var clip=await Task.Run(()=>SoundClip.Read(Path.GetFileName(file.Path),File.ReadAllBytes(file.Path)));
                    if(sounds.Any(c=>c.Source.AsSpan().SequenceEqual(clip.Source)))throw new InvalidDataException(Lang.Get("SoundPage.SoundPage.40"));
                    if(sounds.Any(c=>string.Equals(Path.GetFileNameWithoutExtension(c.Name),Path.GetFileNameWithoutExtension(clip.Name),StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException(Lang.Get("SoundPage.SoundPage.41"));
                    sounds.Add(clip);chosen=clip;Log(Lang.Get("SoundPage.SoundPage.42")+clip.Name);
                }catch(Exception e){failed++;Log(Lang.Get("SoundPage.SoundPage.43")+Path.GetFileName(file.Path)+"    "+e.Message);}
            }
            find.Text="";RefreshList();if(failed>0)Tell(Lang.Get("SoundPage.SoundPage.44"),Lang.Get("SoundPage.SoundPage.45"),InfoBarSeverity.Warning);
        },true);
        var editor = Card(edit);
        var panels = Columns(Card(Split(TitleText(Lang.Get("SoundPage.SoundPage.46")),import),find,list,status,remove),editor);
        panels.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panels.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        reflowPage = () =>
        {
            bool stacked = TextScale > 1.15;
            panels.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            panels.RowSpacing = stacked ? 12 : 0;
            Grid.SetRow(editor, stacked ? 1 : 0);
            Grid.SetColumn(editor, stacked ? 0 : 1);
        };
        reflowPage();
        Other.Children.Add(panels);
        Other.Children.Add(Card(TitleText(Lang.Get("SoundPage.SoundPage.47")),Note(Lang.Get("SoundPage.SoundPage.48")),
            Split(support,Row(one,all))));
        Other.Children.Add(new Expander{Header=Lang.Get("SoundPage.SoundPage.49"),HorizontalAlignment=HorizontalAlignment.Stretch,Content=journal});
        Other.Children.Add(new Expander{Header=Lang.Get("SoundPage.SoundPage.50"),HorizontalAlignment=HorizontalAlignment.Stretch,Content=Note(
            Lang.Get("SoundPage.SoundPage.51"))});
        RefreshList();
    }
}
