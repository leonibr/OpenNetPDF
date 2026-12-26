namespace OpenNetPdf.Samples.Web;

internal static partial class RasterImagesSample
{
    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source(recipe, asynchronous, token).ConfigureAwait(false), false);
        var open = OpenOptions();
        var document = asynchronous ? await PdfDocument.OpenAsync(input, open, token).ConfigureAwait(false)
            : PdfDocument.Open(input, open, token);
        PdfRenderedPage? pixels = null;
        try {
            try {
                var options = RenderOptions();
                pixels = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, options, token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, 0, options, token);
            }
            finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            return new(pixels, new {
                status = "Implemented — verification deferred", recipe, asynchronous,
                pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi, pixels.SourcePageIndex,
                pixels.EffectiveRegion, pixels.EffectiveRotation, format = pixels.Format.ToString(), pixels.Report,
                sourceClosed = true,
                qualification = "Original native image PDFs or fixed PNGs normalized by the public builder, then original-source rendering. Gray/RGB samples and independent mask grids have explicit source semantics. No independent pixel, decoder or runtime comparison has run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }
}
