namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    internal static readonly string[] FallbackPresets = ["fallback-arabic", "fallback-order",
        "fallback-japanese", "fallback-chinese", "fallback-korean", "fallback-all-miss", "fallback-context"];
    private sealed record FallbackRecipe(string Text, PdfParagraphTextProfile Profile,
        string[] Candidates, bool Refusal, bool Chinese);

    private static FallbackRecipe SelectFallback(string preset) => preset switch
    {
        "fallback-arabic" => new("\u0628\u0633\u0645", PdfParagraphTextProfile.Arabic, ["latin", "arabic"], false, false),
        "fallback-order" => new("\u0628\u0633\u0645", PdfParagraphTextProfile.Arabic, ["latin", "arabic-first", "arabic-second"], false, false),
        "fallback-japanese" => new("日本語", PdfParagraphTextProfile.Japanese, ["latin", "japanese"], false, false),
        "fallback-chinese" => new("简体中文", PdfParagraphTextProfile.ChineseSimplified, ["latin", "chinese"], false, true),
        "fallback-korean" => new("한국어", PdfParagraphTextProfile.Korean, ["latin", "korean"], false, false),
        "fallback-all-miss" => new("\u0628\u0633\u0645", PdfParagraphTextProfile.Arabic, ["latin", "latin-second"], true, false),
        // Base U+0628 and mark U+064E form one extended grapheme/joining unit.
        // Complementary cmap derivatives collectively cover it; neither covers the whole unit.
        "fallback-context" => new("\u0628\u064e", PdfParagraphTextProfile.Arabic, ["arabic-base", "arabic-mark"], true, false),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    internal static string FallbackPreview(string preset) => Display(SelectFallback(preset).Text);

    private static async Task<PdfFont> RegisterFallback(PdfDocumentBuilder builder, string label,
        bool asynchronous, CancellationToken token)
    {
        if (label is not ("arabic-base" or "arabic-mark"))
            return await Register(builder, label switch
            { "arabic-first" or "arabic-second" => "arabic", "latin-second" => "latin", _ => label },
                asynchronous, token).ConfigureAwait(false);
        var resource = label == "arabic-base" ? "sample-i29-arabic-base.ttf" : "sample-i29-arabic-mark.ttf";
        using var source = typeof(TypographySample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("A fixed complementary-coverage font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 4_194_304, MaxSubsetBytes = 4_194_304, MaxTables = 64,
            MaxGlyphs = 32_768, MaxSubsetDepth = 64, MaxSubsetEdges = 1_000_000 };
        return asynchronous ? await builder.EmbedOpenTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(source, options, token);
    }

    private static PdfParagraphShapingOptions RemainingParagraphOptions(IReadOnlyList<int>? ends = null) => new()
    {
        BaseDirection = PdfParagraphBaseDirection.FirstStrong, LineEnds = ends,
        MaxFontSpans = 16, MaxLines = 8, MaxRuns = 64, MaxFontTrials = 128,
        MaxOutputGlyphs = 512, MaxWork = 10_000_000,
        MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
    };

    private static object ParagraphSnapshot(PdfDocumentBuilder builder, PdfShapedParagraph paragraph,
        IReadOnlyDictionary<string, PdfFont> fonts, decimal size, decimal lineHeight, CancellationToken token)
    {
        string Name(PdfFont font) => fonts.First(p => ReferenceEquals(p.Value, font)).Key;
        return new
        {
            logicalTextEscaped = Display(paragraph.LogicalText),
            scalarUtf16Starts = paragraph.ScalarUtf16Starts.ToArray(),
            resolvedLevels = paragraph.ResolvedLevels.Select(x => (int)x).ToArray(),
            lines = paragraph.Lines.ToArray(), visualRunIndices = paragraph.VisualRunIndices.ToArray(),
            runs = paragraph.Runs.Select(r => new { r.Utf16Start, r.Utf16Length, r.LineIndex,
                r.ResolvedLevel, profile = r.Profile.ToString(), font = Name(r.Font), r.FontCandidateIndex,
                selectionReason = r.SelectionReason.ToString(), r.FirstGlyph, r.GlyphCount, r.X, r.Advance }).ToArray(),
            glyphs = paragraph.Glyphs.Select(g => new { font = Name(g.Font), g.GlyphId, g.Utf16Start,
                g.Utf16Length, g.ResolvedLevel, g.X, g.Y, g.XAdvance, g.YAdvance }).ToArray(),
            measured = builder.MeasureShapedParagraph(paragraph, size, lineHeight, token),
            metricUnits = "1000 em; selected fonts supply actual metrics; placement is in PDF points",
            fontSize = size, lineHeight
        };
    }

    private sealed record ParagraphJourney(byte[] Pdf, object OriginalRead, object Recovered,
        long FirstSaveBytes, long RepeatedSaveBytes);

    private static async Task<ParagraphJourney> CopyParagraphJourney(PdfDocumentBuilder builder,
        string query, bool chinese, bool asynchronous, CancellationToken token)
    {
        using var first = Slab(); await Save(builder, first, asynchronous, token).ConfigureAwait(false);
        using var repeated = Slab(); await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        using var destination = Builder(chinese);
        var source = await Open(first, asynchronous, token).ConfigureAwait(false);
        object original;
        try
        {
            original = await Read(source, query, asynchronous, token).ConfigureAwait(false);
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304,
                MaxClosureObjects = 512, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], options, token).ConfigureAwait(false);
            else destination.ImportPages(source, [0, 0], options, token);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        // Imported resources are independently owned before the source closes.
        using var copied = Slab(); await Save(destination, copied, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(copied, asynchronous, token).ConfigureAwait(false);
        object recovered;
        try { recovered = await Read(reopened, query, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(copied.ToArray(), original, recovered, first.Length, repeated.Length);
    }

    internal static async Task<Result> RunFallback(string preset, bool asynchronous, CancellationToken token)
    {
        var recipe = SelectFallback(preset);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromSeconds(180)); token = request.Token;
        using var builder = Builder(recipe.Chinese);
        var fonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal);
        foreach (var label in recipe.Candidates)
            fonts.Add(label, await RegisterFallback(builder, label, asynchronous, token).ConfigureAwait(false));
        var span = new PdfParagraphFontSpan { Utf16Start = 0, Utf16Length = recipe.Text.Length,
            Font = fonts[recipe.Candidates[0]], Profile = recipe.Profile,
            FallbackFonts = recipe.Candidates.Skip(1).Select(label => fonts[label]).ToArray() };
        object snapshot;
        try
        {
            using var paragraph = builder.ShapeParagraph(recipe.Text, [span], RemainingParagraphOptions(), token);
            if (recipe.Refusal) throw new InvalidOperationException("The fixed whole-context refusal unexpectedly shaped.");
            snapshot = ParagraphSnapshot(builder, paragraph, fonts, 20, 36, token);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.DrawShapedParagraph(paragraph, 40, 700, 20, 36, token);
            page.DrawShapedParagraph(paragraph, 40, 500, 20, 36, token);
        }
        catch (PdfException error) when (recipe.Refusal && error.Code == "UnsupportedFeature" &&
            error.FeatureId == "PDF-013" && error.Operation == "ShapeParagraph")
        {
            token.ThrowIfCancellationRequested();
            return new(null, new { status = Status, preset, asynchronous, error.Code,
                error.FeatureId, error.Operation, error.LimitName, logicalTextEscaped = Display(recipe.Text),
                orderedCandidates = recipe.Candidates, wholeContextRequired = true,
                explanation = preset == "fallback-context" ? "Complementary base/mark maps cannot be spliced across fonts."
                    : "Both independently registered Latin candidates lack this Arabic joining unit.", limits = Limits() }, true);
        }
        // Caller result is disposed before either save. No live views escape in JSON.
        var journey = await CopyParagraphJourney(builder, recipe.Text, recipe.Chinese, asynchronous, token).ConfigureAwait(false);
        return new(journey.Pdf, new { status = Status, preset, asynchronous,
            embedding = "Explicit Subset", orderedCandidates = recipe.Candidates, snapshot,
            journey.OriginalRead, journey.Recovered, journey.FirstSaveBytes, journey.RepeatedSaveBytes,
            outputBytes = journey.Pdf.Length, pageCount = 2, limits = Limits(),
            limitation = "Fixed named coverage only; no per-scalar font splicing, OS fallback, or universal CJK claim. Metrics and glyphs are consumer observations, not independent verification." }, false);
    }
}
