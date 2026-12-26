namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static PdfDocumentBuilder JourneyBuilder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 8, MaxImages = 8, MaxIndirectObjects = 512,
        MaxColorSpaces = 128, MaxColorComponents = 16, MaxColorSpaceDepth = 16,
        MaxColorDataBytes = 131_072, MaxIccProfiles = 16, MaxIccProfileBytes = 8192,
        MaxIccTags = 32, MaxIccCurveSamples = 1024, MaxIccTableEntries = 4096,
        MaxFunctions = 64, MaxFunctionSamples = 1024, MaxPatternDataBytes = 65_536,
        MaxPatterns = 4, MaxShadings = 4, MaxMeshRecords = 16, MaxPatternDepth = 16,
        MaxTransparencyStates = 32, MaxTransparencyGroups = 8, MaxTransparencyDepth = 16, MaxSoftMasks = 8,
        MaxOutputIntents = 4, MaxOutputIntentTextBytes = 4096,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 65_536, MaxImageRowBytes = 1024,
        MaxContentCommandsPerPage = 512, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 8_388_608, MaxStampsPerPage = 4,
        MaxTextCodeUnitsPerRun = 128, MaxLifetimeTextCodeUnits = 8192,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 256_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions JourneyOpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 4, MaxIndirectObjects = 512,
        MaxColorSpaces = 128, MaxColorComponents = 16, MaxColorSpaceDepth = 16,
        MaxColorDataBytes = 131_072, MaxIccProfiles = 16, MaxIccProfileBytes = 8192,
        MaxIccTags = 32, MaxIccCurveSamples = 1024, MaxIccTableEntries = 4096,
        MaxFunctions = 64, MaxFunctionSamples = 1024, MaxPatternDataBytes = 65_536,
        MaxPatterns = 4, MaxShadings = 4, MaxMeshRecords = 16, MaxPatternDepth = 16,
        MaxTransparencyStates = 32, MaxTransparencyGroups = 8, MaxTransparencyDepth = 16, MaxSoftMasks = 8,
        MaxOutputIntents = 4, MaxOutputIntentTextBytes = 4096,
        MaxImageResources = 8, MaxImageMaskResources = 8, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 65_536,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 256_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<PdfDocument> JourneyOpen(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(stream, JourneyOpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(stream, JourneyOpenOptions(), token);
    }

    private static async Task<PdfFont> JourneyFont(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512, MaxSubsetBytes = 65_536,
            MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(input, options, token);
    }

    private static async Task<object> JourneyDescribe(Stream stream, bool asynchronous, CancellationToken token)
    {
        var document = await JourneyOpen(stream, asynchronous, token).ConfigureAwait(false);
        try
        {
            var text = new string[document.PageCount];
            for (var i = 0; i < text.Length; i++)
            {
                var options = new PdfTextExtractionOptions { MaxGlyphs = 2048, MaxTextCodeUnits = 2048,
                    Deadline = TimeSpan.FromSeconds(30) };
                var result = asynchronous ? await document.GetPageTextAsync(i, options, token).ConfigureAwait(false)
                    : document.GetPageText(i, options, token);
                text[i] = result.Text;
            }
            return new { pageCount = document.PageCount, pageText = text, bytes = stream.Length };
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
    }

    private static async Task JourneyImport(PdfDocumentBuilder target, PdfDocument source, int[] pages,
        PdfOutputIntentImportMode mode, bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions { MaxPagesPerImport = 3, MaxCopiedBytes = 4_194_304,
            MaxClosureObjects = 512, MaxReferenceDepth = 32, OutputIntents = mode,
            Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await target.ImportPagesAsync(source, pages, options, token).ConfigureAwait(false);
        else target.ImportPages(source, pages, options, token);
    }

    private static async Task<Result> Journey(string preset, bool asynchronous, CancellationToken token)
    {
        if (preset is not ("mixed-graph" or "intent-conflict")) throw new ArgumentOutOfRangeException(nameof(preset));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        if (preset == "intent-conflict") return await JourneyIntentConflict(asynchronous, token).ConfigureAwait(false);
        using var authored = JourneyBuilder();
        var font = await JourneyFont(authored, asynchronous, token).ConfigureAwait(false);
        await JourneySource(authored, font, asynchronous, token).ConfigureAwait(false);
        using var generated = Slab();
        await Save(authored, generated, asynchronous, token).ConfigureAwait(false);
        var original = await JourneyDescribe(generated, asynchronous, token).ConfigureAwait(false);
        using var target = JourneyBuilder();
        var stampFont = await JourneyFont(target, asynchronous, token).ConfigureAwait(false);
        var own = await Space(target, "calibrated", "rgb", asynchronous, token).ConfigureAwait(false);
        var front = target.AddPage(new PdfPageSize(612, 792));
        front.SetDefaultColorSpaces(new() { Rgb = own.Space }, token);
        front.SetFillColor(own.Space, own.Components, token);
        front.DrawText(stampFont, "Independent destination resources", 32, 740, 14, token);
        var source = await JourneyOpen(generated, asynchronous, token).ConfigureAwait(false);
        try
        {
            await JourneyImport(target, source, [1, 0], PdfOutputIntentImportMode.PreserveCompatible, asynchronous, token).ConfigureAwait(false);
            await JourneyImport(target, source, [1], PdfOutputIntentImportMode.PreserveCompatible, asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        generated.Dispose();
        target.AddTextStamp(1, stampFont, "Opaque underlay", new()
            { X = 32, Y = 100, FontSize = 13, Layer = PdfStampLayer.Underlay }, token);
        target.AddTextStamp(1, stampFont, "Opaque overlay after inherited overprint", new()
            { X = 32, Y = 75, FontSize = 13, Layer = PdfStampLayer.Overlay }, token);
        target.ResizePage(1, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        target.ResizePage(2, new PdfPageSize(500, 700), PdfPageResizeMode.BoxOnly, token);
        target.RemovePage(0, token);
        using var rewritten = Slab(); using var repeated = Slab();
        await Save(target, rewritten, asynchronous, token).ConfigureAwait(false);
        await Save(target, repeated, asynchronous, token).ConfigureAwait(false);
        var rewrittenPages = await JourneyDescribe(rewritten, asynchronous, token).ConfigureAwait(false);
        rewritten.Position = 0; using var revised = Slab();
        var changes = new PdfRevisionChanges { PageRotations = [new(0, 180)], ReplaceDocumentInfo = true,
            DocumentInfo = new() { Title = "Native colors after typed revision" } };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 32_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var revision = asynchronous ? await PdfRevisionWriter.SaveAsync(rewritten, revised, changes,
            JourneyOpenOptions(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(rewritten, revised, changes, JourneyOpenOptions(), revisionOptions, token);
        var revisedPages = await JourneyDescribe(revised, asynchronous, token).ConfigureAwait(false);
        return new(revised.ToArray(), new { status = StatusFor("journey"), recipe = "journey", preset, asynchronous,
            original, rewrittenPages, revisedPages, revision, repeatedSaveBytes = repeated.Length,
            sourceClosedBeforeSave = true,
            declaredExpectations = "Repeated source pages retain lexical defaults and shared native resource closures despite destination resource-name collisions. Opaque public stamps reset OP/op, OPM, rendering intent, solid color and transparency under q/Q. Null and matching-device ICC alternates share a stream; distinct CalRGB alternates do not. Compatible ordered output intents are adopted and retained through rewrite and typed revision.",
            limitation = "Page text/count/byte reports are observations when invoked, not assertions of native sharing, color fidelity, stamp reset, atomicity, visual correctness or PDF/X conformance. Verification deferred." });
    }
}
