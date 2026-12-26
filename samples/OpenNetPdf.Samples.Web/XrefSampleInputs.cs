using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class XrefSampleInputs
{
    internal static IReadOnlyList<(string Label, byte[] Bytes)> Load(CancellationToken token) =>
    [
        ("Classic xref", Read("classic-small", 593, "B0A9DC349E1F7AA25D1EDBE17B6F56A09DBFB4FDE1A147051B7AF34DCFD1CD62", token)),
        ("Unfiltered xref stream", LoadLimited(token)),
        ("Flate xref stream", Read("flate-small", 538, "CBEFCBD67E663B51D5B0266FD4D0D6BCFB21AD9014F2C50AC7EAB16209221196", token))
    ];

    internal static byte[] LoadLimited(CancellationToken token) => Read("xref-small", 531,
        "7B0C6DCAB3D32D58986754992A946E9402F6569C3571CCEC46CFD3907DB62262", token);

    private static byte[] Read(string name, int length, string hash, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(XrefSampleInputs).Assembly.GetManifestResourceStream("sample-xref/measurement-" + name + ".pdf")
            ?? throw new InvalidOperationException("A fixed sample input is missing.");
        if (resource.Length != length || length > 65536) throw new InvalidOperationException("A fixed sample input has changed.");
        var bytes = new byte[length]; resource.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != hash) throw new InvalidOperationException("A fixed sample input has changed.");
        return bytes;
    }
}
