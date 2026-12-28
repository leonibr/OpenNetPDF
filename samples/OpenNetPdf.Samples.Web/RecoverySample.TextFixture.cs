using System.Buffers.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RecoverySample
{
    private static byte[] TextFixture()
    {
        // Fixed assembly resource preparation precedes the public sync/async
        // workflows. This independent I12 literal source embeds licensed ABeeZee.
        using var resource = typeof(RecoverySample).Assembly.GetManifestResourceStream("sample-text-literal.pdf")
            ?? throw new InvalidOperationException("The fixed licensed text fixture is missing.");
        if (resource.Length is <= 0 or > SourceLimit)
            throw new InvalidOperationException("The fixed text fixture exceeded its sample envelope.");
        var bytes = new byte[(int)resource.Length];
        resource.ReadExactly(bytes);

        // Only the named operand changes; preserve digit width and physical offsets.
        // This bounded fixed-fixture preparation is not a recovery implementation.
        var tailStart = Math.Max(0, bytes.Length - 128);
        var relative = bytes.AsSpan(tailStart).LastIndexOf("startxref\n"u8);
        if (relative < 0) throw new InvalidOperationException("The fixed text fixture framing changed.");
        var start = tailStart + relative + "startxref\n"u8.Length;
        var end = start;
        var declared = 0;
        while (end < bytes.Length && bytes[end] is >= (byte)'0' and <= (byte)'9')
        {
            if (end - start == 6) throw new InvalidOperationException("The fixed text fixture operand changed.");
            declared = checked(declared * 10 + bytes[end++] - (byte)'0');
        }
        if (end == start || end >= bytes.Length || bytes[end] != (byte)'\n'
            || declared >= bytes.Length
            || !Utf8Formatter.TryFormat(declared + 1, bytes.AsSpan(start, end - start), out var written)
            || written != end - start)
            throw new InvalidOperationException("The fixed text fixture operand exceeded its sample envelope.");
        return bytes;
    }
}
