namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    internal static async Task<byte[]> ScratchImageImport(bool refuseScratch, CancellationToken token)
    {
        await using var target = ImageBuilder();
        // The input wrapper owns this generated source, refuses seeking and every
        // synchronous read, and forwards bounded awaited reads only.
        var source = await ImageSource("mixed", PdfFontEmbeddingMode.Subset, compressed: false, token).ConfigureAwait(false);
        await using (var input = AsyncScratchSample.CreateImportInput(source))
        await using (var document = await PdfDocument.OpenAsync(input,
            ImageOpenOptions(SourceLimit, AsyncScratchSample.CreateImportFactory(), refuseScratch ? 1 : SourceLimit), token).ConfigureAwait(false))
        {
            await target.ImportPagesAsync(document, new[] { 2, 0, 1 }, ImageImportOptions(), token).ConfigureAwait(false);
        }
        // Reader-owned scratch lease and caller-owned source are both closed.
        using var output = new MemoryStream(new byte[ImageOutputLimit], 0, ImageOutputLimit, writable: true, publiclyVisible: false);
        output.SetLength(0);
        await target.SaveAsync(output, ImageSaveOptions(false, ImageOutputLimit), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested(); return output.ToArray();
    }
}
