using System.Text.Json;
using System.Text.RegularExpressions;
namespace A7R5Toolbox;
internal sealed record ConnectionEvidence(bool Ready, bool Guide, string Status, string Evidence)
{
    public static ConnectionEvidence Inspect(JsonElement? snapshot,string state,Func<string,string?> service,string? message=null)
    {
        ConnectionEvidence Stop(string label,string why)=>new(false,false,label,why+Lang.Get("ConnectionEvidence.Inspect.1"));
        // A preflight refusal has a summary but no probe.json. Never promote a message
        // to evidence of identity or display untrusted paths/serials from the engine.
        if(snapshot is not JsonElement p || p.ValueKind!=JsonValueKind.Object)
        {
            string reason = message is { Length: <= 1024 } ? message.Trim() : "";
            if(reason.StartsWith("仅支持A7R5", StringComparison.Ordinal))
            {
                string name = string.Concat(reason.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
                if(name.Contains("USB大容量存储设备") || name.Contains("USB大量儲存裝置") ||
                    name.Contains("USB大容量儲存裝置") || name.Contains("USBMASSSTORAGEDEVICE") || name.Contains("USB大容量記憶装置"))
                    return Stop(Lang.Get("Connection.Generic"), Lang.Get("Connection.GenericTip"));
                return Stop(Lang.Get("ConnectionEvidence.Inspect.6"), Lang.Get("ConnectionEvidence.Inspect.7"));
            }
            if(reason.StartsWith("请只连接一台", StringComparison.Ordinal))
                return Stop(Lang.Get("Connection.Multiple"), Lang.Get("ConnectionEvidence.Inspect.7"));
            if(reason.StartsWith("当前USB模式未适配", StringComparison.Ordinal))
                return Stop(Lang.Get("Connection.Mode"), Lang.Get("ConnectionEvidence.Inspect.5"));
            if(reason.StartsWith("USB端口", StringComparison.Ordinal) || reason.StartsWith("USB位置", StringComparison.Ordinal))
                return Stop(Lang.Get("Connection.Port"), Lang.Get("Connection.PortTip"));
            if(reason.Contains("WinError 5]",StringComparison.OrdinalIgnoreCase) || reason.Contains("拒绝访问") ||
                reason.Contains("Permission denied",StringComparison.OrdinalIgnoreCase) || reason.Contains("Access is denied",StringComparison.OrdinalIgnoreCase))
                return Stop(Lang.Get("Connection.Access"), Lang.Get("ConnectionEvidence.Inspect.3"));
            if(reason.Contains("libusb",StringComparison.OrdinalIgnoreCase))
                return Stop(Lang.Get("Connection.Runtime"), Lang.Get("Connection.RuntimeTip"));
            if(reason.StartsWith("另一次首次准备", StringComparison.Ordinal))
                return Stop(Lang.Get("InstallPage.InstallPage.45"), Lang.Get("ConnectionEvidence.Inspect.3"));
            return Stop(Lang.Get("ConnectionEvidence.Inspect.2"),Lang.Get("ConnectionEvidence.Inspect.3"));
        }
        string Field(string k)=>p.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()?.Trim()??"":"";
        bool Is(string k,JsonValueKind expected)=>p.TryGetProperty(k,out var v)&&v.ValueKind==expected;
        if(Is("present",JsonValueKind.False))return Stop(Lang.Get("ConnectionEvidence.Inspect.4"),Lang.Get("ConnectionEvidence.Inspect.5"));
        if(!Is("present",JsonValueKind.True)||Field("kind")!="ordinary"||Field("model")!="ILCE-7RM5"||
            Field("observed_product")!="ILCE-7RM5"||!p.TryGetProperty("pid",out var pid)||pid.ValueKind!=JsonValueKind.Number||!pid.TryGetInt32(out var id)||id!=0xe0a)
            return Stop(Lang.Get("ConnectionEvidence.Inspect.6"),Lang.Get("ConnectionEvidence.Inspect.7"));
        var instance=Field("instance");
        if(!Regex.IsMatch(instance,@"\AUSB\\VID_054C&PID_0E0A\\[A-Za-z0-9_.&-]+\z",RegexOptions.IgnoreCase))
            return Stop(Lang.Get("ConnectionEvidence.Inspect.8"),Lang.Get("ConnectionEvidence.Inspect.9"));
        var driver=service(instance)?.Trim().ToUpperInvariant();
        bool usable = driver is "WINUSB" or "LIBUSBK" or "LIBUSB0";
        var proof=Lang.Get("ConnectionEvidence.Inspect.10")+(driver is "USBSTOR" || usable?driver:Lang.Get("ConnectionEvidence.Inspect.11"));
        if(state=="ready" && Is("driver_ready",JsonValueKind.True) && usable &&
            Is("interface",JsonValueKind.Object) && Is("expected_interface",JsonValueKind.Object) &&
            JsonElement.DeepEquals(p.GetProperty("interface"),p.GetProperty("expected_interface")))
            return new(true,false,Lang.Get("ConnectionEvidence.Inspect.12"),proof+Lang.Get("ConnectionEvidence.Inspect.13"));
        if(usable)return Stop(Lang.Get("ConnectionEvidence.Inspect.14"),proof+Lang.Get("ConnectionEvidence.Inspect.15"));
        if(state=="not-ready" && Is("driver_ready",JsonValueKind.False) && Is("interface",JsonValueKind.Null)
            && Is("expected_interface",JsonValueKind.Object) && Field("driver_error").Length>0 && driver=="USBSTOR"
            && Is("drivers",JsonValueKind.Array) && p.GetProperty("drivers").GetArrayLength()>0
            && p.GetProperty("drivers").EnumerateArray().Any(x=>x.ValueKind==JsonValueKind.String && string.Equals(x.GetString(),"USBSTOR",StringComparison.OrdinalIgnoreCase))
            && p.GetProperty("drivers").EnumerateArray().All(x=>x.ValueKind==JsonValueKind.String && x.GetString()?.ToUpperInvariant() is "USBSTOR" or "DISK" or "VOLUME" or "PARTMGR" or "WUDFRD" or "WPDFS"))
            return new(false,true,Lang.Get("ConnectionEvidence.Inspect.16"),proof+Lang.Get("ConnectionEvidence.Inspect.17"));
        return Stop(Lang.Get("ConnectionEvidence.Inspect.18"),proof+Lang.Get("ConnectionEvidence.Inspect.19"));
    }
}
