namespace OpenNetPdf.Samples.Web;

internal static class FontSubsetSample
{
    internal const int OutputLimit = 1_048_576;
    internal static async Task<byte[]> Download(PdfFontEmbeddingMode mode, bool asynchronous, bool ascii95,
        CancellationToken token, long subsetLimit = 65_536)
    {
        // Two fixed slabs (output and detached response) can overlap; no growing stream.
        byte[] bytes;
        using (var output = new MemoryStream(new byte[OutputLimit], writable: true))
        {
            output.SetLength(0);
            using (var source = new MemoryStream(ReadFont(token), writable: false))
            using (var builder = PdfDocumentBuilder.Create())
            {
                var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = mode,
                    MaxInputBytes = 65_536, MaxSubsetBytes = subsetLimit, MaxTables = 32,
                    MaxGlyphs = 512, MaxSubsetDepth = 64, MaxSubsetEdges = 4096 };
                var font = asynchronous
                    ? await builder.EmbedTrueTypeFontAsync(source, options, token)
                    : builder.EmbedTrueTypeFont(source, options, token);
                builder.AddPage(new PdfPageSize(612, 792)).DrawText(font,
                    ascii95 ? TextSample.PrintableLatin : "H i:j;", 40m, 700m, ascii95 ? 8m : 24m, token);
                var save = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit };
                if (asynchronous) await builder.SaveAsync(output, save, token);
                else builder.Save(output, save, token);
            }
            token.ThrowIfCancellationRequested();
            bytes = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return bytes;
    }

    private static byte[] ReadFont(CancellationToken token)
    {
        using var source = typeof(FontSubsetSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed sample font is missing.");
        var bytes = new byte[46016]; var offset = 0;
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            var n = source.Read(bytes.AsSpan(offset, Math.Min(1024, bytes.Length - offset)));
            if (n == 0) throw new InvalidOperationException("The fixed sample font is truncated.");
            offset += n;
        }
        token.ThrowIfCancellationRequested();
        if (source.ReadByte() != -1) throw new InvalidOperationException("The fixed sample font has extra bytes.");
        return bytes;
    }
}
