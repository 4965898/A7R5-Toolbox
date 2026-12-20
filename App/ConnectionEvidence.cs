using System.Text.Json;
using System.Text.RegularExpressions;
namespace A7R5Toolbox;
internal sealed record ConnectionEvidence(bool Ready, bool Guide, string Status, string Evidence)
{
    public static ConnectionEvidence Inspect(JsonElement? snapshot,string state,Func<string,string?> service)
    {
        ConnectionEvidence Stop(string label,string why)=>new(false,false,label,why+"。请勿尝试替换其他接口的驱动。");
        if(snapshot is not JsonElement p || p.ValueKind!=JsonValueKind.Object)
            return Stop("缺少本次结果","请核对数据线和 USB 模式后重新检查");
        string Field(string k)=>p.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()?.Trim()??"":"";
        bool Is(string k,JsonValueKind expected)=>p.TryGetProperty(k,out var v)&&v.ValueKind==expected;
        if(Is("present",JsonValueKind.False))return Stop("没有检测到相机","确认开机，选择 USB 海量存储器并用数据线直连");
        if(!Is("present",JsonValueKind.True)||Field("kind")!="ordinary"||Field("model")!="ILCE-7RM5"||
            Field("observed_product")!="ILCE-7RM5"||!p.TryGetProperty("pid",out var pid)||pid.ValueKind!=JsonValueKind.Number||!pid.TryGetInt32(out var id)||id!=0xe0a)
            return Stop("机型或模式无法核实","只保留一台 A7R V，使用海量存储器模式");
        var instance=Field("instance");
        if(!Regex.IsMatch(instance,@"\AUSB\\VID_054C&PID_0E0A\\[A-Za-z0-9_.&-]+\z",RegexOptions.IgnoreCase))
            return Stop("设备节点无法核实","不支持复合接口或缺少标识的设备");
        var driver=service(instance)?.Trim().ToUpperInvariant();
        var proof="ILCE-7RM5    /    USB 054C : 0E0A    /    独立节点，无 MI 后缀    /    "+(driver is "USBSTOR" or "WINUSB"?driver:"服务未核实");
        if(state=="ready" && Is("driver_ready",JsonValueKind.True) && driver=="WINUSB" &&
            Is("interface",JsonValueKind.Object) && Is("expected_interface",JsonValueKind.Object) &&
            JsonElement.DeepEquals(p.GetProperty("interface"),p.GetProperty("expected_interface")))
            return new(true,false,"连接检查通过",proof+"。只确认本次通信，未写入机身。");
        if(driver=="WINUSB")return Stop("已有 WinUSB，通信未通过",proof+"。保留错误记录并检查模式和连接");
        if(state=="not-ready" && Is("driver_ready",JsonValueKind.False) && Is("interface",JsonValueKind.Null)
            && Is("expected_interface",JsonValueKind.Object) && Field("driver_error").Length>0 && driver=="USBSTOR"
            && Is("drivers",JsonValueKind.Array) && p.GetProperty("drivers").GetArrayLength()>0
            && p.GetProperty("drivers").EnumerateArray().Any(x=>x.ValueKind==JsonValueKind.String && string.Equals(x.GetString(),"USBSTOR",StringComparison.OrdinalIgnoreCase))
            && p.GetProperty("drivers").EnumerateArray().All(x=>x.ValueKind==JsonValueKind.String && x.GetString()?.ToUpperInvariant() is "USBSTOR" or "DISK" or "VOLUME" or "PARTMGR" or "WUDFRD" or "WPDFS"))
            return new(false,true,"当前为存储驱动，描述符读取失败",proof+"。如需首次准备，请逐项核对下方图示。");
        return Stop("接口信息不足或不一致",proof+"。无法判断是否需要更改驱动");
    }
}
