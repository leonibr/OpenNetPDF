namespace OpenNetPdf.Samples.Web;

// Fixed server-owned recipes: implemented — verification deferred.
internal static class PngSample
{
    internal const int OutputLimit = 262144;
    internal static readonly string[] Presets = ["gray", "rgb", "indexed", "gray-alpha", "rgba",
        "gray-trns", "rgb-trns", "indexed-trns", "indexed-empty-trns", "mixed-filters",
        "split-idat", "gray-paeth", "reuse", "mixed"];

    internal static bool IsPreset(string name) => Array.IndexOf(Presets, name) >= 0;
    private static string Fixture(string preset) => preset is "reuse" or "mixed" ? "rgba" : preset;
    private static Stream Source(string fixture) => typeof(PngSample).Assembly
        .GetManifestResourceStream("sample-png/" + fixture + ".png")
        ?? throw new InvalidOperationException("The fixed PNG fixture is missing.");

    private static PdfBuildOptions BuildOptions() => new() {
        MaxImages = 2, MaxFonts = 1, MaxPages = 2, MaxIndirectObjects = 64,
        MaxContentCommandsPerPage = 16, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
        MaxLifetimeImageDecodedBytes = 131_072,
        MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 1_048_576,
        Deadline = TimeSpan.FromSeconds(30) };
    private static PdfPngOptions ImageOptions(string? limit = null) => new() {
        LeaveOpen = true, MaxInputBytes = 65536, MaxDimension = 64,
        MaxPixels = limit == "MaxPixels" ? 7 : 4096, MaxChunks = 64,
        MaxDecodedBytes = limit == "MaxDecodedBytes" ? 31 : 16384,
        MaxInflatedBytes = limit == "MaxInflatedBytes" ? 33 : 32768 };
    private static PdfSaveOptions SaveOptions(PdfContentCompression compression, long outputLimit) => new() {
        LeaveOpen = true, MaxOutputBytes = outputLimit, ImageCompression = compression,
        ContentCompression = PdfContentCompression.None, Deadline = TimeSpan.FromSeconds(30) };

    internal sealed record Generated(byte[] Bytes, int PixelWidth, int PixelHeight);

    private static void Draw(PdfDocumentBuilder builder, string preset, PdfImage image,
        PdfImage? jpeg, PdfFont? font, CancellationToken token)
    {
        var pages = preset == "reuse" ? 2 : 1;
        for (var index = 0; index < pages; index++)
        {
            token.ThrowIfCancellationRequested();
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawImage(image, 40, 400, 256, 128, token);
            if (preset == "reuse") page.DrawImage(image, 320, 400, 256, 128, token);
            if (jpeg is not null) page.DrawImage(jpeg, 40, 200, 128, 128, token);
            if (font is not null) page.DrawText(font, "PNG JPEG H A!", 40, 700, 12, token);
        }
    }

