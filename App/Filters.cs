using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

internal sealed partial record Preset(string Short, string Name, string Group, ushort[] Values, string Original, string? V6=null, int? Upgrade=null)
{
    public string Brand => Group switch
    {
        "Canon" => "佳能",
        "Leica" => "徕卡",
        "Nikon" => "尼康",
        "Kodachrome" or "Kodak" => "柯达",
        "Fuji Negative" or "Fuji Positive" or "富士数码" or "富士数码-gfx100s2" or "富士数码-xe5" => "富士",
        "Other" => "其他",
        "Classic BW" or "Niche BW" => "黑白",
        "HNCS" => "哈苏",
        "理光" => "理光",
        _ => Name.Length >= 2 ? Name[..2] : Group
    };
    public override string ToString() => $"{Short}   ·   {Name}";
}

internal static class Filters
{
    internal const int Size = 2452, Header = 128;
    public static readonly Preset[] Items = Load();
    public static int[] Defaults() => Enumerable.Range(0, 24).ToArray();
    private static Preset[] Load()
    {
        using var resource = typeof(Filters).Assembly.GetManifestResourceStream("Filters.json");
        var data = JsonSerializer.Deserialize<Preset[]>(resource!)!;
        if (data.Length != 407 || data.Count(p=>p.V6!=null)!=250 ||
            data.Any(p => p.Values.Length != 1180 || (p.Upgrade is int to && ((uint)to>=data.Length || data[to].V6==null))))
            throw new InvalidDataException(Lang.Get("Filters.Load.1"));
        return data;
    }
    private static uint Crc(byte[] b)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in b)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
        return ~crc;
    }
    private static void Record(Span<byte> dst, Preset p)
    {
        Encoding.UTF8.GetBytes(p.Short, dst.Slice(0, 24));
        Encoding.UTF8.GetBytes(p.Name, dst.Slice(24, 64));
        for (int i = 0; i < p.Values.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(dst[(88 + i * 2)..], p.Values[i]);
    }
    public static string Id(int i)
    {
        var buf=new byte[Size-4]; Record(buf,Items[i]);
        return "r1-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buf));
    }
    public static readonly string[] Keys=Enumerable.Range(0,Items.Length).Select(Id).ToArray();
    // Zero is an explicit valid user choice. Apply the PT default only to
    // verified entries placed from the new catalog or selected for migration.
    internal static byte[] Pt()
    {
        var x = new byte[28]; x[0]=1; return x;
    }
    internal static bool AllZero(byte[] x) => x.Length == 28 && x.All(b => b == 0);
    internal static int[] ZeroSlots(int[] slots, Dictionary<string,byte[]> settings) =>
        Enumerable.Range(0,slots.Length).Where(pos => slots[pos]>=0 && Items[slots[pos]].V6!=null &&
            settings.TryGetValue(Keys[slots[pos]],out var x) && AllZero(x)).ToArray();

    // Only apply an explicit request to the fully neutral slots shown in the preview.
    internal static void EnablePt(int[] slots, Dictionary<string,byte[]> settings)
    {
        foreach (int pos in ZeroSlots(slots,settings)) settings[Keys[slots[pos]]] = Pt();
    }
    internal static (int[] Slots, Dictionary<string,byte[]> Settings, int Changed, int Preserved)
        Sync(int[] slots, Dictionary<string,byte[]> settings)
    {
        var next=slots.ToArray();
        var extensions=settings.ToDictionary(pair=>pair.Key, pair=>pair.Value.ToArray());
        int changed=0, preserved=0;
        for(int pos=0;pos<next.Length;pos++)
        {
            int id=next[pos];
            if(id<0) continue;
            int target=Items[id].Upgrade??id;
            if(Items[target].V6==null) continue;
            string from=Keys[id], to=Keys[target];
            if(target!=id && next.Contains(target))
                throw new InvalidDataException(Lang.F("Filters.Sync.1", pos+1));
            if(settings.TryGetValue(from,out var manual))
            {
                if(target!=id && extensions.TryGetValue(to,out var existing) && !existing.SequenceEqual(manual))
                    throw new InvalidDataException(Lang.F("Filters.Sync.2", pos+1));
                extensions[to]=manual.ToArray();
                preserved++;
            }
            else if(!extensions.TryAdd(to,Pt())) preserved++;
            else if(target==id) changed++;
            if(target!=id) changed++;
            next[pos]=target;
        }
        if(changed>0) Pack(next,6,extensions);
        return (next,extensions,changed,preserved);
    }
    public static void ValidateExtension(byte[] x)
    {
        if(x.Length!=28)throw new InvalidDataException(Lang.Get("Filters.ValidateExtension.1"));
        int Word(int pos)=>BinaryPrimitives.ReadUInt16LittleEndian(x.AsSpan(pos));
        if(Word(0)>2 || (Word(0)==2 ? Word(2) is <256 or >1024 || Word(4) is <256 or >4096 || Word(6) is <256 or >4096
            : x.Skip(2).Take(6).Any(b=>b!=0)) || x.Skip(17).Any(b=>b!=0))
            throw new InvalidDataException(Lang.Get("Filters.ValidateExtension.2"));
        int[] lo=[-9,-9,-9,0,-9,0,1,0], hi=[9,9,9,9,9,9,5,9];
        for(int i=0;i<8;i++)
        {
            int value=unchecked((sbyte)x[9+i]);
            if((x[8]&(1<<i))==0 ? value!=0 : value<lo[i]||value>hi[i])
                throw new InvalidDataException(Lang.F("Filters.ValidateExtension.3", i+1));
        }
    }
    public static byte[] Pack(int[] slots,int format=0,Dictionary<string,byte[]>? extras=null)=>Encode(slots,false,format,extras);
    private static byte[] Encode(int[] slots,bool reading,int format,Dictionary<string,byte[]>? extras)
    {
        if (slots.Length != 24 || slots.Any(i => i < -1 || i >= Items.Length)) throw new InvalidDataException(Lang.Get("Filters.Encode.1"));
        var used = slots.Where(i => i >= 0).ToArray();
        if (used.Length == 0) throw new InvalidDataException(Lang.Get("Filters.Encode.2"));
        if (!reading && used.Distinct().Count() != used.Length) throw new InvalidDataException(Lang.Get("Filters.Encode.3"));
        int v=format==0 ? (slots.Skip(12).Any(i=>i>=0)?5:4) : format;
        if(v is <4 or >6 || (v==4 && slots.Skip(12).Any(i=>i>=0)))throw new InvalidDataException(Lang.Get("Filters.Encode.4"));
        if(v<6 && extras?.Count>0)throw new InvalidDataException(Lang.Get("Filters.Encode.5"));
        int stride=v==6?2476:Size;
        var b = new byte[Header + stride * used.Length];
        void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), value);
        Encoding.ASCII.GetBytes("R5CUST" + v, b);
        Put(8, v); Put(12, Header); Put(16, b.Length); Put(20, used.Length);
        Encoding.ASCII.GetBytes("ILCE-7RM5", b.AsSpan(32));
        Convert.FromHexString("8ee4d5876b7e127df39f8f820b9d21834c300ff895e02ca522636ed4733efc4b8e9e26bf2e4b93fa5142e961dcf21cb0f43f8871283814be2dcfb0a694cb5a32").CopyTo(b, 48);
        int pos = Header, mask = 0;
        for (int i = 0; i < 24; i++)
        {
            if (slots[i] < 0) continue;
            mask |= 1 << i;
            Put(pos, i + 1); Record(b.AsSpan(pos + 4, Size - 4), Items[slots[i]]);
            if(v==6 && extras!=null && extras.TryGetValue(Keys[slots[i]],out var ext))
            { ValidateExtension(ext);ext.CopyTo(b,pos+2448); }
            pos += stride;
        }
        Put(24, mask);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(112), Crc(b));
        return b;
    }
    public static int[] Unpack(byte[] data)=>ReadBank(data,out _,out _);
    public static int[] ReadBank(byte[] data,out int version,out Dictionary<string,byte[]> extras)
    {
        version=data.Length>=12?BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)):0;
        extras=new();
        if(version is <4 or >6)throw new InvalidDataException(Lang.Get("Filters.ReadBank.1"));
        int stride=version==6?2476:Size;
        if (data.Length <= Header || data.Length > Header + stride * 24 || (data.Length - Header) % stride != 0)
            throw new InvalidDataException(Lang.Get("Filters.ReadBank.2"));
        int[] slots = Enumerable.Repeat(-1, 24).ToArray();
        var scratch = new byte[Size - 4];
        for (int i = Header; i < data.Length; i += stride)
        {
            int at = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i)) - 1;
            if (at is < 0 or >= 24 || slots[at] != -1) throw new InvalidDataException(Lang.Get("Filters.ReadBank.3"));
            for (int j = 0; j < Items.Length; j++)
            {
                Array.Clear(scratch);
                Record(scratch, Items[j]);
                if (data.AsSpan(i + 4, 2444).SequenceEqual(scratch.AsSpan(0,2444))) { slots[at] = j; break; }
            }
            if (slots[at] < 0) throw new InvalidDataException(Lang.F("Filters.ReadBank.4", at + 1));
            if(version==6)
            {
                var ext=data[(i+2448)..(i+2476)];ValidateExtension(ext);
                if(!extras.TryAdd(Keys[slots[at]],ext))
                    throw new InvalidDataException(Lang.Get("Filters.ReadBank.5"));
            }
        }
        if (!Encode(slots, true,version,extras).SequenceEqual(data)) throw new InvalidDataException(Lang.Get("Filters.ReadBank.6"));
        return slots;
    }
}
