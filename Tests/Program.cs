using A7R5Toolbox;
using static A7R5Toolbox.Values;

static void Check(bool ok, string what)
{
    if (!ok) throw new Exception(what);
    Console.WriteLine("通过  " + what);
}

Check(Next("4.09", 1) == "4.10" && Next("4.44", 2) == "4.46", "自动递增");
Check(Problem("4.44", "4.45", "4.46") == null && Problem("4.96", "4.97", "4.98") == null, "正常组合");
Check(Problem("4.44", "4.45", "4.44") != null && Problem("4.97", "4.98", "4.99") != null, "恢复版顺序和预留版本");
Check(!VersionOk("4.5") && !VersionOk(" 4.4") && !VersionOk("4.０４"), "拒绝歧义输入");
FirstInstallChecks.Run(Check);
LanguageChecks.Run(Check);

string Hash(byte[] raw) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(raw));
var original = Filters.Pack(Filters.Defaults());
Check(Hash(original) == "c8777b689e9c37506abbee49a5dc3964d0000e37b27ef033625122eaf5b77e4f", "24 槽与随包文件逐字节一致");
Check(Filters.Unpack(original).SequenceEqual(Filters.Defaults()), "精选槽位导入");
for (int i = 0; i < Filters.Items.Length; i++)
{
    foreach (int at in new[] { 0, 23 })
    {
        var slots = Enumerable.Repeat(-1, 24).ToArray();
        slots[at] = i;
        var data = Filters.Pack(slots);
        if (at == 0 && i >= 24 && Hash(data) != Filters.Items[i].Original) throw new Exception("原配方不匹配 " + i);
        if (!Filters.Unpack(data).SequenceEqual(slots)) throw new Exception("槽位异常");
    }
}
Check(Filters.Items.Length == 407, "407 个新旧配方首尾槽与原始单槽读回");
int compared=0;
for(int i=0;i<Filters.Items.Length;i++)
{
    if(Filters.Items[i].V6 is not string hash) continue;
    var one=Enumerable.Repeat(-1,24).ToArray();one[0]=i;
    var b6=Filters.Pack(one,6,new(){{Filters.Keys[i],Filters.Pt()}});
    if(Hash(b6)!=hash || !Filters.Unpack(b6).SequenceEqual(one))throw new Exception("v6 单槽不符 "+i);
    compared++;
}
Check(compared==250,"248 个 REA 单槽与 2 个 HNCS 重拟合单槽完全一致");
var updated=Filters.Sync(Filters.Defaults(),new());
Check(updated.Changed==19 && updated.Settings.Count==19 && Hash(Filters.Pack(updated.Slots,6,updated.Settings))=="2e9d6c7cfdff025d49aadcbf74ff81b6937a0dbcf251add1927a8bdd907abe3e","精选同步与 REA 编码器一致");
var manualExt=new Dictionary<string,byte[]> {{Filters.Keys[0],new byte[28]}};
var keep=Filters.Sync(Filters.Defaults(),manualExt);
Check(keep.Preserved==1 && keep.Settings[Filters.Keys[keep.Slots[0]]][0]==0 && manualExt.Count==1,"显式模式 0 不被覆盖，原设置不变");
Check(Filters.Sync(keep.Slots,keep.Settings).Changed==0,"重复同步不再改写");
var collision=Filters.Defaults();collision[1]=updated.Slots[0];
try{Filters.Sync(collision,new());throw new Exception("未拦截重复");}catch(InvalidDataException){}
var hassel=Filters.Defaults();hassel[22]=166;hassel[23]=167;
var fitted=Filters.Sync(hassel,new());
Check(Hash(Filters.Pack(fitted.Slots,6,fitted.Settings))=="965cb8eb6a1223a58c466c8f68716de2f5f04d0231dcf2acefdfc4c8b4136e84","哈苏 F23 / F24 与独立输出一致");
original[112] ^= 1;
try { Filters.Unpack(original); throw new Exception("接收了损坏文件"); } catch (InvalidDataException) { }
var board = new FilterBoard();
board.Select(3); board.Move(3, 9);
Check(board.Active == 9 && board.Slots[9] == 3 && board.Slots[3] == 9, "槽位交换");
board.Undo();
Check(board.Active == 3 && board.Slots.SequenceEqual(Filters.Defaults()), "撤销恢复选中位置");
board.Insert = true; board.Move(1, 5);
Check(board.Slots.Take(7).SequenceEqual(new[] { 0, 2, 3, 4, 5, 1, 6 }), "向后插入顺移");
board.Move(5, 1);
Check(board.Slots.SequenceEqual(Filters.Defaults()), "向前插入顺移");
board.Place(7, 4);
Check(board.Slots[4] == 7 && board.Slots[7] == 4 && board.Active == 4, "目录重复项自动交换");
board.Place(167, 9); board.Place(166, 10); board.Select(1); board.Clear();
var filled = board.Slots.Where(i => i >= 0).ToArray();
board.Sort(Arrange.Compact);
Check(board.Slots.Take(23).SequenceEqual(filled) && board.Slots[^1] == -1, "只收拢空位");
board.Select(7); int focus = board.Slots[7];
foreach (var mode in new[] { Arrange.Brand, Arrange.Group, Arrange.Short })
{
    board.Sort(mode);
    var order = board.Slots.Take(23).Select(i => Filters.Items[i]).ToList();
    var names = order.Select(p => mode == Arrange.Brand ? p.Brand : mode == Arrange.Group ? p.Group : p.Short).ToList();
    Check(board.Slots[board.Active] == focus && board.Slots[23] == -1 && names.GroupBy(n => n).All(g => names.LastIndexOf(g.Key) - names.IndexOf(g.Key) + 1 == g.Count()), "排序并保留选中滤镜 " + mode);
}
var dup = Filters.Defaults(); dup[10] = dup[0]; board.Set(dup);
Check(board.Duplicates == 1, "识别重复");
try { Filters.Pack(dup); throw new Exception("重复导出"); } catch (InvalidDataException) { }
board.Dedupe(); Check(board.Slots[10] == -1 && board.Slots[0] == 0, "去重保留最先位置");
Check(Filters.Items.All(i => Preset.Brands.Contains(i.Brand) && i.Title.Length > 0) && Filters.Items[0].Matches(["Fuji", "万能"]) && Filters.Items.Count(i => i.Matches(["Hasselblad"])) == 4, "品牌与多关键词检索");
if(args.Length==2 && args[0]=="--workbench"){
    Check(Problem("4.52","4.60","4.72")==null && Problem("4.52","4.52","4.70")!=null &&
        Problem("4.52","4.60","4.60")!=null && Problem("4.52","4.97","4.99")!=null && Problem("4.96","4.97","4.98")==null,"老机自定义编号、跳号、保留编号与上限");
    var rootDir=args[1];
    var delivery=Path.GetFullPath(Environment.GetEnvironmentVariable("R5_TEST_STANDARD") ?? Path.Combine(rootDir,"standard"));
    var known=Directory.GetFiles(delivery,"BODYDATA.DAT",SearchOption.AllDirectories).Select(Candidate.Hash).ToHashSet();
    Check(known.SetEquals([Candidate.Main,Candidate.Rescue]) && !known.Contains(Candidate.OldRescue) && !known.Contains(Candidate.Superseded),"成品 4.48/4.50 完整读回，拒绝同号旧备用和旧候选");
    var fake=Path.Combine(Path.GetTempPath(),"pair-fixture-"+Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(fake);
    var batchKey=new string('b',32);
    var artifacts=new[]{new{role="main",cam="A",batch=batchKey,folder=fake,baseline="4.48",version="4.60",file="main_4.60/BODYDATA.DAT",sha256=new string('a',64)},new{role="rescue",cam="A",batch=batchKey,folder=fake,baseline="4.44",version="4.72",file="rescue_4.72/BODYDATA.DAT",sha256=new string('b',64)}};
    var local=System.Text.Json.JsonSerializer.SerializeToElement(artifacts).EnumerateArray().ToArray();
    void Fixture(string key)=>File.WriteAllText(Path.Combine(fake,"pair.json"),System.Text.Json.JsonSerializer.Serialize(new{batch=key,plan=new{main="4.60",rescue="4.72"},artifacts}));
    Fixture(batchKey);CardPrep.Pair(local[0],local,"A");Fixture(new string('c',32));
    try{CardPrep.Pair(local[0],local,"A");throw new Exception();}catch(InvalidDataException){}
    Fixture(batchKey);try{CardPrep.Pair(local[0],local,"B");throw new Exception();}catch(InvalidDataException){}
    Check(true,"自定义编号配对，错批次、错机身均拒绝");
    var catalog=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(rootDir,"catalog-check.json"))).RootElement;
    Check(Filters.Keys.Distinct().Count()==407,"配方 ID 唯一");
    foreach(var row in catalog.GetProperty("banks").EnumerateArray()){
        int at=row.GetProperty("start_index").GetInt32();var slots=Enumerable.Range(at,24).ToArray();
        var encoded=Filters.Pack(slots,6);var unpack=Filters.ReadBank(encoded,out var version,out var extra);
        Check(Hash(encoded)==row.GetProperty("v6_neutral_sha256").GetString() && Filters.Pack(unpack,version,extra).SequenceEqual(encoded),"中性 v6 逐字节往返 "+at);
    }
    var ext=new Dictionary<string,byte[]>();var x=new byte[28];x[0]=2;x[3]=2;x[5]=12;x[7]=4;x[8]=19;x[9]=1;x[13]=1;ext[Filters.Keys[0]]=x;
    var y=new byte[28];y[0]=1;y[8]=192;y[15]=3;y[16]=2;ext[Filters.Keys[23]]=y;
    var tuned=Filters.Pack(Filters.Defaults(),6,ext);
    var restored=Filters.ReadBank(tuned,out var v,out var extra2);
    Check(Hash(tuned)=="ccd232490a5c59bb567c54a6cf6b39a4662a5cc532e63f2c68e6d84c21b7120b" && Filters.Pack(restored,v,extra2).SequenceEqual(tuned),"非中性 v6 精确复现");
    x[27]=1;try{Filters.ValidateExtension(x);throw new Exception();}catch(InvalidDataException){}
    foreach(var file in Directory.GetFiles(Path.Combine(rootDir,"Sounds","R5S"),"*.R5S")){
        var b=File.ReadAllBytes(file);var c=SoundClip.Read(Path.GetFileName(file),b);
        if(!c.Encode().SequenceEqual(b))throw new Exception("原件不符");
        if(c.Name.StartsWith("KM")){
            var src=File.ReadAllBytes(Path.Combine(rootDir,"sources","KM","KM-"+int.Parse(c.Name.Substring(2,2))+".wav"));
            var audio=SoundClip.Read("source.wav",src);
            if(!audio.Encode().SequenceEqual(b))throw new Exception("编码不符 "+c.Name);
        }
        c.End/=2;var cut=c.Encode();SoundClip.Read("cut.R5S",cut);
        cut[^1]^=1;try{SoundClip.Read("bad.R5S",cut);throw new Exception();}catch(InvalidDataException){}
    }
    Check(true,"35 个 R5S 十档校验、剪裁和损坏拒绝，23 份 WAV 对照");
    var p=new Dictionary<string,object?>{{"present",true},{"kind","ordinary"},{"model","ILCE-7RM5"},{"observed_product","ILCE-7RM5"},{"pid",3594},{"instance",@"USB\VID_054C&PID_0E0A\TEST"},{"drivers",new[]{"USBSTOR"}},{"interface",null},{"expected_interface",new{number=0}},{"driver_ready",false},{"driver_error","fixture"}};
    ConnectionEvidence See(string svc="USBSTOR",string state="not-ready")=>ConnectionEvidence.Inspect(System.Text.Json.JsonSerializer.SerializeToElement(p),state,_=>svc);
    Check(See().Guide && !See("WINUSB").Guide && !See("usbccgp").Guide && !See("USBSTOR","ready").Guide,"Zadig 仅已核实存储驱动");
    p["driver_ready"]=true;p["interface"]=p["expected_interface"];Check(See("WINUSB","ready").Ready && !See("WINUSB","ready").Guide,"已就绪不推荐替换");
    p["instance"]=@"USB\VID_054C&PID_0E0A&MI_00\TEST";Check(!See("WINUSB","ready").Ready&&!See().Guide,"复合节点停止");
    return;
}
if (args.Length == 0) return;
if (args.Length == 2 && args[0] == "--test-operation")
{
    try { using var operation = OperationLease.Acquire(args[1]); Environment.ExitCode = 0; }
    catch (IOException e) when (e.InnerException is IOException) { Environment.ExitCode = 42; }
    return;
}
var root = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, ".test-" + Guid.NewGuid().ToString("N"))).FullName;
try
{
    // All files below are disposable local fixtures. No USB, card enumeration or camera is involved.
    static bool Reject(Action op)
    {
        try { op(); return false; }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return true; }
    }
    StatusChecks.Run(Check);
    BackupFailureChecks.Run(Check);
    BackupIntegrityChecks.Run(Check);
    var sourceA = Directory.CreateDirectory(Path.Combine(root,"原厂 R5")).FullName;
    var sourceB = Directory.CreateDirectory(Path.Combine(root,"原厂 CR")).FullName;
    var datA = Path.Combine(sourceA,"BODYDATA.DAT");
    var datB = Path.Combine(sourceB,"BODYDATA.DAT");
    File.WriteAllText(datA,"bad firmware");
    File.WriteAllText(datB,"test only");
    File.WriteAllText(Path.Combine(sourceA,"BODYDATA.DAT.part"),"not complete");
    Check(Firmware.ResolveInputs([datA,datB]).SequenceEqual(new[]{datA,datB}),"同名 DAT 可从两个目录直接导入");
    Check(Firmware.ResolveInputs([sourceB,sourceA]).SequenceEqual(new[]{datB,datA}),"两个文件夹按输入顺序提取同名 DAT，忽略未完成下载");
    Check(Firmware.ResolveInputs([sourceA,datB]).SequenceEqual(new[]{datA,datB}),"混合拖入文件夹和文件");
    Check(Reject(() => Firmware.ResolveInputs([root])),"不遍历子目录找固件");
    Check(Reject(() => Firmware.ResolveInputs([])) && Reject(() => Firmware.ResolveInputs([""])),"空列表、无路径的拖放有明确反馈");
    var renamed = Path.Combine(sourceA,"BODYDATA (1).dat");
    File.WriteAllText(renamed,"bad firmware");
    Check(Firmware.ResolveInputs([sourceA]).ToHashSet().SetEquals([datA,renamed]),"同目录两份 DAT 兼容下载自动改名");
    Check(Reject(() => Firmware.ResolveInputs([sourceA,sourceB])) && Reject(() => Firmware.ResolveInputs([datA,datB,renamed])),"不从三个候选中猜测用户要选的固件");
    Check(Reject(() => Firmware.Identify(datA).GetAwaiter().GetResult()),"拖入文件夹不跳过固件内容校验");
    var runtime = new InstallRuntime(Path.Combine(root,"runtime"));
    string invalidZip = Path.Combine(root,"bad.zip");
    File.WriteAllText(invalidZip,"bad");
    try {await runtime.Acquire(invalidZip,null,CancellationToken.None);throw new Exception("Bad zip");}
    catch(InvalidDataException) { Check(!runtime.Installed,"错误组件未部署"); }
    var v1 = Directory.CreateDirectory(Path.Combine(root,"runtime","InstallRuntime","v1.0")).FullName;
    var previousFile = Path.Combine(v1,"keep.txt");
    File.WriteAllText(previousFile,"old");
    Check(runtime.Exists && !runtime.Installed,"空目录不会显示为已获取");
    try {await runtime.Acquire(invalidZip,null,CancellationToken.None,true);throw new Exception("Bad repair");}
    catch(InvalidDataException) {Check(File.ReadAllText(previousFile)=="old","错误修复包保留原目录");}
    Check(InstallRuntime.BundledArchive(root) == null, "缺少随包组件时不自动下载");
    var bundled = args.Length > 1 ? InstallRuntime.BundledArchive(Path.GetDirectoryName(args[1])!) : null;
    if (args.Length>2 || bundled!=null)
    {
        if (args.Length == 2) Check(File.Exists(bundled),"发行包自动发现原版 ZIP");
        await runtime.Acquire(args.Length>2 ? args[2] : bundled,null,CancellationToken.None,true);
        Check(runtime.Installed && File.ReadAllText(Path.Combine(Directory.GetDirectories(
            Path.GetDirectoryName(v1)!,"previous-*").Single(),"keep.txt"))=="old", "修复组件并保留原目录");
        runtime.Verify();
        Check(File.Exists(runtime.Python) && !File.Exists(Path.Combine(runtime.AppDir,"A7R5 Studio.exe")), "只提取无窗口引擎");
        var nativeFlow = new InstallFlow(Path.Combine(root,"runtime"),
            Path.Combine(Path.GetDirectoryName(args[1])!,"InstallBackend","backend.py"));
        var hostCheck = await nativeFlow.Run("info",_=>{});
        Check(hostCheck.GetProperty("task_complete").GetBoolean() && !hostCheck.GetProperty("device_IO").GetBoolean(),
            "真实独立进程主机自检，不访问相机");
    }
    var interruptedFlow = new InstallFlow(Path.Combine(root,"continuity"), "not-used.py");
    async Task<int> Peer()
    {
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
            { UseShellExecute=false, CreateNoWindow=true };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(InstallFlow).Assembly.Location);
        start.ArgumentList.Add("--test-operation"); start.ArgumentList.Add(Path.Combine(root,"continuity"));
        using var other = System.Diagnostics.Process.Start(start)!;
        await other.WaitForExitAsync();
        return other.ExitCode;
    }
    using (interruptedFlow.Reserve())
        Check(await Peer()==42,"跨进程互斥覆盖管理员确认之前");
    Check(await Peer()==0,"任务退出后独占权自动释放");
    string pending = Path.Combine(interruptedFlow.Tasks, "20261216-120000-pending");
    Directory.CreateDirectory(Path.Combine(pending,"STARTED"));
    File.WriteAllText(Path.Combine(pending,"request.json"),"{\"action\":\"install\"}");
    File.WriteAllText(Path.Combine(pending,"summary.json"),"{\"task_complete\":false,\"device_IO\":true}");
    string latestInfo=Path.Combine(interruptedFlow.Tasks,"20261216-121000-info");
    Directory.CreateDirectory(latestInfo);
    File.WriteAllText(Path.Combine(latestInfo,"request.json"),"{\"action\":\"info\"}");
    Check(interruptedFlow.Interrupted,"运行组件自检不会掩盖未完成的机身任务");
    File.WriteAllText(Path.Combine(pending,"summary.json"),"""{"state":"prepared","task_complete":true,"device_IO":true,"can_replug":true}""");
    Check(!interruptedFlow.Interrupted,"已完成任务允许后续正常操作");
    string damaged = Path.Combine(interruptedFlow.Tasks,"20261216-130000-damaged");
    Directory.CreateDirectory(Path.Combine(damaged,"STARTED"));
    File.WriteAllText(Path.Combine(damaged,"request.json"),"{");
    Check(interruptedFlow.Interrupted,"损坏的已启动任务不导致页面崩溃");
    var flow = new InstallFlow(Path.Combine(root,"profile"),"unused");
    var folder = Directory.CreateDirectory(Path.Combine(flow.Tasks,"20261216-120000-00112233")).FullName;
    Directory.CreateDirectory(Path.Combine(folder,"STARTED"));
    File.WriteAllText(Path.Combine(folder,"request.json"),"""{"action":"install"}""");
    var final = Path.Combine(folder,"summary.json");
    File.WriteAllText(final,"""{"stage":"backup","device_IO":true,"task_complete":false}""");
    var native = Directory.CreateDirectory(Path.Combine(folder,"backup")).FullName;
    var nativeResult = Path.Combine(native,"result.json");
    File.WriteAllText(nativeResult,"""{"kind":"backup","device_IO":false,"task_complete":false,"can_replug":true}""");
    Check(!flow.Interrupted,"0.8.0 明确未开始备份的原始回执可消除误锁");
    Directory.CreateDirectory(Path.Combine(native,"ATTEMPT_LOCK"));
    Check(flow.Interrupted,"有尝试痕迹且材料矛盾时仍暂停");
    File.WriteAllText(final,"""{"state":"not-started","stage":"backup","device_IO":false,"task_complete":false,"can_replug":true}""");
    Check(flow.Interrupted, "摘要称未启动但备份有尝试记录时仍暂停");
    File.WriteAllText(final,"""{"stage":"preflight","device_IO":false,"task_complete":false}""");
    Check(flow.Interrupted, "预检失败摘要不能掩盖真实备份痕迹");
    Directory.Delete(Path.Combine(folder,"STARTED"));
    Check(flow.Interrupted, "启动标记丢失不会清除已发生的备份");
    Directory.CreateDirectory(Path.Combine(folder,"STARTED"));
    const string fileError = "FileResultError: 读取文件失败：元数据查询失败，不能据此判断文件不存在（0x10000006）；路径：/etc/ld.so.preload";
    InstallJob FailedBackup(string upload, string cleanup, int? count, bool saved=false, string failure=fileError)
    {
        File.WriteAllText(final, System.Text.Json.JsonSerializer.Serialize(new {
            stage="backup", state="incomplete", device_IO=true, task_complete=false, can_replug=false,
            message="备份未完成，未进入写入。" + failure }));
        File.WriteAllText(nativeResult, System.Text.Json.JsonSerializer.Serialize(new {
            kind="backup", device_IO=true, task_complete=false, can_replug=false, backup_complete=saved,
            report=new { failure, upload_stage=upload, capture_cleanup_state=cleanup,
                fixed_writes_attempted=count, backup_persisted=saved, failure_traceback="不应展示的路径" }}));
        return flow.Records().Single();
    }
    var early = FailedBackup("not_started","not_started",0);
    Check(early.Unresolved && !early.HasBackup && early.Message.Contains("备份前检查") && early.Feedback != null
        && !early.Message.Contains("不应展示") && flow.Interrupted,"预加载读取失败时区分备份前检查，不把失败回执当成备份");
    Check(FailedBackup("complete","not_started",2).Message.Contains("备份后复核"),"同一读取错误可发生在备份复核");
    var cleanupFailed = FailedBackup("complete","failed",4,true);
    Check(cleanupFailed.Unresolved && !cleanupFailed.HasBackup && cleanupFailed.Message.Contains("备份清理"),
        "清理失败时保留现场，已有副本不等于完整任务");
    Check(FailedBackup("not_started","not_started",null).Message.StartsWith("备份流程") && flow.Interrupted,
        "计数缺失时不推断备份前停止");
    Check(FailedBackup("not_started","not_started",0,false,fileError.Replace("ld.so.preload","other"))
        .Message.EndsWith("/etc/other"), "同码其他文件保留原诊断");
    File.WriteAllText(final,"""{"stage":"recovery","state":"connection-uncertain","task_complete":false,"device_IO":true}""");
    Check(Reject(()=>flow.RequireClear("一号")) && flow.Blocked("二号"),"未关联机身的异常不能被日常卡刷跳过");
    flow.Records().Single().Associate("一号");
    Check(flow.Blocked("一号") && !flow.Blocked("二号") && flow.Interrupted,"关联后只暂停受影响机身");
    File.WriteAllText(final,"""{"stage":"continuity","state":"stopped-before-write","device_IO":true,"task_complete":false,"can_replug":true,"USB_recovered":true}""");
    Check(flow.Blocked("一号"),"写入前停止与原始备份失败回执相矛盾时仍暂停");
    File.WriteAllText(nativeResult,"""{"kind":"backup","device_IO":true,"simulation":false,"task_complete":true,"can_replug":true,"backup_complete":true,"USB_recovered":true}""");
    Check(!flow.Blocked("一号"),"已安全退出的写入前中止不锁死");
    File.WriteAllText(final,"""{"stage":"continuity","task_complete":false,"device_IO":true}""");
    Check(!flow.Blocked("一号"),"旧版无退出字段时保留已核实的原始安全退出结果");
    File.WriteAllText(final,"""{"stage":"continuity","task_complete":false,"device_IO":true,"USB_recovered":false}""");
    Check(flow.Blocked("一号"),"明确未恢复普通 USB 时不套用旧版退出规则");
    File.WriteAllText(final,"""{"stage":"continuity","state":"stopped-before-write","device_IO":true,"task_complete":false,"can_replug":true,"USB_recovered":true}""");
    Directory.CreateDirectory(Path.Combine(folder,"update"));
    Check(flow.Blocked("一号"),"写入目录与写入前停止回执矛盾时保护现场");
    File.WriteAllText(final,"""{"state":"incomplete","stage":"update","task_complete":false,"device_IO":false,"write_result_unknown":true}""");
    Check(Reject(()=>flow.RequireClear("一号")),"写入未知优先于错误的未操作标记");
    var setup = args.Length > 1 ? new SetupClient(args[1]) : null;
    static async Task<bool> Rejected(Task<System.Text.Json.JsonElement> op)
    {
        try { await op; return false; }
        catch (InvalidDataException) { return true; }
        catch (IOException) { return true; }
    }
    if (setup != null)
    {
        var info = await setup.Info();
        Check(info.GetProperty("worker").GetString() == "A7R5Setup" && info.GetProperty("readOnly").GetBoolean(),
            "后台进程握手只读，不查询设备");
        Check(await Rejected(new SetupClient(Path.Combine(root, "missing.exe")).Info()), "后端缺失时明确失败");
        Check(await Rejected(setup.List("relative")), "拒绝相对路径");
    }
    var work = Directory.CreateDirectory(Path.Combine(root, "tasks")).FullName;
    var backup = Directory.CreateDirectory(Path.Combine(work, "20261216-101000-trust-backup")).FullName;
    var job = Directory.CreateDirectory(Path.Combine(work, "20261216-101300-trust")).FullName;
    Directory.CreateDirectory(Path.Combine(work, "20261216-101400-firmware"));
    Check(StudioReceipt.Jobs(root).SequenceEqual(new[] { job, backup }) &&
          StudioReceipt.Jobs(job).SequenceEqual(new[] { job }), "识别任务目录，按时间倒序分开备份与准备");
    Check(Reject(() => StudioReceipt.CheckJob(job)), "缺少最终回执不跳过");
    string result = Path.Combine(job, "result.json");
    void Receipt(bool done, bool real, bool simulated, bool readback, bool allow, bool force = false) =>
        File.WriteAllText(result, System.Text.Json.JsonSerializer.Serialize(new {
            kind="update", task_complete=done, device_IO=real, simulation=simulated, can_replug=allow,
            force_install=force, report=new {complete_partition_readback_verified=readback} }));
    Receipt(true,true,false,true,true);
    Check(StudioReceipt.CheckJob(job) == StudioStep.Prepared, "读取常规准备完成回执");
    if (setup != null)
    {
        var nested = Path.Combine(root, "既有任务 & 记录","A7R5-Studio","A7R5Studio","tasks");
        var old = Directory.CreateDirectory(Path.Combine(nested, "20261215-180000-trust")).FullName;
        var newest = Directory.CreateDirectory(Path.Combine(nested, "20261216-114422-trust")).FullName;
        File.Copy(result, Path.Combine(old, "result.json"));
        string top = Path.Combine(root, "既有任务 & 记录");
        var listing = await setup.List(top);
        Check(listing.GetProperty("total").GetInt32() == 2 && listing.GetProperty("jobs")[0].GetString() == Path.GetFileName(newest),
            "进程间中文目录与最新任务排序");
        Check(await Rejected(setup.Check(top, Path.GetFileName(newest))), "最新任务不明时不回退旧成功结果");
        var previousTask = await setup.Check(top, Path.GetFileName(old));
        Check(!previousTask.GetProperty("latest").GetBoolean() && previousTask.GetProperty("state").GetString() == "report",
            "历史结果只显示回执状态");
        Check(await Rejected(setup.Check(top, "../" + Path.GetFileName(old))), "拒绝把任务名作为任意文件路径");
        File.WriteAllText(Path.Combine(newest,"result.json"),"{");
        Check(await Rejected(setup.Check(top, Path.GetFileName(newest))), "回执截断不返回成功");
        var second = Directory.CreateDirectory(Path.Combine(top, "tasks", Path.GetFileName(old))).FullName;
        File.Copy(result, Path.Combine(second,"result.json"));
        Check(await Rejected(setup.Check(top,Path.GetFileName(old))), "两个同名任务不混用");
    }
    foreach (var args5 in new[] { (false,true,false,true,true,false), (true,true,true,true,true,false),
        (true,false,false,true,true,false), (true,true,false,false,true,false),
        (true,true,false,true,false,false), (true,true,false,true,true,true) })
    {
        Receipt(args5.Item1,args5.Item2,args5.Item3,args5.Item4,args5.Item5,args5.Item6);
        Check(Reject(() => StudioReceipt.CheckJob(job)), "不完整、模拟或非标准回执 " + args5);
    }
    string raw = Path.Combine(Directory.CreateDirectory(Path.Combine(backup, "session")).FullName,"partition1.logical.bin");
    using(var stream=File.Create(raw)) stream.SetLength(25_100_288);
    static string Digest(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
    }
    var sha = Digest(raw);
    void BackupResult(string state, string relative = "session/partition1.logical.bin") =>
        File.WriteAllText(Path.Combine(backup,"result.json"), System.Text.Json.JsonSerializer.Serialize(new {
            kind="backup",task_complete=true,device_IO=true,simulation=false,can_replug=true,
            backup_complete=true,backup_relative=relative,backup_sha256=sha,trust_state=state,report=new{capture_verified=true} }));
    BackupResult("original");
    File.Copy(result,Path.Combine(folder,"update","result.json"));
    File.Copy(Path.Combine(backup,"result.json"),nativeResult,true);
    var ownFile = Path.Combine(Directory.CreateDirectory(Path.Combine(native,"session")).FullName,"partition1.logical.bin");
    File.Copy(raw,ownFile);
    var own=flow.Records().Single();
    Check(own.HasBackup && own.VerifyBackup()==StudioStep.Backup && flow.Blocked("一号"),"单独核对新任务备份不会清除未知写入");
    using(var stream=File.OpenWrite(ownFile)) stream.WriteByte(1);
    Check(Reject(()=>own.VerifyBackup()),"工具箱原生任务能检出备份损坏");
    if (setup != null)
    {
        var good = await setup.Check(work,Path.GetFileName(backup));
        Check(good.GetProperty("state").GetString() == "backup" && !good.ToString().Contains(sha), "后台核对备份，不返回摘要与机身资料");
    }
    Check(StudioReceipt.CheckJob(backup) == StudioStep.Backup,"备份完整不等于安装完成");
    BackupResult("installed");
    Check(StudioReceipt.CheckJob(backup) == StudioStep.AlreadyPrepared,"已有改动的备份单独标明");
    BackupResult("original","../session/partition1.logical.bin");
    Check(Reject(() => StudioReceipt.CheckJob(backup)), "拒绝外部回执中的相对路径跳转");
    BackupResult("original");
    using(var stream=File.OpenWrite(raw)) stream.WriteByte(1);
    Check(Reject(() => StudioReceipt.CheckJob(backup)), "备份单字节损坏被检出");
    if (setup != null) Check(await Rejected(setup.Check(work,Path.GetFileName(backup))), "后端拒绝受损备份");
    string testdir = Directory.CreateDirectory(Path.Combine(root,"mock-card")).FullName;
    string testfile = Path.Combine(root,"sample.dat");
    string oncard = Path.Combine(testdir,"BODYDATA.DAT");
    File.WriteAllText(testfile,"Test fixture only");
    string digest = Digest(testfile);
    Check(Reject(() => CardPrep.CheckDrive(testdir)),"拒绝把本地子目录当作卡根目录");
    Check(Reject(() => CardPrep.CopyOrVerify(testfile,testdir,digest,false)) && !File.Exists(oncard), "只读检查不会新建文件");
    Check(Reject(() => CardPrep.CopyOrVerify(testfile,testdir,sha,true)) && !File.Exists(oncard), "失败不发布 DAT");
    string extra=Path.Combine(testdir,"BODYDATA (1).DAT");
    File.WriteAllText(extra,"old");
    Check(Reject(() => CardPrep.CopyOrVerify(testfile,testdir,digest,true)) && File.ReadAllText(extra)=="old", "卡根目录重名副本拦截");
    File.Delete(extra);
    Check(CardPrep.CopyOrVerify(testfile,testdir,digest,true) && Digest(oncard)==digest,"临时文件读回一致再改名");
    Check(!CardPrep.CopyOrVerify(testfile,testdir,digest,true) && !CardPrep.CopyOrVerify(testfile,testdir,digest,false),"已存在一致文件不重写");
    File.WriteAllText(oncard,"untouched");
    Check(Reject(() => CardPrep.CopyOrVerify(testfile,testdir,digest,true)) && File.ReadAllText(oncard)=="untouched","已有不同文件不覆盖");
    System.Text.Json.JsonElement P(string role="main",string baseline="4.48",string version="4.45",string status="generated") =>
        System.Text.Json.JsonSerializer.SerializeToElement(new { role,baseline,version,status,folder=root,sha256=digest,bytes=754525608 });
    Check(CardPrep.Problem(P(baseline:"4.47"),"4.44",false)!=null && Reject(()=>CardPrep.Match(P(), P(baseline:"4.47"))),"旧基线仅查阅");
    CardPrep.Match(P(),P());
    Check(CardPrep.Problem(P(),"4.44",false)==null && CardPrep.Problem(P(status:"copied"),"4.44",false)==null,"全功能包与拷贝后继续");
    Check(CardPrep.Problem(P("rescue"),"4.44",false)!=null && Reject(() => CardPrep.Match(P(),P("rescue"))),"恢复包不能混入日常更新");
    Check(Enumerable.Range(0,15).All(i=>CardPrep.Problem(P(baseline:$"4.44-M{i:00}"),"4.44",false)!=null),"15 种实验组合均不提供复制");
    Check(CardPrep.Problem(P(),"4.45",false)!=null && CardPrep.Problem(P(),"4.44",true)!=null &&
        CardPrep.Problem(P(status:"installed"),"4.44",false)!=null && Reject(()=>CardPrep.Match(P(), P(version:"4.46"))), "版本不符或待核实不继续");
    var client = new CoreClient(args[0], Path.Combine(root, "模拟记录.db"));
    const string camera = "--camera=外拍 & 测试相机";
    var item = await client.Call(["profile", camera, "--current", "4.44"]);
    Check(item.TextOf("current") == "4.44", "中文与特殊字符");
    var planned = await client.Call(["plan", camera, "--target", "auto"]);
    Check(planned.TextOf("main") == "4.45" && planned.TextOf("rescue") == "4.46", "与核心版本建议一致");
    bool rejected = false;
    var standard=await client.Call(["plan",camera,"--target","release"]);
    Check(standard.TextOf("main")=="4.48" && standard.TextOf("rescue")=="4.50","标准编号");
    try { await client.Call(["plan", camera, "--target", "4.44"]); }
    catch (InvalidOperationException ex) { rejected = ex.Message.Contains("高于"); }
    Check(rejected, "核心错误显示");
    string signal = Path.Combine(root, "stop");
    File.WriteAllText(signal, "");
    bool cancelled = false;
    try { await client.Make(camera[9..], "4.44", "4.45", "4.46", "a.dat", "b.dat", root, signal, _ => { }); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled && (await client.Call(["history", camera])).GetProperty("packages").GetArrayLength() == 0, "取消后没有生成记录");
    var export = Path.Combine(root, "导出.json");
    await client.Call(["export", camera, export]);
    var other = new CoreClient(args[0], Path.Combine(root, "导入.db"));
    var imported = await other.Call(["import", export]);
    Check(imported.TextOf("current") == "4.44" && imported.TextOf("name") == camera[9..], "记录导出与导入");
    bool conflict = false;
    try { await other.Call(["import", export]); }
    catch (InvalidOperationException ex) { conflict = ex.Message.Contains("同名"); }
    Check(conflict, "保留同名记录");
    var pendingJson=Path.Combine(root,"待核实.json");
    string batch = new string('a',32);
    File.WriteAllText(pendingJson, System.Text.Json.JsonSerializer.Serialize(new {
        schema=1, camera=new { name="试验",current="4.44",origin="模拟" }, events=Array.Empty<object>(),
        packages=new[]{new{cam="试验",batch,role="main",version="4.45",status="installed",baseline="4.44",sha256=new string('0',64)}}
    }));
    await client.Call(["import",pendingJson]);
    bool blocked=false;
    try {await client.Call(["plan","--camera=试验"]); }
    catch(InvalidOperationException e) {blocked=e.Message.Contains("待核实");}
    Check(blocked,"待核实期间规划和生成均暂停");
    var corrected=await client.Call(["record","--camera=试验","--batch",batch,"--role","main","--status","unchanged","--observed","4.44"]);
    Check(corrected.TextOf("current")=="4.44" && (await client.Call(["plan","--camera=试验"])).TextOf("main")=="4.45",
        "未生效后原版本可再次规划");
}
finally { Directory.Delete(root, true); }
