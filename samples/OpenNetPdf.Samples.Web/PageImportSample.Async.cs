namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    internal static async Task<byte[]> AsyncImageImport(string preset, PdfFontEmbeddingMode mode,
        bool split, bool duplicate, CancellationToken token)
    {
        await using var target = ImageBuilder();
        await using (var source = await ImageSource(preset, mode, compressed: false, token).ConfigureAwait(false))
        await using (var document = await PdfDocument.OpenAsync(source, ImageOpenOptions(), token).ConfigureAwait(false))
        {
            int[] selection = split ? [1] : duplicate ? [1, 1, 0] : [2, 0, 1];
            await target.ImportPagesAsync(document, selection, ImageImportOptions(), token).ConfigureAwait(false);
        }
        // No source reader/stream is live while the destination is saved.
        using var output = new MemoryStream(new byte[ImageOutputLimit], 0, ImageOutputLimit, writable: true, publiclyVisible: false);
        output.SetLength(0);
        await target.SaveAsync(output, ImageSaveOptions(false, ImageOutputLimit), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested(); return output.ToArray();
    }

    internal static async Task AsyncImportRefusal(bool decoded, CancellationToken token)
    {
        await using var target = ImageBuilder(decoded: decoded ? 1 : 131_072);
        await using var source = await ImageSource("png-rgba", PdfFontEmbeddingMode.Full, compressed: false, token).ConfigureAwait(false);
        await using var document = await PdfDocument.OpenAsync(source, ImageOpenOptions(), token).ConfigureAwait(false);
        await target.ImportPagesAsync(document, decoded ? new[] { 1 } : new[] { 0, 1, 2 },
            new PdfImportOptions
            {
                MaxPagesPerImport = 1, MaxCopiedBytes = ImageOutputLimit, MaxClosureObjects = 128,
                MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30)
            }, token).ConfigureAwait(false);
    }
}
