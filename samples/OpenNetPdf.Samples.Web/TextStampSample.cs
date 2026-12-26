namespace OpenNetPdf.Samples.Web;

// Fixed I18 public API recipes; implemented with verification deferred.
internal static class TextStampSample
{
    internal const int ByteLimit = 1_048_576;
    internal static readonly string[] Presets = ["overlay", "underlay", "rotations", "order", "isolation", "imported", "geometry"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    private sealed record Resources(PdfFont Font, PdfImage Image);
    private sealed record Description(int Index, PdfPageBox MediaBox, PdfPageBox CropBox, int Rotation,
        string Text, int GlyphCount);

    private static PdfDocumentBuilder Builder(int stampLimit = 64) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxStampsPerPage = stampLimit, MaxFonts = 4, MaxImages = 2, MaxIndirectObjects = 128,
        MaxContentCommandsPerPage = 512, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = ByteLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxTextCodeUnitsPerRun = 1024, MaxLifetimeTextCodeUnits = 8192,
        MaxLifetimeImageDecodedBytes = 65_536, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 32_000_000, MaxLifetimeWork = 128_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfSaveOptions SaveOptions(bool compressed = false) => new()
    {
        LeaveOpen = true, MaxOutputBytes = ByteLimit, ContentCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None,
        ImageCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ByteLimit, MaxPages = 8, MaxIndirectObjects = 128,
        MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32, MaxCollectionEntries = 4096,
        MaxTokenBytes = 4096, MaxContentOperatorsPerPage = 2048, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = ByteLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxImageResources = 2, MaxImageMaskResources = 2, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 128_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfImportOptions ImportOptions() => new()
    {
        MaxPagesPerImport = 1, MaxCopiedBytes = ByteLimit, MaxClosureObjects = 128,
        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30)
    };
    private static Stream Asset(string name) => typeof(TextStampSample).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("A fixed licensed text-stamp sample resource is missing.");
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        await using var input = Asset("sample-abeezee.ttf");
        return await builder.EmbedTrueTypeFontAsync(input, new PdfFontOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
            EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
        }, token).ConfigureAwait(false);
    }
    private static async Task<Resources> Register(PdfDocumentBuilder builder, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        var font = await Font(builder, mode, token).ConfigureAwait(false);
        await using var input = Asset("sample-png/rgb.png");
        var image = await builder.AddPngAsync(input, new PdfPngOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
            MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768
        }, token).ConfigureAwait(false);
        return new(font, image);
    }
    private static void Rectangle(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
        page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
    private static PdfPageBuilder Original(PdfDocumentBuilder builder, Resources resources, CancellationToken token)
    {
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(resources.Font, "Original font, opaque PNG and filled vector", 40, 740, 14, token);
        page.DrawImage(resources.Image, 40, 400, 250, 100, token);
        Rectangle(page, 40, 240, 250, 100, token);
        return page;
    }
    private static void Stamp(PdfDocumentBuilder builder, PdfFont font, string text, PdfStampLayer layer,
        decimal x, decimal y, CancellationToken token, decimal rotation = 0, decimal red = 0,
        decimal green = 0, decimal blue = 0, decimal size = 20)
        => builder.AddTextStamp(0, font, text, new PdfTextStampOptions
        {
            Layer = layer, X = x, Y = y, FontSize = size, Rotation = rotation,
            Red = red, Green = green, Blue = blue
        }, token);

    private static async Task Populate(PdfDocumentBuilder builder, string preset, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        if (preset == "geometry")
        {
            // The fixed source has MediaBox [12.125 -3.5 612.625 400.75].
            using (var input = PageImportSample.OpenGeometrySource())
            using (var source = PdfDocument.Open(input, OpenOptions(), token))
                builder.ImportPages(source, new[] { 1 }, ImportOptions(), token);
            builder.SetPageRotation(0, 90, token);
            var geometryFont = await Font(builder, mode, token).ConfigureAwait(false);
            Stamp(builder, geometryFont, "Baseline (40,100), stamp 0", PdfStampLayer.Overlay, 40, 100, token, size: 14);
            Stamp(builder, geometryFont, "Stamp 90; page Rotate 90", PdfStampLayer.Underlay, 400, 80, token,
                rotation: 90, blue: .8m, size: 14);
            return;
        }
        if (preset == "imported")
        {
            // Source uses its own font/image names. Import finishes before source disposal.
            await using (var input = new MemoryStream(new byte[ByteLimit], writable: true))
            {
                input.SetLength(0);
                await using (var sourceBuilder = Builder())
                {
                    var sourceResources = await Register(sourceBuilder, mode, token).ConfigureAwait(false);
                    _ = Original(sourceBuilder, sourceResources, token);
                    sourceBuilder.Save(input, SaveOptions(), token);
                }
                input.Position = 0;
                using var source = PdfDocument.Open(input, OpenOptions(), token);
                builder.ImportPages(source, new[] { 0 }, ImportOptions(), token);
            }
            // Independent destination registration deliberately reuses the normal font ID namespace.
            var destinationFont = await Font(builder, mode, token).ConfigureAwait(false);
            Stamp(builder, destinationFont, "Copied page overlay", PdfStampLayer.Overlay, 40, 650, token, red: .8m);
            Stamp(builder, destinationFont, "Under copied image", PdfStampLayer.Underlay, 60, 440, token, green: .7m);
            Stamp(builder, destinationFont, "Under copied vector", PdfStampLayer.Underlay, 60, 280, token, blue: .8m);
            return;
        }
        var resources = await Register(builder, mode, token).ConfigureAwait(false);
        var page = Original(builder, resources, token);
        switch (preset)
        {
            case "overlay":
                Stamp(builder, resources.Font, "Opaque black overlay", PdfStampLayer.Overlay, 40, 650, token);
                Stamp(builder, resources.Font, "Color over original image", PdfStampLayer.Overlay, 60, 440, token, red: .8m, size: 16);
                Stamp(builder, resources.Font, "Color over original vector", PdfStampLayer.Overlay, 60, 280, token, green: .8m, size: 16);
                break;
            case "underlay":
                Stamp(builder, resources.Font, "Visible underlay", PdfStampLayer.Underlay, 40, 650, token, blue: .8m);
                Stamp(builder, resources.Font, "Under image", PdfStampLayer.Underlay, 60, 440, token, red: .8m);
                Stamp(builder, resources.Font, "Under vector", PdfStampLayer.Underlay, 60, 280, token, green: .8m);
                break;
            case "rotations":
                Stamp(builder, resources.Font, "Cardinal 0", PdfStampLayer.Overlay, 40, 650, token);
                Stamp(builder, resources.Font, "Cardinal 90", PdfStampLayer.Overlay, 330, 420, token, rotation: 90, blue: .8m);
                Stamp(builder, resources.Font, "Cardinal 180", PdfStampLayer.Underlay, 550, 650, token, rotation: 180, red: .8m);
                Stamp(builder, resources.Font, "Cardinal 270", PdfStampLayer.Overlay, 500, 570, token, rotation: 270, green: .7m);
                Stamp(builder, resources.Font, "Rounded 33 degrees", PdfStampLayer.Overlay, 300, 100, token, rotation: 33, red: .6m, blue: .6m);
                break;
            case "order":
                Stamp(builder, resources.Font, "Overlay first", PdfStampLayer.Overlay, 40, 650, token, blue: .8m);
                Stamp(builder, resources.Font, "Underlay first", PdfStampLayer.Underlay, 40, 600, token, red: .8m);
                Stamp(builder, resources.Font, "Overlay second", PdfStampLayer.Overlay, 40, 650, token, red: .8m);
                Stamp(builder, resources.Font, "Underlay second", PdfStampLayer.Underlay, 40, 600, token, blue: .8m);
                // Added later, these still belong to the original middle block.
                page.DrawText(resources.Font, "Later ordinary text", 40, 650, 20, token);
                page.DrawImage(resources.Image, 40, 590, 250, 40, token);
                break;
            case "isolation":
                // Balanced original block, but its final clip/CTM would contaminate a naive append.
                page.MoveTo(40, 400, token); page.LineTo(290, 400, token);
                page.LineTo(290, 500, token); page.LineTo(40, 500, token);
                page.ClosePath(token); page.Clip(PdfFillRule.Nonzero, token); page.EndPath(token);
                page.Transform(.5m, 0, 0, .5m, 100, 100, token);
                Stamp(builder, resources.Font, "Overlay outside original clip", PdfStampLayer.Overlay, 40, 650, token, red: .8m);
                Stamp(builder, resources.Font, "Underlay outside original clip", PdfStampLayer.Underlay, 40, 600, token, blue: .8m);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(preset));
        }
        token.ThrowIfCancellationRequested();
    }

    internal static async Task<byte[]> Download(string preset, PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token, bool compressed = false)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        byte[] response;
        await using (var output = new MemoryStream(new byte[ByteLimit], writable: true))
        {
            output.SetLength(0);
            await using (var builder = Builder())
            {
                await Populate(builder, preset, mode, token).ConfigureAwait(false);
                if (asynchronous) await builder.SaveAsync(output, SaveOptions(compressed), token).ConfigureAwait(false);
                else builder.Save(output, SaveOptions(compressed), token);
            }
            token.ThrowIfCancellationRequested(); response = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return response;
    }
    internal static async Task<object> Describe(string preset, PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token, bool compressed = false)
    {
        var bytes = await Download(preset, mode, asynchronous, token, compressed).ConfigureAwait(false);
        Description[] pages;
        using (var input = new MemoryStream(bytes, writable: false))
        using (var document = PdfDocument.Open(input, OpenOptions(), token))
        {
            pages = new Description[document.PageCount];
            for (var i = 0; i < pages.Length; i++)
            {
                token.ThrowIfCancellationRequested(); var info = document.GetPageInfo(i, token);
                var text = document.GetPageText(i, new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 8192 }, token);
                pages[i] = new(i, info.MediaBox, info.CropBox, info.Rotation, text.Text, text.Glyphs.Count);
            }
        }
        token.ThrowIfCancellationRequested();
        return new { verification = "deferred", preset, embedding = mode.ToString(), asynchronous, compressed, outputBytes = bytes.Length, pages,
            declaredNoncardinalMatrix = preset == "rotations" ? new[] { .838671m, .544639m, -.544639m, .838671m, 300m, 100m } : null,
            note = "Detached reader geometry/text. Matrix is declared recipe data, not a parsed observation. Extraction includes occluded text; this is not pixel, resource-collision, privacy or rendering proof." };
    }
    internal static async Task QuotaRefusal(bool underlay, CancellationToken token)
    {
        await using var builder = Builder(stampLimit: 1);
        var font = await Font(builder, PdfFontEmbeddingMode.Subset, token).ConfigureAwait(false);
        _ = builder.AddPage(new PdfPageSize(612, 792));
        var layer = underlay ? PdfStampLayer.Underlay : PdfStampLayer.Overlay;
        Stamp(builder, font, "First stamp", layer, 40, 650, token);
        Stamp(builder, font, "Refused second stamp", layer, 40, 600, token);
    }
}
