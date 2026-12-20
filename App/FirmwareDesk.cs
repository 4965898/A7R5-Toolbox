using Microsoft.UI.Xaml.Controls;
namespace A7R5Toolbox;
public sealed partial class MainWindow
{
    private void FirmwareDesk()
    {
        Header("固件方案","先核对用途和内容。显示编号可以自定义，同号文件的用途可能完全不同。");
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
                if(children.Length>100)throw new InvalidDataException("子目录过多，请选择本批交付目录。");
                foreach(var child in children)
                {
                    if(File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))continue;
                    var file=Path.Combine(child,"BODYDATA.DAT");if(File.Exists(file))filesToRead.Add(file);
                }
                if(filesToRead.Count!=2)throw new InvalidDataException("请选择只含两份成品子目录的本批交付目录，或分别检查单个文件。");
            }
            else
            {
                if(await SelectFile(".dat") is not string file)return;
                LocalFolder(Path.GetDirectoryName(file)!);filesToRead.Add(file);
            }
            var state=TitleText("正在读取文件并计算摘要…");results.Children.Add(state);
            var hashes=new HashSet<string>();bool done=false;
            try
            {
                foreach(var file in filesToRead)
                {
                    var hash=await Task.Run(()=>Candidate.Hash(file));
                    hashes.Add(hash);
                    results.Children.Add(Note((Candidate.Describe(hash)??"与登记的成品均不一致")+"\n"+file+"\nSHA-256   "+hash));
                }
                done=pair?hashes.SetEquals([Candidate.Main,Candidate.Rescue]):hashes.IsSubsetOf([Candidate.Main,Candidate.Rescue]);
            }
            finally{state.Text=done?(pair?"本批两份成品均匹配":"所选文件与本批成品匹配"):"未通过本批核对，请勿混用";}
            results.Children.Add(Note("此结果只对所选文件生效。没有判断机身可安装性，也没有更新本机记录。"));
        }
        Other.Children.Add(Card(TitleText("从两份官方原件生成"),
            Note("选择 A7R V 4.00 与 A7CR 2.01。支持标准编号、自动递增或自定义编号。两份成品只保存在电脑上。"),
            Row(ActionButton("生成固件",()=>Visit(1),true),ActionButton("本地记录",()=>Visit(4)),ActionButton("首次准备与写卡",()=>Visit(0))),
            ActionButton("按用途与显示编号校验 DAT",()=>Visit(5))));
        Other.Children.Add(Card(LabelLine("标准编号    /    核对原始参考文件",14,true,0xAD4908),
            TitleText("4.48 功能包    +    4.50 备用"),
            Note("修复 FL2、FL3 花屏、快门声切换及画幅标记。保留 v6 滤镜，无机内 Ultra HDR。备用包仅在需要时使用，不是原厂系统。"),
            Columns(Card(TitleText("4.48    ·    功能内容 4.48"),Note("81b13f73…    /    旧 4.48 的 4cd0e757… 是备用包，16337a74… 是旧候选。")),
                Card(TitleText("4.50    ·    备用内容 4.44"),Note("de9f8150…    /    仅供备用。请勿在功能包后接着安装。"))),
            Row(ActionButton("核对本批目录",()=>Review(true)),ActionButton("识别单个 DAT",()=>Review(false))),
            Note("选择两个成品文件夹的共同上级目录，或选单个 DAT。仅匹配标准编号。自定义编号请用上方的 DAT 校验。"),results));

    }
}