using System.Reflection;
using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class FlateSampleInputs
{
    internal static IEnumerable<(string Label, byte[] Bytes)> Load(CancellationToken token)
    {
        foreach (var (label, name, length, hash) in new[]
        {
            ("TIFF2", "square-tiff2", 570, "6567FE76EB4C6CFDE515C46DAF217BE6C8C14F4146352A0AA4E8CB2BED908FAA"),
            ("PNG10", "square-png10", 584, "BD92417D72453A72E4B438E3F1D8DB868AB00438B1A21D87BB40FFE5ACC0BE40"),
            ("PNG11", "square-png11", 584, "FFC47E4AFAA197272DF4C3FA87A8E48EDEF698CCD740C65779543AD1D1049950"),
            ("PNG12", "square-png12", 584, "E832197293317C3B0C2CC16246B8604DB2E907E53EB38CC53B6907375E8494CA"),
            ("PNG13", "square-png13", 584, "D3E0F2D5AFD1F415205497B48D80866B999774875F28E900094088564CA08D86"),
            ("PNG14", "square-png14", 584, "40DD78DB7BC4ED09E3210FA34421662ED9286BED2A666E16DA1088BC09F1CA42"),
            ("PNG15", "square-png15", 584, "3D854B1946D3806012BF72CA4F5A292FDE45B43C0C98763193B3660576EC3FC9")
        })
        {
            token.ThrowIfCancellationRequested();
            var bytes = Read(name, length);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != hash) throw new InvalidDataException("Fixed sample identity mismatch.");
            token.ThrowIfCancellationRequested();
            yield return (label, bytes);
        }
    }

    private static byte[] Read(string name, int length)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("sample-flate/" + name + ".pdf") ?? throw new InvalidDataException("Fixed sample unavailable.");
        if (resource.Length != length || length > 4096) throw new InvalidDataException("Fixed sample length mismatch.");
        var bytes = new byte[length]; resource.ReadExactly(bytes);
        if (resource.ReadByte() != -1) throw new InvalidDataException("Fixed sample length mismatch.");
        return bytes;
    }
}
