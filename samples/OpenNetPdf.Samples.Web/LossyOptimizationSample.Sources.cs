namespace OpenNetPdf.Samples.Web;

internal static partial class LossyOptimizationSample
{
    private sealed record Setup(PdfImage Image, int Pages, object[] Sources, Action? Reuse);
    private static PdfImage Grid(PdfDocumentBuilder builder, string recipe, CancellationToken token)
    {
        int width = recipe == "nondivisible" ? 65 : recipe == "tall-bound" ? 17 : 64;
        int height = recipe == "nondivisible" ? 31 : recipe == "tall-bound" ? 65 : recipe == "single-axis" ? 16 : 64;
        bool rgb = recipe is "rgb-grid" or "shared-placement" or "combined-dedup";
        int components = rgb ? 3 : 1;
        var bytes = new byte[width * height * components];
        try {
            // Original teaching pixels. Blocks expose averaging without random or external data.
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) {
                token.ThrowIfCancellationRequested();
                for (int c = 0; c < components; c++) bytes[(y * width + x) * components + c]
                    = (byte)((x * 7 + y * 11 + c * 79) & 255);
            }
            var space = recipe == "calgray-hold" ? builder.AddCalGray(new() {
                WhitePoint = new decimal[] { .9642m, 1m, .8249m }, Gamma = 2.2m }, token)
                : builder.GetDeviceColorSpace(rgb ? PdfDeviceColorSpace.Rgb : PdfDeviceColorSpace.Gray, token);
            return builder.AddSampledImage(bytes, new() { Width = width, Height = height, ColorSpace = space,
                Decode = recipe == "decode-hold" ? new decimal[] { .1m, .9m } : ReadOnlyMemory<decimal>.Empty,
                Interpolate = true, Intent = PdfRenderingIntent.RelativeColorimetric }, token);
        }
        finally { Array.Clear(bytes); }
    }
    private static async Task<(PdfImage Image, object Facts)> Asset(PdfDocumentBuilder builder, string recipe,
        bool asynchronous, CancellationToken token)
    {
        bool png = recipe.StartsWith("png-", StringComparison.Ordinal);
        string resource = png ? recipe == "png-alpha" ? "sample-png/rgba.png" : "sample-png/rgb.png"
            : recipe == "jpeg-gray" ? "sample-jpeg-gray.jpg" : "sample-jpeg-rgb.jpg";
        var bytes = new byte[SourceLimit]; int length = 0;
        Input? input = null;
        try {
            var embedded = typeof(LossyOptimizationSample).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("The fixed licensed image is missing.");
            try {
                while (true) {
                    token.ThrowIfCancellationRequested();
                    if (length == bytes.Length) throw new InvalidOperationException("Fixed resource exceeds source ceiling.");
                    int n = asynchronous ? await embedded.ReadAsync(bytes.AsMemory(length, Math.Min(1024, bytes.Length - length)), token).ConfigureAwait(false)
                        : embedded.Read(bytes.AsSpan(length, Math.Min(1024, bytes.Length - length)));
                    if (n == 0) break; length += n;
                }
            }
            finally { if (asynchronous) await embedded.DisposeAsync().ConfigureAwait(false); else embedded.Dispose(); }
            input = new Input(bytes.AsMemory(0, length), asynchronous);
            PdfImage image;
            if (png) {
                var options = new PdfPngOptions { LeaveOpen = false, MaxInputBytes = SourceLimit, MaxDimension = 128,
                    MaxPixels = 16384, MaxChunks = 64, MaxDecodedBytes = 65536, MaxInflatedBytes = 131072 };
                image = asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false)
                    : builder.AddPng(input, options, token);
            }
            else {
                var options = new PdfJpegOptions { LeaveOpen = false, MaxInputBytes = SourceLimit,
                    MaxDimension = 128, MaxPixels = 16384, MaxMarkers = 1024 };
                image = asynchronous ? await builder.AddJpegAsync(input, options, token).ConfigureAwait(false)
                    : builder.AddJpeg(input, options, token);
            }
            return (image, new { resource, sourceBytes = length, input.Closed, input.AsyncReads, input.AsyncDisposed });
        }
        finally { try { if (input is not null) await input.Close().ConfigureAwait(false); } finally { Array.Clear(bytes); } }
    }
    private static async Task<Setup> Populate(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        if (recipe.StartsWith("copied-", StringComparison.Ordinal))
            return await PopulateCopied(builder, recipe, asynchronous, token).ConfigureAwait(false);
        PdfImage image; object[] sources;
        if (recipe.StartsWith("jpeg-", StringComparison.Ordinal) || recipe.StartsWith("png-", StringComparison.Ordinal)) {
            var registered = await Asset(builder, recipe, asynchronous, token).ConfigureAwait(false);
            image = registered.Image; sources = [registered.Facts];
        }
        else { image = Grid(builder, recipe, token); sources = [new { originalTeachingGrid = true, acquisition = "Bounded caller memory copied during AddSampledImage; caller array cleared afterward." }]; }
        if (recipe == "optional-hold") {
            builder.SetOptionalContent(new([new("image", "Retained image membership", ["View"])], [], new("default"), []), token);
            image = builder.WithImageOptionalContent(image, "image", token);
        }
        var page = builder.AddPage(new(320, 240));
        page.DrawImage(image, 20, 100, 100, 90, token);
        if (recipe == "combined-dedup") page.DrawImage(Grid(builder, recipe, token), 160, 100, 100, 90, token);
        if (recipe == "shared-placement") {
            page.SaveGraphicsState(token); page.Transform(0, 1, -1, 0, 280, 20, token);
            page.DrawImage(image, 0, 0, 60, 40, token); page.RestoreGraphicsState(token);
            var second = builder.AddPage(new(320, 240)); second.DrawImage(image, 20, 20, 220, 170, token);
        }
        if (recipe == "tagged-hold") {
            var document = builder.AddStructureElement(new("Document"), null, token);
            var figure = builder.AddStructureElement(new("Figure") { AlternateDescription = "Original teaching grid identity" }, document, token);
            builder.AssociateStructureImage(figure, image, [0], token);
        }
        return new(image, recipe == "shared-placement" ? 2 : 1, sources,
            recipe == "tagged-hold" ? null : () => page.DrawImage(image, 20, 10, 40, 40, token));
    }
    private static async Task<object> ImportSecurity(PdfDocumentBuilder builder, bool restricted, bool asynchronous, CancellationToken token)
    {
        byte[] bytes = SecurityReadSample.ImportSource("user", restricted ? -12 : -4, token);
        if (bytes.Length > OutputLimit) { Array.Clear(bytes); throw new InvalidOperationException("Fixed security source exceeds ceiling."); }
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(true), token);
            var options = new PdfImportOptions { MaxPagesPerImport = 1, MaxClosureObjects = 512,
                MaxCopiedBytes = OutputLimit, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(document, [0], options, token).ConfigureAwait(false);
            else builder.ImportPages(document, [0], options, token);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { input.Closed, input.AsyncReads, input.AsyncDisposed, restricted };
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (document is not null) {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            } }
            finally { try { await input.Close().ConfigureAwait(false); } finally { Array.Clear(bytes); } }
        }
    }
}
