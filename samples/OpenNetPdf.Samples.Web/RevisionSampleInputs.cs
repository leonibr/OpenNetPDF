using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class RevisionSampleInputs
{
    internal static IReadOnlyList<(string Label, byte[] Bytes)> Load(CancellationToken token) =>
    [
        ("Standalone latest values", Read("ordinary-small", 473, "68C60FB2BF2EF56E1FB7955124FC095B277E20C8F56E68FDD55CB785BAC60DDF", token)),
        ("Incremental latest values", Read("revision-small", 789, "9561E14172ED77AE8975975F8C62FE9A5058BD0579A99FF71B881EF145AFB9DE", token)),
        ("Hybrid latest values", Read("hybrid-small", 1011, "207CB67E41906AF7D0F8B4093566E9E330F9D393F959768736247849795E3C9E", token))
    ];

    internal static byte[] LoadRefusal(CancellationToken token) => Read("cycle-refusal", 681,
        "AE8B678E899E83984BED4E2BC91B022120FCC368FF0EA8F2D5D026036A195BBF", token);

    private static byte[] Read(string name, int length, string hash, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(RevisionSampleInputs).Assembly.GetManifestResourceStream("sample-revision/revision-measurement-" + name + ".pdf")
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
