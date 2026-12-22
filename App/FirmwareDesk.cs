using Microsoft.UI.Xaml.Controls;
namespace A7R5Toolbox;
public sealed partial class MainWindow
{
    private void FirmwareDesk()
    {
        Header(Lang.Get("FirmwareDesk.FirmwareDesk.1"),Lang.Get("FirmwareDesk.FirmwareDesk.2"));
        var results=Stack();
        async Task Review(bool pair)
        {
            results.Children.Clear();
            var filesToRead=new List<string>();
            if(pair)
            {
                if(await SelectFolder() is not string folder)return;
                LocalFolder(folder);
                var children=Directory.EnumerateDirectories(folder).Take(101).ToArray();
                if(children.Length>100)throw new InvalidDataException(Lang.Get("FirmwareDesk.FirmwareDesk.3"));
                foreach(var child in children)
                {
                    if(File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))continue;
                    var file=Path.Combine(child,"BODYDATA.DAT");if(File.Exists(file))filesToRead.Add(file);
                }
                if(filesToRead.Count!=2)throw new InvalidDataException(Lang.Get("FirmwareDesk.FirmwareDesk.4"));
            }
            else
            {
                if(await SelectFile(".dat") is not string file)return;
                LocalFolder(Path.GetDirectoryName(file)!);filesToRead.Add(file);
            }
            var state=TitleText(Lang.Get("FirmwareDesk.FirmwareDesk.5"));results.Children.Add(state);
            var hashes=new HashSet<string>();bool done=false;
            try
            {
                foreach(var file in filesToRead)
                {
                    var hash=await Task.Run(()=>Candidate.Hash(file));
                    hashes.Add(hash);
                    results.Children.Add(Note((Candidate.Describe(hash)??Lang.Get("FirmwareDesk.FirmwareDesk.6"))+"\n"+file+"\nSHA-256   "+hash));
                }
                done=pair?hashes.SetEquals([Candidate.Main,Candidate.Rescue]):hashes.IsSubsetOf([Candidate.Main,Candidate.Rescue]);
            }
            finally{state.Text=done?(pair?Lang.Get("FirmwareDesk.FirmwareDesk.7"):Lang.Get("FirmwareDesk.FirmwareDesk.8")):Lang.Get("FirmwareDesk.FirmwareDesk.9");}
            results.Children.Add(Note(Lang.Get("FirmwareDesk.FirmwareDesk.10")));
        }
        Other.Children.Add(Card(TitleText(Lang.Get("FirmwareDesk.FirmwareDesk.11")),
            Note(Lang.Get("FirmwareDesk.FirmwareDesk.12")),
            Row(ActionButton(Lang.Get("Builder.5"),()=>Visit(1),true),ActionButton(Lang.Get("Builder.2"),()=>Visit(4)),ActionButton(Lang.Get("Builder.Content.3"),()=>Visit(0))),
            ActionButton(Lang.Get("FirmwareDesk.FirmwareDesk.13"),()=>Visit(5))));
        Other.Children.Add(Card(LabelLine(Lang.Get("FirmwareDesk.FirmwareDesk.14"),14,true,0xAD4908),
            TitleText(Lang.Get("FirmwareDesk.FirmwareDesk.15")),
            Note(Lang.Get("FirmwareDesk.FirmwareDesk.16")),
            Columns(Card(TitleText(Lang.Get("FirmwareDesk.FirmwareDesk.17")),Note(Lang.Get("FirmwareDesk.FirmwareDesk.18"))),
                Card(TitleText(Lang.Get("FirmwareDesk.FirmwareDesk.19")),Note(Lang.Get("FirmwareDesk.FirmwareDesk.20")))),
            Row(ActionButton(Lang.Get("FirmwareDesk.FirmwareDesk.21"),()=>Review(true)),ActionButton(Lang.Get("FirmwareDesk.FirmwareDesk.22"),()=>Review(false))),
            Note(Lang.Get("FirmwareDesk.FirmwareDesk.23")),results));

    }
}