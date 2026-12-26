namespace OpenNetPdf.Samples.Web;

internal static partial class CodecSample
{
    private static readonly (string Recipe, string Preset)[] JourneyProfiles =
    [
        ("jpeg-progressive", "rgb"), ("fax-2d", "mixed"), ("tiff-lzw", "gray16-lzw-predictor"),
        ("jbig2-mmr", "mmr"), ("jbig2-arithmetic", "generic-0"), ("jbig2-arithmetic", "refinement-0"),
        ("jbig2-text", "retained-context"), ("jbig2-halftone", "skip"), ("tiff-basic", "rgba8-tile"),
        ("jp2-lossless", "rgb"), ("jp2-lossy", "rgb"), ("jp2-alpha", "rgba")
    ];

    private static PdfDocumentBuilder JourneyBuilder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 2, MaxImages = 16, MaxIndirectObjects = 1024, MaxStampsPerPage = 4,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 65_536, MaxImageRowBytes = 1024, MaxImageCodecRecords = 8192,
        MaxImageCodecDepth = 16, MaxImageCodecScratchBytes = 4_194_304,
        MaxJbig2Segments = 128, MaxJbig2Symbols = 256, MaxJbig2SymbolPixels = 65_536,
        MaxJpxTiles = 16, MaxJpxTileParts = 64, MaxJpxCodeBlocks = 256, MaxJpxPackets = 2048,
        MaxJpxLayers = 16, MaxJpxDecompositionLevels = 8, MaxJpegScans = 64,
        MaxTiffDirectories = 8, MaxTiffBlocks = 64,
        MaxPatterns = 8, MaxPatternDepth = 12, MaxPatternInvocations = 256, MaxPatternDataBytes = 65_536,
        MaxTransparencyStates = 32, MaxTransparencyGroups = 16, MaxSoftMasks = 8,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 256,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 24,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxLifetimeImageDecodedBytes = 4_194_304, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 40_000_000, MaxLifetimeWork = 400_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions JourneyOpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 1024,
        MaxImageResources = 16, MaxImageMaskResources = 16,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 65_536, MaxImageRowBytes = 1024, MaxImageCodecRecords = 8192,
        MaxImageCodecDepth = 16, MaxImageCodecScratchBytes = 4_194_304,
        MaxJbig2Segments = 128, MaxJbig2Symbols = 256, MaxJbig2SymbolPixels = 65_536,
        MaxJpxTiles = 16, MaxJpxTileParts = 64, MaxJpxCodeBlocks = 256, MaxJpxPackets = 2048,
        MaxJpxLayers = 16, MaxJpxDecompositionLevels = 8, MaxJpegScans = 64,
        MaxTiffDirectories = 8, MaxTiffBlocks = 64,
        MaxPatterns = 8, MaxPatternDepth = 12, MaxPatternInvocations = 256, MaxPatternDataBytes = 65_536,
        MaxTransparencyStates = 32, MaxTransparencyGroups = 16, MaxSoftMasks = 8,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 256,
        MaxTokenBytes = 8192, MaxCollectionEntries = 8192, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 24,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxLifetimeImageDecodedBytes = 4_194_304, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 40_000_000, MaxLifetimeWork = 400_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<PdfFont> JourneyFont(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = Resource("sample-abeezee.ttf");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512, MaxSubsetBytes = 65_536,
            MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(input, options, token);
    }

    private static async Task JourneySave(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            ImageCompression = PdfContentCompression.Flate, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }

    private static async Task<PdfDocument> JourneyOpen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(input, JourneyOpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, JourneyOpenOptions(), token);
    }

    private static async Task JourneyClose(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    private static async Task<object[]> JourneyDescribe(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var pages = new object[document.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096,
                MaxFormDepth = 16, MaxFormInvocations = 256, Deadline = TimeSpan.FromSeconds(30) };
            var text = asynchronous ? await document.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                : document.GetPageText(index, options, token);
            pages[index] = new { index, geometry = document.GetPageInfo(index, token), text = text.Text };
        }
        return pages;
    }

    internal static async Task<Result> RunJourney(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = JourneyBuilder();
        var font = await JourneyFont(builder, asynchronous, token).ConfigureAwait(false);
        var images = new PdfImage[JourneyProfiles.Length];
        var decoded = new object[images.Length];
        using (var raw = Slab(65_536))
        {
            for (var index = 0; index < images.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var profile = JourneyProfiles[index];
                images[index] = await Register(builder, profile.Recipe, profile.Preset, asynchronous, token).ConfigureAwait(false);
                raw.Position = 0; raw.SetLength(0);
                var options = new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = 65_536 };
                var info = asynchronous
                    ? await builder.DecodeImageAsync(images[index], raw, options, token).ConfigureAwait(false)
                    : builder.DecodeImage(images[index], raw, options, token);
                var preview = new byte[(int)Math.Min(48, raw.Length)];
                raw.Position = 0; raw.ReadExactly(preview);
                decoded[index] = new { recipe = profile.Recipe, preset = profile.Preset, info,
                    sampleBytes = raw.Length, preview = Convert.ToHexString(preview) };
            }
        }

        var group = builder.BeginTransparencyGroup(new()
        { Bounds = new PdfPageBox(0, 0, 240, 220), BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb }, token);
        for (var index = 0; index < images.Length; index++)
            group.DrawImage(images[index], index % 4 * 60, 160 - index / 4 * 60, 52, 52, token);
        var montage = group.Complete(token);
        var cell = builder.BeginTilingPattern(new()
        { Bounds = new PdfPageBox(0, 0, 260, 240), XStep = 260, YStep = 240 }, token);
        cell.DrawTransparencyGroup(montage, 1, 0, 0, 1, 5, 5, token);
        cell.DrawImage(images[^1], 210, 185, 44, 44, token);
        var pattern = cell.Complete(token);
        for (var index = 0; index < 2; index++)
        {
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.SetBlendingColorSpace(PdfBlendingColorSpace.DeviceRgb, token);
            page.DrawText(font, "Codec journey: shared native image graph", 28, 752, 15, token);
            page.DrawTransparencyGroup(montage, 1, 0, 0, 1, 30, 440, token);
            page.SetFillPattern(pattern, default, token);
            page.MoveTo(28, 100, token); page.LineTo(580, 100, token);
            page.LineTo(580, 400, token); page.LineTo(28, 400, token);
            page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
            page.SetFillGray(0, token);
            page.DrawText(font, "One image handle is shared by page, group and pattern cell", 28, 65, 11, token);
            page.DrawImage(images[6], 450, 450, 96, 96, token); // Reuse the symbol/text image and its actual globals.
            page.SetTransparency(new() { NonstrokingAlpha = 0 }, token);
        }

        using var generated = Slab();
        await JourneySave(builder, generated, asynchronous, token).ConfigureAwait(false);
        using var target = JourneyBuilder();
        var targetFont = await JourneyFont(target, asynchronous, token).ConfigureAwait(false);
        var targetImage = await Register(target, "jpeg-progressive", "rgb", asynchronous, token).ConfigureAwait(false);
        var front = target.AddPage(new PdfPageSize(612, 792));
        front.DrawImage(targetImage, 30, 500, 100, 100, token); // Existing resources force a real owner/name merge.
        var source = await JourneyOpen(generated, asynchronous, token).ConfigureAwait(false);
        object[] original;
        try
        {
            original = await JourneyDescribe(source, asynchronous, token).ConfigureAwait(false);
            var import = new PdfImportOptions { MaxPagesPerImport = 3, MaxCopiedBytes = 4_194_304,
                MaxClosureObjects = 1024, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await target.ImportPagesAsync(source, [1, 0, 1], import, token).ConfigureAwait(false);
            else target.ImportPages(source, [1, 0, 1], import, token);
        }
        finally { await JourneyClose(source, asynchronous).ConfigureAwait(false); }
        generated.Dispose();
        target.AddTextStamp(1, targetFont, "Opaque underlay", new()
        { X = 28, Y = 115, FontSize = 14, Layer = PdfStampLayer.Underlay }, token);
        target.AddTextStamp(1, targetFont, "Opaque overlay after alpha-zero content", new()
        { X = 28, Y = 85, FontSize = 14, Layer = PdfStampLayer.Overlay }, token);
        target.ResizePage(1, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        target.ResizePage(2, new PdfPageSize(500, 700), PdfPageResizeMode.BoxOnly, token);
        target.RemovePage(0, token); // Drop the destination-only image while retaining the three imported copies.
        using var rewritten = Slab();
        await JourneySave(target, rewritten, asynchronous, token).ConfigureAwait(false);
        var reopened = await JourneyOpen(rewritten, asynchronous, token).ConfigureAwait(false);
        object[] rewrittenPages;
        try { rewrittenPages = await JourneyDescribe(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await JourneyClose(reopened, asynchronous).ConfigureAwait(false); }
        rewritten.Position = 0;
        using var revised = Slab();
        var changes = new PdfRevisionChanges { PageRotations = [new(2, 90)], ReplaceDocumentInfo = true,
            DocumentInfo = new() { Title = "Mixed codec graph after typed revision", Author = "Ashley Marques" } };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 40_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var revision = asynchronous
            ? await PdfRevisionWriter.SaveAsync(rewritten, revised, changes, JourneyOpenOptions(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(rewritten, revised, changes, JourneyOpenOptions(), revisionOptions, token);
        var latest = await JourneyOpen(revised, asynchronous, token).ConfigureAwait(false);
        object[] revisedPages;
        try { revisedPages = await JourneyDescribe(latest, asynchronous, token).ConfigureAwait(false); }
        finally { await JourneyClose(latest, asynchronous).ConfigureAwait(false); }
        var controls = new object[4];
        string[] selectors = ["malformed-tiff", "associated-alpha", "decode-output-limit", "jbig2-truncated"];
        for (var index = 0; index < selectors.Length; index++)
            controls[index] = await Control(selectors[index], asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(revised.ToArray(), [], new
        {
            status = BaselineStatus, recipe = "journey", asynchronous, decoded, original, rewrittenPages, revisedPages,
            revision, controls, sourceClosedBeforeCopiedSave = true, outputBytes = revised.Length,
            limits = new { maxPages = 8, maxOutputBytes = OutputLimit, imageDimension = 64, maxImagePixels = 4096,
                codecScratchBytes = 4_194_304, storageBytesPerOwner = 67_108_864,
                operationWork = 40_000_000, lifetimeWork = 400_000_000, recipeDeadlineSeconds = 180,
                buffers = "Three fixed 1 MiB output slabs, one reused 64 KiB decode slab, detached response at most 1 MiB." },
            limitation = "Canonical samples and structural text/geometry observations are not page rendering, color management, independent sample oracles or performance evidence. Typed revisions preserve painting resources. No signature or byte-prefix validation is claimed. All executable verification remains deferred."
        });
    }
}
