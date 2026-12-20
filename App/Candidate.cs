using System.Security.Cryptography;
namespace A7R5Toolbox;
internal static class Candidate
{
    public const string MainVersion="4.48";
    public const string RescueVersion="4.50";
    public const string Main="81b13f7315ec30e331d46013c77ae1faa462aaf3c70bc190b9f8a9de135af25e";
    public const string Rescue="de9f81504a6f249ca0cf4cc044542e400213cfad0241b41ae75b0a01556ab262";
    public const string Superseded="16337a74013da11adac308608b88cc6b0e002b886c55b4eea52d358a4e4395e5";
    public const string OldMain="6abf86029683d1e0d526e25347dd3afc9bb16cb2f85c40ab1089cf0df2caffff";
    public const string OldRescue="4cd0e75725fe2d0d649983a10e51fad1b226f32b5cfb4d794f57b30246c25164";
    public const string PriorRescue="a08de32b885dfc4f8aabbc3dd4b880dc93b82066471c697938fedd2f75d7539f";
    public const string PriorMain="995a22536fba243d1eda17897ec675f071d099a0698b77c6be211893d3569235";
    public static string? Describe(string hash)=>hash switch
    {
        Main=>"本批 4.48 功能包 · 快门声菜单及画幅标记合修",
        Superseded=>"旧 4.48 功能候选 · 已被本批替代",
        OldMain=>"上批 4.47 功能版 · 请使用原版本核验",
        OldRescue=>"上批 4.48 备用包 · 恢复 4.44 功能，请勿用作功能包",
        Rescue=>"本批 4.50 备用包 · 恢复 4.44 功能",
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