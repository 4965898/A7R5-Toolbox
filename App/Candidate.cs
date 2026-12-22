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
        Main=>Lang.Get("Candidate.Describe.1"),
        Superseded=>Lang.Get("Candidate.Describe.2"),
        OldMain=>Lang.Get("Candidate.Describe.3"),
        OldRescue=>Lang.Get("Candidate.Describe.4"),
        Rescue=>Lang.Get("Candidate.Describe.5"),
        PriorRescue=>Lang.Get("Candidate.Describe.6"),
        PriorMain=>Lang.Get("Candidate.Describe.7"),
        _=>null
    };
    internal static string Hash(string path)
    {
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(Lang.Get("Candidate.Hash.1"));
        using var stream=File.OpenRead(path);
        if(stream.Length!=754525608)throw new InvalidDataException(Lang.Get("Candidate.Hash.2"));
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}