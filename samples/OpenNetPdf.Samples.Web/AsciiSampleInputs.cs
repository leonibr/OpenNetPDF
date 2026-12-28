using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class AsciiSampleInputs
{
    internal static IReadOnlyList<(string Label, byte[] Bytes)> Load(CancellationToken token)
    {
        var inputs = new List<(string, byte[])>(3);
        foreach (var (label, name, length, hash) in new[]
        {
            ("ASCIIHex", "asciihex-square", 529, "68A8647E087E064033CFEAA87FA76397908D305EDAC9F30341B2B66A2DC5E5AA"),
            ("ASCII85", "ascii85-square", 502, "BAC83A86C29751AF761281402A7FB5C044B5B09BC6479BC116B5BB6C1456A19F"),
            ("ASCIIHex → Flate", "chain-hex-flate-square", 566, "E2EE0E26BE71CF8A3608553C5B3EC8CFF6083F277A5CBC9BD1AE695B0BEF8C73")
        })
        {
            inputs.Add((label, Read(name, length, hash, token)));
        }
        return inputs;
    }

    internal static byte[] LoadIntermediate(CancellationToken token) => Read("chain-hex-hex-square", 622,
        "236CB53C588A02F65B3338D4171CCE21DDEDE55C32C19412315EBDAFBF15CB23", token);

    private static byte[] Read(string name, int length, string hash, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(AsciiSampleInputs).Assembly.GetManifestResourceStream("sample-ascii/" + name + ".pdf")
            ?? throw new InvalidOperationException("A fixed sample input is missing.");
        if (resource.Length != length || length > 65536) throw new InvalidOperationException("A fixed sample input has changed.");
        var bytes = new byte[length]; resource.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != hash) throw new InvalidOperationException("A fixed sample input has changed.");
        return bytes;
    }
}