    internal static Generated Generate(string preset, PdfContentCompression compression, CancellationToken token,
        string? limit = null, bool badCrc = false, long outputLimit = OutputLimit)
    {
        token.ThrowIfCancellationRequested();
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        byte[] bytes; int width; int height;
        using (var builder = PdfDocumentBuilder.Create(BuildOptions()))
        {
            using var source = Source(badCrc ? "bad-crc" : Fixture(preset));
            var image = builder.AddPng(source, ImageOptions(limit), token);
            width = image.PixelWidth; height = image.PixelHeight;
            PdfImage? jpeg = null; PdfFont? font = null;
            if (preset == "mixed")
            {
                token.ThrowIfCancellationRequested();
                using var jpegSource = typeof(PngSample).Assembly.GetManifestResourceStream("sample-jpeg-rgb.jpg")
                    ?? throw new InvalidOperationException("The fixed JPEG fixture is missing.");
                jpeg = builder.AddJpeg(jpegSource, new PdfJpegOptions { LeaveOpen = true,
                    MaxInputBytes = 65536, MaxDimension = 64, MaxPixels = 4096, MaxMarkers = 1024 }, token);
                using var fontSource = typeof(PngSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
                    ?? throw new InvalidOperationException("The licensed font fixture is missing.");
                font = builder.EmbedTrueTypeFont(fontSource, new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 65536 }, token);
            }
            Draw(builder, preset, image, jpeg, font, token);
            using var output = new MemoryStream(new byte[OutputLimit], writable: true);
            output.SetLength(0);
            builder.Save(output, SaveOptions(compression, outputLimit), token);
            token.ThrowIfCancellationRequested(); bytes = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return new Generated(bytes, width, height);
    }

    internal static async Task<Generated> GenerateAsync(string preset, PdfContentCompression compression,
        CancellationToken token, string? limit = null, bool badCrc = false, long outputLimit = OutputLimit)
    {
        token.ThrowIfCancellationRequested();
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        byte[] bytes; int width; int height;
        await using (var builder = PdfDocumentBuilder.Create(BuildOptions()))
        {
            await using var source = Source(badCrc ? "bad-crc" : Fixture(preset));
            var image = await builder.AddPngAsync(source, ImageOptions(limit), token).ConfigureAwait(false);
            width = image.PixelWidth; height = image.PixelHeight;
            PdfImage? jpeg = null; PdfFont? font = null;
            if (preset == "mixed")
            {
                token.ThrowIfCancellationRequested();
                await using var jpegSource = typeof(PngSample).Assembly.GetManifestResourceStream("sample-jpeg-rgb.jpg")
                    ?? throw new InvalidOperationException("The fixed JPEG fixture is missing.");
                jpeg = await builder.AddJpegAsync(jpegSource, new PdfJpegOptions { LeaveOpen = true,
                    MaxInputBytes = 65536, MaxDimension = 64, MaxPixels = 4096, MaxMarkers = 1024 }, token).ConfigureAwait(false);
                await using var fontSource = typeof(PngSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
                    ?? throw new InvalidOperationException("The licensed font fixture is missing.");
                font = await builder.EmbedTrueTypeFontAsync(fontSource, new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 65536 }, token).ConfigureAwait(false);
            }
            Draw(builder, preset, image, jpeg, font, token);
            await using var output = new MemoryStream(new byte[OutputLimit], writable: true);
            output.SetLength(0);
            await builder.SaveAsync(output, SaveOptions(compression, outputLimit), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); bytes = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return new Generated(bytes, width, height);
    }

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 2,
        MaxImageEncodedBytes = 65536, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageResources = 2, MaxImageMaskResources = 2, MaxImageDecodedBytes = 16384,
        MaxIndirectObjects = 64, MaxContentOperatorsPerPage = 128,
        MaxContentBytesPerStream = 65536, MaxLifetimeContentBytes = 1_048_576,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 2_000_000,
        MaxLifetimeWork = 20_000_000, Deadline = TimeSpan.FromSeconds(30) };

    internal sealed record PageDescription(int Index, PdfPageBox? MediaBox, string Text, int GlyphCount);
    internal sealed record Description(string Preset, string ImageCompression, int PixelWidth, int PixelHeight,
        int PlannedPlacements, int OutputBytes, int PageCount, PageDescription[] Pages,
        string Verification = "deferred; managed structural facts only, no pixel/color/rendering equivalence");

    internal static Description Describe(string preset, PdfContentCompression compression, CancellationToken token)
    {
        var generated = Generate(preset, compression, token);
        PageDescription[] pages;
        using (var source = new MemoryStream(generated.Bytes, writable: false))
        using (var document = PdfDocument.Open(source, OpenOptions(), token))
        {
            pages = new PageDescription[document.PageCount];
            for (var index = 0; index < pages.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var info = document.GetPageInfo(index, token);
                var text = document.GetPageText(index, new PdfTextExtractionOptions { MaxTextCodeUnits = 128, MaxGlyphs = 128 }, token);
                pages[index] = new(index, info.MediaBox, text.Text, text.Glyphs.Count);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(preset, compression.ToString(), generated.PixelWidth, generated.PixelHeight,
            preset == "reuse" ? 4 : preset == "mixed" ? 2 : 1, generated.Bytes.Length, pages.Length, pages);
    }

    internal static async Task<Description> DescribeAsync(string preset, PdfContentCompression compression, CancellationToken token)
    {
        var generated = await GenerateAsync(preset, compression, token).ConfigureAwait(false);
        PageDescription[] pages;
        await using (var source = new MemoryStream(generated.Bytes, writable: false))
        await using (var document = await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false))
        {
            pages = new PageDescription[document.PageCount];
            for (var index = 0; index < pages.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var text = await document.GetPageTextAsync(index, new PdfTextExtractionOptions { MaxTextCodeUnits = 128, MaxGlyphs = 128 }, token).ConfigureAwait(false);
                // There is no public async page-geometry API; do not add synchronous source I/O here.
                pages[index] = new(index, null, text.Text, text.Glyphs.Count);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(preset, compression.ToString(), generated.PixelWidth, generated.PixelHeight,
            preset == "reuse" ? 4 : preset == "mixed" ? 2 : 1, generated.Bytes.Length, pages.Length, pages);
    }
}
