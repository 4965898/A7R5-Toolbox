using System.Security.Cryptography;
namespace A7R5Toolbox;
internal static class Candidate
{
    public const string Main="6abf86029683d1e0d526e25347dd3afc9bb16cb2f85c40ab1089cf0df2caffff";
    public const string Rescue="4cd0e75725fe2d0d649983a10e51fad1b226f32b5cfb4d794f57b30246c25164";
    public const string PriorRescue="a08de32b885dfc4f8aabbc3dd4b880dc93b82066471c697938fedd2f75d7539f";
    public const string PriorMain="995a22536fba243d1eda17897ec675f071d099a0698b77c6be211893d3569235";
    public static string? Describe(string hash)=>hash switch
    {
        Main=>"本批 4.47 功能候选 · 无机内 Ultra HDR",
        Rescue=>"本批 4.48 备用包 · 恢复 4.44 功能",
        PriorRescue=>"旧批次 4.47 备用包 · 请勿当作新版功能包",
        PriorMain=>"旧批次 4.46 功能包 · 换库修正版",
        _=>null
    };
    internal static string Hash(string path)
    {
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("请选择本地实际文件。");
        using var stream=File.OpenRead(path);
        if(stream.Length!=754525608)throw new InvalidDataException("文件大小与候选成品不符。");
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}