using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web;

// Integrated public I27 consumer recipes; verification remains deferred.
internal static partial class OpenTypeFontSample
{
    private const int OutputLimit = 1_048_576, FontLimit = 524_288, CollectionLimit = 1_048_576;
    private const string Status = "Implemented; verification deferred";
    internal static readonly string[] Presets = ["cff-regular", "cff-bold", "glyf-regular", "glyf-italic",
        "glyf-v2", "glyf-shared", "cff-collection-regular", "cff-collection-bold", "cff-shared",
        "bounds", "rights", "dsig", "repertoire", "cff-subset"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal sealed record Result(byte[]? Pdf, object Description, bool Refused);
    private static Stream Slab() { var s = new MemoryStream(new byte[OutputLimit], true); s.SetLength(0); return s; }
    private static byte[] ReadAsset(string name, int limit, CancellationToken token)
    {
        using var source = typeof(OpenTypeFontSample).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("A fixed licensed OpenType asset is missing.");
        if (source.Length > limit) throw new InvalidOperationException("A fixed font exceeds its sample cap.");
        var bytes = new byte[checked((int)source.Length)]; var at = 0;
        while (at < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            var n = source.Read(bytes.AsSpan(at, Math.Min(1024, bytes.Length - at)));
            if (n == 0) throw new InvalidOperationException("A fixed font is truncated.");
            at += n;
        }
        return bytes;
    }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 1, MaxStampsPerPage = 8, MaxIndirectObjects = 256,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 32, MaxTextCodeUnitsPerRun = 1024,
        MaxLifetimeTextCodeUnits = 8192, MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 500_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfFontOptions FontOptions(PdfFontEmbeddingMode mode) => new()
    {
        LeaveOpen = true, MaxInputBytes = FontLimit, MaxTables = 32, MaxGlyphs = 4096,
        EmbeddingMode = mode, MaxSubsetBytes = FontLimit, MaxSubsetDepth = 64, MaxSubsetEdges = 65_536,
        MaxCffIndexEntries = 8192, MaxCffGlyphNameBytes = 127, MaxCffStepsPerGlyph = 1_000_000
    };
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 256,
        MaxTokenBytes = 8192, MaxCollectionEntries = 8192, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 32, MaxFilterChainLength = 4,
        MaxPredictorRowBytes = 65_536, MaxImageResources = 1, MaxImageMaskResources = 1,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 500_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfImportOptions ImportOptions() => new()
    { MaxPagesPerImport = 8, MaxCopiedBytes = 4_194_304, MaxClosureObjects = 256, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
    private static PdfSaveOptions SaveOptions() => new()
    { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };

    internal static async Task<Result> Run(string preset, bool asynchronous, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipe = CancellationTokenSource.CreateLinkedTokenSource(token);
        recipe.CancelAfter(TimeSpan.FromSeconds(180)); token = recipe.Token;
        var cff = preset.StartsWith("cff", StringComparison.Ordinal) || preset == "repertoire";
        var collection = !cff || preset.StartsWith("cff-collection", StringComparison.Ordinal) || preset == "cff-shared";
        var face = preset is "glyf-italic" or "cff-collection-bold" ? 1 : 0;
        var control = preset is "bounds" or "rights" or "dsig" ? preset : "none";
        if (preset == "cff-subset") mode = PdfFontEmbeddingMode.Subset;
        var operation = asynchronous ? collection ? "EmbedOpenTypeCollectionFontAsync" : "EmbedOpenTypeFontAsync"
            : collection ? "EmbedOpenTypeCollectionFont" : "EmbedOpenTypeFont";
        try
        {
            var fixture = collection ? CollectionFixture(cff, preset == "glyf-v2", preset.EndsWith("shared", StringComparison.Ordinal), control, token)
                : ReadAsset(preset == "cff-bold" ? "sample-i27-sourcesans-bold.otf" : "sample-i27-sourcesans-regular.otf", FontLimit, token);
            using var builder = Builder();
            PdfFont font;
            using (var source = new MemoryStream(fixture, false))
            {
                font = collection
                ? asynchronous ? await builder.EmbedOpenTypeCollectionFontAsync(source, face,
                    new PdfFontCollectionOptions { MaxInputBytes = CollectionLimit, MaxFaces = 2, FontOptions = FontOptions(mode) }, token).ConfigureAwait(false)
                    : builder.EmbedOpenTypeCollectionFont(source, face,
                    new PdfFontCollectionOptions { MaxInputBytes = CollectionLimit, MaxFaces = 2, FontOptions = FontOptions(mode) }, token)
                : asynchronous ? await builder.EmbedOpenTypeFontAsync(source, FontOptions(mode), token).ConfigureAwait(false)
                    : builder.EmbedOpenTypeFont(source, FontOptions(mode), token);
            }
            // Registration must own the selected program before its source closes.
            operation = "DrawText";
            var text = preset == "repertoire" ? "Beyond Latin: \u03a9" : "Hamburgefonts 0123 !?";
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawText(font, text, 40, 720, 24, token);
            page.DrawText(font, "Same font resource reused", 40, 680, 14, token);
            builder.AddTextStamp(0, font, "Selected face stamp", new PdfTextStampOptions
            { X = 40, Y = 620, FontSize = 14, Layer = PdfStampLayer.Overlay }, token);
            using (var plan = PdfParagraphLayout.Plan(builder,
                [new PdfParagraph("The same selected face is measured and emitted by optional layout.",
                    new PdfParagraphStyle { Font = font, FontSize = 16, LineHeight = 24 })],
                new PdfParagraphLayoutOptions { MaxPages = 2, MaxParagraphs = 2, MaxLines = 16,
                    MaxInputCodeUnits = 256, MaxLayoutAttempts = 128, MaxWork = 1_000_000,
                    MaxAccountedStorageBytes = 1_048_576, Deadline = TimeSpan.FromSeconds(20) }, token))
                PdfParagraphLayout.Emit(plan, token);
            using var first = Slab();
            operation = asynchronous ? "SaveAsync" : "Save";
            await Save(builder, first, asynchronous, token).ConfigureAwait(false);
            using var second = Slab();
            await Save(builder, second, asynchronous, token).ConfigureAwait(false);
            first.Position = 0;
            operation = asynchronous ? "OpenAsync" : "Open";
            var reader = asynchronous ? await PdfDocument.OpenAsync(first, OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(first, OpenOptions(), token);
            using var target = Builder(); string originalText;
            try
            {
                operation = asynchronous ? "GetPageTextAsync" : "GetPageText";
                var extracted = asynchronous ? await reader.GetPageTextAsync(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token).ConfigureAwait(false)
                    : reader.GetPageText(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token);
                originalText = extracted.Text;
                operation = asynchronous ? "ImportPagesAsync" : "ImportPages";
                if (asynchronous) await target.ImportPagesAsync(reader, [0, 1, 0], ImportOptions(), token).ConfigureAwait(false);
                else target.ImportPages(reader, [0, 1, 0], ImportOptions(), token);
            }
            finally { if (asynchronous) await reader.DisposeAsync().ConfigureAwait(false); else reader.Dispose(); }
            using var combined = Slab(); operation = asynchronous ? "SaveAsync" : "Save";
            await Save(target, combined, asynchronous, token).ConfigureAwait(false);
            combined.Position = 0;
            operation = asynchronous ? "OpenAsync" : "Open";
            var reopened = asynchronous ? await PdfDocument.OpenAsync(combined, OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(combined, OpenOptions(), token);
            using var final = Builder(); string copiedText;
            try
            {
                operation = asynchronous ? "GetPageTextAsync" : "GetPageText";
                var extracted = asynchronous ? await reopened.GetPageTextAsync(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token).ConfigureAwait(false)
                    : reopened.GetPageText(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token);
                copiedText = extracted.Text;
                operation = asynchronous ? "ImportPagesAsync" : "ImportPages";
                if (asynchronous) await final.ImportPagesAsync(reopened, [0, 1, 2], ImportOptions(), token).ConfigureAwait(false);
                else final.ImportPages(reopened, [0, 1, 2], ImportOptions(), token);
            }
            finally { if (asynchronous) await reopened.DisposeAsync().ConfigureAwait(false); else reopened.Dispose(); }
            using var output = Slab(); operation = asynchronous ? "SaveAsync" : "Save";
            await Save(final, output, asynchronous, token).ConfigureAwait(false);
            operation = asynchronous ? "SaveRevisionAsync" : "SaveRevision";
            var revised = await AppendRevision(output, asynchronous, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); var bytes = revised.Pdf;
            return new(bytes, new { status = Status, preset, asynchronous, face, mode = mode.ToString(), originalText, copiedText,
                pageCount = 3, outputBytes = bytes.Length, firstSaveBytes = first.Length, secondSaveBytes = second.Length,
                registrationSourceClosedBeforeDrawing = true,
                revision = revised.Report, latestVersion = revised.Version, revisedText = revised.Text,
                limits = Limits(), note = "Public consumer recipe; no byte-equality, measured reuse, rendering or glyph-oracle claim." }, false);
        }
        catch (PdfException error) when (Expected(preset, error, operation, cff && mode == PdfFontEmbeddingMode.Subset))
        {
            token.ThrowIfCancellationRequested();
            return new(null, new { status = Status, preset, asynchronous, error.Code, error.FeatureId, error.Operation,
                error.LimitName, limits = Limits(), note = "Expected fixed-control refusal only; no fallback, font repair or license inference." }, true);
        }
    }
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    { if (asynchronous) await builder.SaveAsync(output, SaveOptions(), token).ConfigureAwait(false); else builder.Save(output, SaveOptions(), token); }
    private static bool Expected(string preset, PdfException e, string operation, bool cffSubset)
        => e.Operation == operation && ((e.Code == "UnsupportedFeature" && e.FeatureId == "PDF-013" &&
            (cffSubset || preset is "rights" or "dsig")) ||
            (preset == "bounds" && e.Code == "MalformedInput" && e.FeatureId == "PDF-013") ||
            (preset == "repertoire" && operation == "DrawText" && e.Code == "UnsupportedFeature" && e.FeatureId is "PDF-012" or "PDF-013"));
    private static object Limits() => new { outputBytes = OutputLimit, sourceFontBytes = FontLimit, collectionBytes = CollectionLimit,
        maxPages = 8, perOwnerLogicalStorageBytes = 67_108_864, sampleBufferAllowanceBytes = 16_777_216,
        note = "Finite logical reservations; no measured allocation, CPU, peak-memory or native safety evidence. Each font owner also has finite work/deadline limits." };
}
