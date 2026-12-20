using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace A7R5Toolbox;

// The camera's v6 record is identical for an unset curve and an explicit zero.
// Store only a bit mask and its binding on the PC. Never change the camera file.
internal static class FilterExport
{
    private sealed record Entry(int Unset, string Stamp);
    private static string IndexPath(string root, string file) =>
        Path.Combine(root, Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant()))) + ".json");

    private static string Stamp(string file, byte[] data, int unset)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(data);
        hash.AppendData(BitConverter.GetBytes(File.GetLastWriteTimeUtc(file).Ticks));
        hash.AppendData(BitConverter.GetBytes(unset));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public static bool Remember(string root, string file, byte[] data, int[] slots, Dictionary<string,byte[]> settings)
    {
        try
        {
            int unset = 0;
            for (int i=0; i<slots.Length; i++)
                if (slots[i]>=0 && !settings.ContainsKey(Filters.Keys[slots[i]])) unset |= 1<<i;
            Directory.CreateDirectory(root);
            var path=IndexPath(root,file);
            var temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Entry(unset, Stamp(file,data,unset))));
                File.Move(temp,path,true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static bool Restore(string root, string file, byte[] data, int[] slots, Dictionary<string,byte[]> settings)
    {
        try
        {
            var path=IndexPath(root,file);
            if (!File.Exists(path) || new FileInfo(path).Length>1024) return false;
            var entry=JsonSerializer.Deserialize<Entry>(File.ReadAllBytes(path));
            if (entry == null || (uint)entry.Unset >= (1u<<24) || entry.Stamp != Stamp(file,data,entry.Unset)) return false;
            var unset = new List<string>();
            for (int i=0; i<slots.Length; i++)
            {
                if ((entry.Unset & (1<<i)) == 0) continue;
                if (slots[i]<0 || !settings.TryGetValue(Filters.Keys[slots[i]],out var value) || !Filters.AllZero(value))
                    return false;
                unset.Add(Filters.Keys[slots[i]]);
            }
            foreach (var key in unset) settings.Remove(key);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }
}
