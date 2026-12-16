using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

internal sealed partial record Preset(string Short, string Name, string Group, ushort[] Values, string Original)
{
    public string Brand => Group switch
    {
        "Canon" => "佳能",
        "Leica" => "徕卡",
        "Nikon" => "尼康",
        "Kodachrome" or "Kodak" => "柯达",
        "Fuji Negative" or "Fuji Positive" or "富士数码" => "富士",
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
        if (data.Length != 168 || data.Any(p => p.Values.Length != 1180))
            throw new InvalidDataException("内置滤镜数据不完整。");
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
    public static byte[] Pack(int[] slots) => Encode(slots, false);
    private static byte[] Encode(int[] slots, bool reading)
    {
        if (slots.Length != 24 || slots.Any(i => i < -1 || i >= Items.Length)) throw new InvalidDataException("槽位不合法。");
        var used = slots.Where(i => i >= 0).ToArray();
        if (used.Length == 0) throw new InvalidDataException("请先添加滤镜。");
        if (!reading && used.Distinct().Count() != used.Length) throw new InvalidDataException("同一配方只能使用一次。");
        int v = slots.Skip(12).Any(i => i >= 0) ? 5 : 4;
        var b = new byte[Header + Size * used.Length];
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
            pos += Size;
        }
        Put(24, mask);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(112), Crc(b));
        return b;
    }
    public static int[] Unpack(byte[] data)
    {
        if (data.Length <= Header || data.Length > Header + Size * 24 || (data.Length - Header) % Size != 0)
            throw new InvalidDataException("请选择 1 至 24 槽的 R5NATIVE.BIN。");
        int[] slots = Enumerable.Repeat(-1, 24).ToArray();
        var scratch = new byte[Size - 4];
        for (int i = Header; i < data.Length; i += Size)
        {
            int at = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i)) - 1;
            if (at is < 0 or >= 24 || slots[at] != -1) throw new InvalidDataException("槽号无效或重复。");
            for (int j = 0; j < Items.Length; j++)
            {
                Array.Clear(scratch);
                Record(scratch, Items[j]);
                if (data.AsSpan(i + 4, Size - 4).SequenceEqual(scratch)) { slots[at] = j; break; }
            }
            if (slots[at] < 0) throw new InvalidDataException($"F{at + 1:00} 不在本地滤镜库中。已保留原草稿。");
        }
        if (!Encode(slots, true).SequenceEqual(data)) throw new InvalidDataException("文件头、顺序或校验码不匹配。");
        return slots;
    }
}
