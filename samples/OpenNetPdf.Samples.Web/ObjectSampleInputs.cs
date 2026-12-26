using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class ObjectSampleInputs
{
    internal static IReadOnlyList<(string Label, byte[] Bytes)> Load(CancellationToken token) =>
    [
        ("Ordinary objects", Read("ordinary-small", 544, "A4BF221C465AB2933635164CC6B50FA2D731AE42E66A113A9158950205803A6C", token)),
        ("Unfiltered object stream", Read("object-small", 593, "E874557C13612158676AA90953E4C52BD5A89EA964B1439DF9852084B78359DD", token)),
        ("Flate object stream", Read("flate-small", 574, "D261B6C3E653D56AC56747AB2980AD162C3FA16827907BC016F93C437ACA42E9", token))
    ];

    internal static byte[] LoadRefusal(CancellationToken token) => Read("index-refusal", 593,
        "4247694D25BB089ED9BFF5C8F0BAC9D9F47AA9D2BEB94509657E43146024394D", token);

    private static byte[] Read(string name, int length, string hash, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(ObjectSampleInputs).Assembly.GetManifestResourceStream("sample-object/object-measurement-" + name + ".pdf")
            ?? throw new InvalidOperationException("A fixed sample input is missing.");
        if (resource.Length != length || length > 65536) throw new InvalidOperationException("A fixed sample input has changed.");
        var bytes = new byte[length]; resource.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (resource.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != hash)
            throw new InvalidOperationException("A fixed sample input has changed.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }
}
