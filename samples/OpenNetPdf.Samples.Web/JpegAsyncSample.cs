namespace OpenNetPdf.Samples.Web;

// Fixed server-owned recipes. Authored but unexecuted; no pixel/rendering claim.
internal static class JpegAsyncSample
{
    internal enum Preset { Gray, Rgb, Reuse, Mixed }
    internal const int OutputLimit = 262144;
    internal static async Task<byte[]> GenerateAsync(Preset preset, PdfContentCompression compression,
        CancellationToken token, long outputLimit = OutputLimit, bool repeatSave = false)
    {
        token.ThrowIfCancellationRequested();
        byte[] result;
        await using (var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxImages = 3, MaxFonts = 2, MaxPages = 4, MaxIndirectObjects = 64,
            MaxContentCommandsPerPage = 16, MaxAccountedStorageBytes = 16_777_216,
            MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
            MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 1_048_576 }))
        {
            if (preset == Preset.Mixed)
            {
                var gray = await RegisterAsync(builder, "sample-jpeg-gray.jpg", token).ConfigureAwait(false);
                var rgb = await RegisterAsync(builder, "sample-jpeg-rgb.jpg", token).ConfigureAwait(false);
                _ = await RegisterAsync(builder, "sample-jpeg-gray.jpg", token).ConfigureAwait(false); // Retained but never emitted.
                var first = await FontAsync(builder, token).ConfigureAwait(false);
                var second = await FontAsync(builder, token).ConfigureAwait(false); // Distinct registration, no deduplication.
                builder.SetDocumentInfo(new PdfDocumentInfo { Title = "Fixed async image/text", Author = "Ashley Marques",
                    Subject = "Structural JPEG sample", Keywords = "fixed image text", Creator = "Shared Web sample",
                    Producer = "PDF library sample" }, token);
                _ = builder.AddPage(new PdfPageSize(612, 792)); // Blank.
                var vector = builder.AddPage(new PdfPageSize(612, 792));
                vector.MoveTo(40, 40, token); vector.LineTo(80, 80, token); vector.Stroke(token);
                var mixed = builder.AddPage(new PdfPageSize(612, 792));
                mixed.DrawText(first, "H A!", 40, 700, 10, token);
                mixed.DrawImage(gray, 40, 400, 128, 128, token);
                mixed.DrawImage(rgb, 220, 400, 128, 128, token);
                mixed.DrawText(second, "RGB", 40, 680, 10, token);
                var repeated = builder.AddPage(new PdfPageSize(612, 792));
                repeated.DrawImage(rgb, 40, 400, 128, 128, token);
                repeated.DrawImage(rgb, 220, 400, 128, 128, token);
                repeated.DrawText(first, "H A!", 40, 700, 10, token);
                repeated.DrawText(second, "RGB", 40, 680, 10, token);
            }
            else
            {
                var image = await RegisterAsync(builder, preset == Preset.Gray ? "sample-jpeg-gray.jpg" : "sample-jpeg-rgb.jpg", token).ConfigureAwait(false);
                var count = preset == Preset.Reuse ? 2 : 1;
                for (var index = 0; index < count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var page = builder.AddPage(new PdfPageSize(612, 792));
                    page.DrawImage(image, 40, 400, 128, 128, token);
                    if (preset == Preset.Reuse) page.DrawImage(image, 220, 400, 128, 128, token);
                }
            }
            await using (var output = new MemoryStream(new byte[OutputLimit], writable: true))
            {
                output.SetLength(0);
                _ = await builder.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true,
                    MaxOutputBytes = outputLimit, ContentCompression = compression }, token).ConfigureAwait(false);
                if (repeatSave)
                {
                    await using var repeat = new MemoryStream(new byte[OutputLimit], writable: true);
                    repeat.SetLength(0);
                    _ = await builder.SaveAsync(repeat, new PdfSaveOptions { LeaveOpen = true,
                        MaxOutputBytes = outputLimit, ContentCompression = compression }, token).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested(); result = output.ToArray();
            }
        }
        token.ThrowIfCancellationRequested(); return result; // Detached bytes after all awaited cleanup.
    }

    internal static async Task<PdfImage> RegisterAsync(PdfDocumentBuilder builder, string resource, CancellationToken token,
        long pixels = 4096, long inputLimit = 4096)
    {
        await using var source = typeof(JpegAsyncSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The fixed JPEG fixture is missing.");
        return await builder.AddJpegAsync(source, new PdfJpegOptions { LeaveOpen = true,
            MaxInputBytes = inputLimit, MaxDimension = 64, MaxPixels = pixels, MaxMarkers = 1024 }, token).ConfigureAwait(false);
    }
    private static async Task<PdfFont> FontAsync(PdfDocumentBuilder builder, CancellationToken token)
    {
        await using var source = typeof(JpegAsyncSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed font fixture is missing.");
        return await builder.EmbedTrueTypeFontAsync(source, new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 65_536 }, token).ConfigureAwait(false);
    }

    internal static async Task<object> InspectAsync(CancellationToken token)
    {
        var bytes = await GenerateAsync(Preset.Mixed, PdfContentCompression.None, token, repeatSave: true).ConfigureAwait(false);
        PdfPageText first; PdfPageText repeated; int pageCount;
        await using (var source = new MemoryStream(bytes, writable: false))
        {
            await using (var document = await PdfDocument.OpenAsync(source, new PdfOpenOptions { LeaveOpen = true,
                MaxInputBytes = OutputLimit, MaxPages = 4, MaxImageDimension = 64, MaxImagePixels = 4096,
                MaxImageResources = 2, MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 2_000_000 }, token).ConfigureAwait(false))
            {
                pageCount = document.PageCount;
                first = await document.GetPageTextAsync(2, new PdfTextExtractionOptions { MaxTextCodeUnits = 64, MaxGlyphs = 64 }, token).ConfigureAwait(false);
                repeated = await document.GetPageTextAsync(3, new PdfTextExtractionOptions { MaxTextCodeUnits = 64, MaxGlyphs = 64 }, token).ConfigureAwait(false);
            }
        }
        token.ThrowIfCancellationRequested(); return new { outputBytes = bytes.Length, pageCount, first, repeated, structuralOnly = true };
    }
}
