using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

// I29-01..07 public consumers are integrated; verification remains deferred.
internal static partial class TypographySample
{
    private const int OutputLimit = 1_048_576;
    private const string Status = "Implemented; verification deferred";
    internal static readonly string[] Presets = ["mixed-bidi", "mixed-rtl", "mixed-controls", "controls-only",
        "japanese", "chinese", "korean", "unsupported", "glyph-quota"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal static string Preview(string preset) => Display(Select(preset).Text);
    internal sealed record Result(byte[]? Pdf, object Description, bool Refused);
    private sealed record Segment(int Start, int Length, string Font, PdfParagraphTextProfile Profile);
    private sealed record Recipe(string Text, Segment[] Spans, PdfParagraphBaseDirection Direction, int[] Ends);
    private static Recipe Single(string text, string font, PdfParagraphTextProfile profile) =>
        new(text, [new(0, text.Length, font, profile)], PdfParagraphBaseDirection.LeftToRight, [text.Length]);
    private static Recipe Select(string preset) => preset switch
    { "japanese" => Japanese(), "chinese" => Chinese(), "korean" => Korean(), _ => Mixed(preset) };

    // Escape controls before JSON or HTML display. Razor/JSON then apply their normal escaping.
    // This is an inspection notation, never input to shaping or a reconstructed visual string.
    internal static string Display(string text)
    {
        var result = new StringBuilder(text.Length * 2);
        foreach (var scalar in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(scalar);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                result.Append("\\u").Append(scalar.Value.ToString(scalar.Value <= 65535 ? "X4" : "X8", CultureInfo.InvariantCulture));
            else result.Append(scalar.ToString());
        }
        return result.ToString();
    }
    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder(bool chinese) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 1, MaxIndirectObjects = 512,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 8192,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 134_217_728,
        MaxWorkPerOperation = chinese ? 250_000_000 : 100_000_000,
        MaxLifetimeWork = chinese ? 1_000_000_000 : 500_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 512,
        MaxTokenBytes = 8192, MaxCollectionEntries = 65_536, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 8_388_608, MaxContentOperatorsPerPage = 8192,
        MaxGraphicsStateDepth = 32, MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 250_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfSaveOptions SaveOptions() => new()
    { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
    private static async Task<PdfFont> Register(PdfDocumentBuilder builder, string name,
        bool asynchronous, CancellationToken token)
    {
        var resource = name switch
        {
            "latin" => "sample-i28-amserif.ttf", "arabic" => "sample-i28-amiri.ttf",
            "japanese" => "sample-i29-amjapanese.ttf", "chinese" => "sample-i29-amchinese.ttf",
            "korean" => "sample-i29-amkorean.ttf", _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        using var source = typeof(TypographySample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("A fixed licensed typography font is missing.");
        var ceiling = name == "chinese" ? 33_554_432 : 4_194_304;
        if (source.Length > ceiling) throw new InvalidOperationException("The fixed source exceeds its recipe ceiling.");
        var options = new PdfFontOptions
        {
            LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = ceiling, MaxSubsetBytes = ceiling, MaxTables = 64,
            MaxGlyphs = 32_768, MaxSubsetDepth = 64, MaxSubsetEdges = 1_000_000
        };
        // Explicit Subset for every fixed recipe, especially all CJK fonts. No Full retry.
        return asynchronous
            ? await builder.EmbedOpenTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(source, options, token);
    }
    private static async Task Save(PdfDocumentBuilder builder, Stream stream, bool asynchronous, CancellationToken token)
    { if (asynchronous) await builder.SaveAsync(stream, SaveOptions(), token).ConfigureAwait(false);
        else builder.Save(stream, SaveOptions(), token); }
    private static async Task<PdfDocument> Open(Stream stream, bool asynchronous, CancellationToken token)
    { stream.Position = 0; return asynchronous
        ? await PdfDocument.OpenAsync(stream, OpenOptions(), token).ConfigureAwait(false)
        : PdfDocument.Open(stream, OpenOptions(), token); }
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task<object> Read(PdfDocument document, string query, bool asynchronous, CancellationToken token)
    {
        var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096,
            MaxCMapEntries = 8192, MaxCMapCodeUnits = 16_384, MaxFormInvocations = 32,
            MaxFormDepth = 16, Deadline = TimeSpan.FromSeconds(30) };
        var pages = new object[document.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var text = asynchronous
                ? await document.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                : document.GetPageText(index, options, token);
            var matches = text.FindText(query, new PdfTextSearchOptions
            { MaxQueryCodeUnits = 256, MaxMatches = 32, MaxWork = 1_000_000,
                MaxAccountedStorageBytes = 1_048_576, Deadline = TimeSpan.FromSeconds(30) }, token);
            // Never serialize raw text-bearing public records: escape controls explicitly.
            pages[index] = new { index, logicalTextEscaped = Display(text.Text),
                glyphCount = text.Glyphs.Count, matchCount = matches.Count,
                geometry = document.GetPageInfo(index, token) };
        }
        return new { queryEscaped = Display(query), pages };
    }

    internal static async Task<Result> Run(string preset, bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromSeconds(180)); token = request.Token;
        var recipe = Select(preset); var operation = "RegisterFont";
        try
        {
            using var builder = Builder(preset == "chinese");
            var fonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal);
            foreach (var segment in recipe.Spans)
                if (!fonts.ContainsKey(segment.Font))
                    fonts.Add(segment.Font, await Register(builder, segment.Font, asynchronous, token).ConfigureAwait(false));
            var spans = recipe.Spans.Select(s => new PdfParagraphFontSpan
            { Utf16Start = s.Start, Utf16Length = s.Length, Font = fonts[s.Font], Profile = s.Profile }).ToArray();
            operation = "ShapeParagraph";
            object snapshot;
            using (var paragraph = builder.ShapeParagraph(recipe.Text, spans, new PdfParagraphShapingOptions
            {
                BaseDirection = recipe.Direction, LineEnds = recipe.Ends, MaxFontSpans = 16,
                MaxLines = 8, MaxRuns = 64, MaxFontTrials = 128,
                MaxOutputGlyphs = preset == "glyph-quota" ? 1 : 512,
                MaxWork = 10_000_000, MaxAccountedStorageBytes = 16_777_216,
                Deadline = TimeSpan.FromSeconds(30)
            }, token))
            {
                if (preset is "unsupported" or "glyph-quota")
                    throw new InvalidOperationException("The fixed negative paragraph input unexpectedly produced a result.");
                string FontName(PdfFont font) => fonts.First(p => ReferenceEquals(p.Value, font)).Key;
                // Copy all owner-bound views while live. Font handles are represented by fixed labels.
                var glyphs = paragraph.Glyphs.Select(g => new { font = FontName(g.Font), g.GlyphId,
                    g.Utf16Start, g.Utf16Length, g.ResolvedLevel, g.X, g.Y, g.XAdvance, g.YAdvance }).ToArray();
                var runs = paragraph.Runs.Select(r => new { r.Utf16Start, r.Utf16Length,
                    r.LineIndex, r.ResolvedLevel, profile = r.Profile.ToString(), font = FontName(r.Font),
                    r.FontCandidateIndex, selectionReason = r.SelectionReason.ToString(),
                    r.FirstGlyph, r.GlyphCount, r.X, r.Advance }).ToArray();
                var lines = paragraph.Lines.ToArray();
                var visual = paragraph.VisualRunIndices.ToArray();
                var starts = paragraph.ScalarUtf16Starts.ToArray();
                var levels = paragraph.ResolvedLevels.Select(level => (int)level).ToArray();
                const decimal size = 20, lineHeight = 36;
                var measured = builder.MeasureShapedParagraph(paragraph, size, lineHeight, token);
                var x = recipe.Direction == PdfParagraphBaseDirection.RightToLeft ? 570 - measured.Width : 40;
                var page = builder.AddPage(new PdfPageSize(612, 792));
                operation = "DrawShapedParagraph";
                page.DrawShapedParagraph(paragraph, x, 700, size, lineHeight, token);
                page.DrawShapedParagraph(paragraph, x, 500, size, lineHeight, token);
                snapshot = new { logicalTextEscaped = Display(paragraph.LogicalText),
                    baseDirection = recipe.Direction.ToString(), explicitLineEnds = recipe.Ends,
                    scalarUtf16Starts = starts, resolvedLevels = levels, lines, runs, glyphs,
                    visualRunIndices = visual, visualOrder = visual.Select(i => new { runIndex = i,
                        logicalSliceEscaped = Display(recipe.Text.Substring(runs[i].Utf16Start, runs[i].Utf16Length)) }).ToArray(),
                    measured, baselineX = x, fontSize = size, lineHeight,
                    metricUnits = "1000 em; measure/draw coordinates are PDF points; Y is upwards",
                    visualDisplay = "Run placement order only; logical slices are escaped inspection data, not visual shaping." };
            }
            // Result disposal precedes both saves; committed commands own retained snapshots.
            operation = "Save";
            using var first = Slab(); await Save(builder, first, asynchronous, token).ConfigureAwait(false);
            using var repeated = Slab(); await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
            using var destination = Builder(preset == "chinese");
            var source = await Open(first, asynchronous, token).ConfigureAwait(false);
            object originalRead;
            try
            {
                originalRead = await Read(source, recipe.Text, asynchronous, token).ConfigureAwait(false);
                var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304,
                    MaxClosureObjects = 512, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], options, token).ConfigureAwait(false);
                else destination.ImportPages(source, [0, 0], options, token);
            }
            finally { await Close(source, asynchronous).ConfigureAwait(false); }
            using var copied = Slab(); await Save(destination, copied, asynchronous, token).ConfigureAwait(false);
            var reopened = await Open(copied, asynchronous, token).ConfigureAwait(false);
            object recovered;
            try { recovered = await Read(reopened, recipe.Text, asynchronous, token).ConfigureAwait(false); }
            finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            var pdf = copied.ToArray();
            return new(pdf, new { status = Status, preset, asynchronous, embedding = "Explicit Subset",
                snapshot, originalRead, recovered, firstSaveBytes = first.Length,
                repeatedSaveBytes = repeated.Length, outputBytes = pdf.Length, pageCount = 2,
                limits = Limits(), limitation = "Consumer-authored results; no independent glyph, level, rendering, mapping or performance evidence." }, false);
        }
        catch (PdfException error) when (operation == "ShapeParagraph" && error.Operation == "ShapeParagraph" &&
            error.FeatureId == "PDF-013" && ((preset == "unsupported" && error.Code == "UnsupportedFeature") ||
                (preset == "glyph-quota" && error.Code == "ResourceLimitExceeded" && error.LimitName == "MaxOutputGlyphs")))
        {
            token.ThrowIfCancellationRequested();
            return new(null, new { status = Status, preset, error.Code, error.FeatureId,
                error.Operation, error.LimitName, limits = Limits() }, true);
        }
    }
    private static object Limits() => new { maxPages = 8, outputBytes = OutputLimit,
        ordinaryFontBytes = 4_194_304, chineseFontAndSubsetBytes = 33_554_432,
        maxInputCodeUnits = 256, maxOutputGlyphs = 512, maxFontSpans = 16, maxLines = 8,
        maxRuns = 64, maxFontTrials = 128, ownerLogicalStorageBytes = 134_217_728,
        paragraphLogicalStorageBytes = 16_777_216, outputBuffersAndDetachedBytes = 4 * OutputLimit,
        recipeSeconds = 180, note = "Finite source/owner/operation/lifetime caps; no measured memory or CPU claim." };
}
