namespace OpenNetPdf.Samples.Web;

// I28-01..03 consumers are integrated; verification remains deferred.
internal static partial class ShapingSample
{
    private const int OutputLimit = 1_048_576, FontLimit = 786_432;
    private const string Status = "Implemented; verification deferred";
    internal static string DeliveryStatus(string preset) => Status;
    internal static readonly string[] Presets = ["latin-ligatures", "latin-mark", "latin-stacked-marks",
        "arabic-joined", "arabic-lam-alef", "arabic-vocalized", "arabic-zwj", "arabic-zwnj",
        "latin-stamps", "arabic-stamps", "unsupported", "glyph-quota"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal sealed record Result(byte[]? Pdf, object Description, bool Refused);
    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 1, MaxStampsPerPage = 8, MaxIndirectObjects = 256,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 500_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 256,
        MaxTokenBytes = 8192, MaxCollectionEntries = 8192, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 8_388_608, MaxContentOperatorsPerPage = 8192,
        MaxGraphicsStateDepth = 32, MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 500_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfSaveOptions SaveOptions() => new()
    { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
    private static PdfImportOptions ImportOptions() => new()
    { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304, MaxClosureObjects = 256,
        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
    private static PdfShapingOptions ShapeOptions(bool arabic, bool quota = false) => new()
    {
        Script = arabic ? PdfShapingScript.Arabic : PdfShapingScript.Latin,
        Direction = arabic ? PdfShapingDirection.RightToLeft : PdfShapingDirection.LeftToRight,
        Language = arabic ? PdfShapingLanguage.Arabic : PdfShapingLanguage.English,
        StandardLigatures = true, Kerning = true, MaxOutputGlyphs = quota ? 1 : 256,
        MaxLookupApplications = 256, MaxContextGlyphs = 64, MaxContextDepth = 16,
        MaxMarksPerCluster = 16, MaxWork = 10_000_000,
        MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfFont> Register(PdfDocumentBuilder builder, bool arabic,
        PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token)
    {
        using var source = typeof(ShapingSample).Assembly.GetManifestResourceStream(
            arabic ? "sample-i28-amiri.ttf" : "sample-i28-amserif.ttf")
            ?? throw new InvalidOperationException("A fixed licensed shaping font is missing.");
        if (source.Length > FontLimit) throw new InvalidOperationException("The fixed font exceeds its sample envelope.");
        var options = new PdfFontOptions
        {
            LeaveOpen = true, EmbeddingMode = mode, MaxInputBytes = FontLimit,
            MaxTables = 32, MaxGlyphs = 8192, MaxSubsetBytes = FontLimit,
            MaxSubsetDepth = 64, MaxSubsetEdges = 65_536
        };
        return asynchronous
            ? await builder.EmbedOpenTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(source, options, token);
        // The source closes here; registration owns the program before shaping.
    }
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    { if (asynchronous) await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false);
        else builder.Save(output, SaveOptions(), token); }
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
    { input.Position = 0; return asynchronous
        ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
        : PdfDocument.Open(input, OpenOptions(), token); }
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, bool asynchronous, CancellationToken token)
    { if (asynchronous) await builder.ImportPagesAsync(source, [0, 0], ImportOptions(), token).ConfigureAwait(false);
        else builder.ImportPages(source, [0, 0], ImportOptions(), token); }
    private static async Task<object> Read(PdfDocument document, string query, bool asynchronous, CancellationToken token)
    {
        var pages = new object[document.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var text = asynchronous
                ? await document.GetPageTextAsync(index, ExtractionOptions(), token).ConfigureAwait(false)
                : document.GetPageText(index, ExtractionOptions(), token);
            var matches = text.FindText(query, new PdfTextSearchOptions
            { MaxQueryCodeUnits = 256, MaxMatches = 32, MaxWork = 1_000_000,
                MaxAccountedStorageBytes = 1_048_576, Deadline = TimeSpan.FromSeconds(30) }, token);
            pages[index] = new { index, text.Text, glyphs = text.Glyphs, matches,
                geometry = document.GetPageInfo(index, token) };
        }
        return new { pages,
            limitation = "ActualText clusters have conservative many-to-many geometry; no caret or ink-bound promise." };
    }
    private static PdfTextExtractionOptions ExtractionOptions() => new()
    { MaxGlyphs = 4096, MaxTextCodeUnits = 4096, MaxCMapEntries = 4096,
        MaxCMapCodeUnits = 8192, MaxFormInvocations = 32, MaxFormDepth = 16,
        Deadline = TimeSpan.FromSeconds(30) };

    internal static async Task<Result> Run(string preset, bool asynchronous, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        var arabic = preset.StartsWith("arabic", StringComparison.Ordinal);
        var text = Text(preset); var operation = "RegisterFont";
        try
        {
            using var builder = Builder();
            // Stamps register a second, independently owned font after import. Keep the source
            // program subsetted so a Full Amiri stamp does not require two full programs in 1 MiB.
            var sourceMode = preset.EndsWith("stamps", StringComparison.Ordinal) ? PdfFontEmbeddingMode.Subset : mode;
            var font = await Register(builder, arabic, sourceMode, asynchronous, token).ConfigureAwait(false);
            operation = "ShapeText";
            object snapshot;
            using (var run = builder.ShapeText(font, text, ShapeOptions(arabic, preset == "glyph-quota"), token))
            {
                if (preset is "unsupported" or "glyph-quota")
                    throw new InvalidOperationException("The fixed negative shaping input unexpectedly produced a result.");
                // CPU-only preparation is synchronous. Copy the owner-bound glyph view before disposal.
                var glyphs = run.Glyphs.ToArray();
                var measurement = builder.MeasureShapedText(run, 28, token);
                var x = arabic ? 560 - measurement.Advance : 40;
                var page = builder.AddPage(new PdfPageSize(612, 792));
                operation = "DrawShapedText";
                page.DrawShapedText(run, x, 700, 28, token);
                page.DrawShapedText(run, x, 630, 28, token);
                snapshot = new { run.LogicalText, run.Script, run.Direction, run.Language,
                    run.UnitsPerEm, run.Advance, glyphs, measurement, baselineX = x,
                    metrics = "Glyph metrics are design units; measurement is PDF points and conservative vertical metrics." };
            }
            // Both commands retain snapshots after the caller result is disposed.
            operation = "Save";
            using var first = Slab(); await Save(builder, first, asynchronous, token).ConfigureAwait(false);
            using var repeated = Slab(); await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
            using var destination = Builder();
            var original = await Open(first, asynchronous, token).ConfigureAwait(false);
            object originalRead;
            try
            {
                originalRead = await Read(original, text, asynchronous, token).ConfigureAwait(false);
                await Import(destination, original, asynchronous, token).ConfigureAwait(false);
            }
            finally { await Close(original, asynchronous).ConfigureAwait(false); }
            // Source reader closes before destination edits or serialization.
            if (preset.EndsWith("stamps", StringComparison.Ordinal))
                await StampAndEdit(destination, arabic, text, mode, asynchronous, token).ConfigureAwait(false);
            using var copied = Slab(); await Save(destination, copied, asynchronous, token).ConfigureAwait(false);
            object? revision = null;
            using var appended = Slab();
            Stream final = copied;
            if (preset.EndsWith("stamps", StringComparison.Ordinal))
            {
                copied.Position = 0;
                var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)],
                    ReplaceDocumentInfo = true, DocumentInfo = new() { Title = "Shaped logical text revision" } };
                var options = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
                    MaxChangedObjects = 32, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
                    MaxWorkPerOperation = 100_000_000, Deadline = TimeSpan.FromSeconds(30) };
                revision = asynchronous
                    ? await PdfRevisionWriter.SaveAsync(copied, appended, changes, OpenOptions(), options, token).ConfigureAwait(false)
                    : PdfRevisionWriter.Save(copied, appended, changes, OpenOptions(), options, token);
                final = appended;
            }
            var reopened = await Open(final, asynchronous, token).ConfigureAwait(false);
            object recovered;
            try { recovered = await Read(reopened, text, asynchronous, token).ConfigureAwait(false); }
            finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            var pdf = ((MemoryStream)final).ToArray();
            return new(pdf, new { status = DeliveryStatus(preset), preset, asynchronous, embedding = mode.ToString(), sourceEmbedding = sourceMode.ToString(),
                snapshot, originalRead, recovered, revision, firstSaveBytes = first.Length,
                repeatedSaveBytes = repeated.Length, outputBytes = pdf.Length, pageCount = 2,
                limits = Limits(), limitation = "Authored public consumer, no execution, output equality, rendering, glyph oracle or performance evidence." }, false);
        }
        catch (PdfException error) when (operation == "ShapeText" && error.Operation == "ShapeText" &&
            error.FeatureId == "PDF-013" &&
            ((preset == "unsupported" && error.Code == "UnsupportedFeature") ||
             (preset == "glyph-quota" && error.Code == "ResourceLimitExceeded" && error.LimitName == "MaxOutputGlyphs")))
        {
            token.ThrowIfCancellationRequested();
            return new(null, new { status = DeliveryStatus(preset), preset, error.Code, error.FeatureId, error.Operation,
                error.LimitName, limits = Limits() }, true);
        }
    }
    private static object Limits() => new { maxPages = 8, outputBytes = OutputLimit, sourceFontBytes = FontLimit,
        maxInputCodeUnits = 256, maxGlyphs = 8192, maxOutputGlyphs = 256, maxTokenBytes = 8192,
        perOwnerLogicalStorageBytes = 67_108_864, shapingStorageBytes = 16_777_216,
        sampleOutputBuffersBytes = 5 * OutputLimit, recipeSeconds = 180,
        note = "Finite logical caps; font/program, text, objects, commands, work and per-operation deadlines are also bounded in source. No physical-memory measurement." };
}
