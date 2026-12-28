namespace OpenNetPdf.Samples.Web;

internal static class TextLayoutProvenanceSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["forms", "actual-text", "unicode", "zero-length", "unlocated", "language", "empty"];
    internal static readonly string[] Controls = ["missing-page-info", "glyph-cap", "work-cap"];
    internal static readonly string[] LineRecipes = ["geometry-0", "geometry-90", "geometry-180", "geometry-270", "forms", "unlocated", "empty"];
    internal static readonly string[] ReadingRecipes = ["columns", "geometry-90", "language", "unlocated", "empty"];

    private static string Resource(string recipe) => recipe switch
    {
        "forms" => "sample-content/inventory-ordinary.pdf",
        "actual-text" => "sample-layers/extraction-actual-visible.pdf",
        "unicode" => "sample-text-unicode.pdf",
        "zero-length" => "sample-text-empty.pdf",
        "unlocated" => "sample-layout/provenance-unlocated.pdf",
        "language" => "sample-layout/provenance-language.pdf",
        "empty" => "sample-layout/provenance-empty.pdf",
        "geometry-0" => "sample-layout/lines-0.pdf",
        "geometry-90" => "sample-layout/lines-90.pdf",
        "geometry-180" => "sample-layout/lines-180.pdf",
        "geometry-270" => "sample-layout/lines-270.pdf",
        "columns" => "sample-layout/reading-columns.pdf",
        "table-grid" => "sample-layout/tables-grid.pdf",
        "table-missing" => "sample-layout/tables-missing.pdf",
        "table-prose" => "sample-layout/tables-prose.pdf",
        "table-reversed-source" => "sample-layout/tables-reversed-source.pdf",
        "pattern-source" => "sample-layout/provenance-patterns.pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    internal static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = 1_048_576, MaxPages = 2, MaxIndirectObjects = 256,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 16,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 16_384,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64, MaxPatternDataBytes = 65_536,
        MaxTransparencyGroups = 4, MaxSoftMasks = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxImageResources = 8, MaxImageMaskResources = 8, MaxImageEncodedBytes = 65_536,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageDecodedBytes = 16_384,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    internal static PdfTextLayoutOptions Options(bool display, PdfPageInfo page, string? control = null,
        PdfTextLayoutStage stage = PdfTextLayoutStage.Fragments,
        PdfTextReadingOrderMode readingMode = PdfTextReadingOrderMode.ContentOrder,
        PdfParagraphBaseDirection direction = PdfParagraphBaseDirection.FirstStrong) => new()
    {
        Stage = stage,
        ReadingOrderMode = control == "depth-cap" ? PdfTextReadingOrderMode.Columns : readingMode, BaseDirection = direction,
        CoordinateSpace = display || control == "missing-page-info"
            ? PdfTextLayoutCoordinateSpace.DisplaySpace : PdfTextLayoutCoordinateSpace.DefaultUserSpace,
        PageInfo = control == "missing-page-info" ? null : page,
        MaxTextCodeUnits = 8192, MaxGlyphs = control == "glyph-cap" ? 1 : 4096,
        MaxFragments = 8192, MaxWords = control == "word-cap" ? 1 : 4096, MaxLines = 1024,
        MaxBlocks = control == "block-cap" ? 1 : 1024,
        MaxIssues = 8192, MaxLayoutDepth = control == "depth-cap" ? 1 : 16,
        MaxWork = control == "work-cap" ? 1 : 5_000_000,
        MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(20)
    };

    internal static async Task<(PdfPageText Text, PdfPageInfo Page)> Extract(string recipe, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(TextLayoutProvenanceSample).Assembly.GetManifestResourceStream(Resource(recipe))
            ?? throw new InvalidOperationException("The fixed provenance input is missing.");
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try
        {
            // This getter reads already-admitted metadata; it performs no source I/O.
            var page = document.GetPageInfo(0, token);
            var options = new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
                MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192, MaxFormDepth = 8,
                MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30) };
            var text = asynchronous ? await document.GetPageTextAsync(0, options, token).ConfigureAwait(false)
                : document.GetPageText(0, options, token);
            return (text, page);
        }
        finally { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    }

    internal static async Task<object> Run(string recipe, bool asynchronous, bool display, CancellationToken token,
        PdfTextLayoutStage stage = PdfTextLayoutStage.Fragments,
        PdfTextReadingOrderMode readingMode = PdfTextReadingOrderMode.ContentOrder,
        PdfParagraphBaseDirection direction = PdfParagraphBaseDirection.FirstStrong)
    {
        if (Array.IndexOf(Recipes, recipe) < 0 &&
            !(stage == PdfTextLayoutStage.Lines && Array.IndexOf(LineRecipes, recipe) >= 0) &&
            !(stage == PdfTextLayoutStage.ReadingOrder && Array.IndexOf(ReadingRecipes, recipe) >= 0))
            throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await Extract(recipe, asynchronous, token).ConfigureAwait(false);
        // Analysis is pure and runs only after reader and input stream closure.
        var layout = source.Text.AnalyzeLayout(Options(display, source.Page, stage: stage,
            readingMode: readingMode, direction: direction), token);
        var fragments = new object[layout.Fragments.Count];
        for (int i = 0; i < fragments.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var fragment = layout.Fragments[i];
            fragments[i] = new { fragment.Index, fragment.SourceSpan, fragment.GlyphIndices,
                fragment.MetricQuads, fragment.Bounds };
        }
        return new { status = Status, recipe, asynchronous, layout.AlgorithmVersion, layout.IsHeuristic,
            stage = layout.Stage.ToString(), readingMode = readingMode.ToString(), direction = direction.ToString(),
            coordinateSpace = layout.CoordinateSpace.ToString(), layout.PageInfo,
            sourceText = layout.Source.Text, sourceGlyphs = layout.Source.Glyphs,
            layout.Source.RecoveryReport, layout.Source.CompatibilityReport, fragments,
            words = layout.Words.Select(word => new { word.Index, word.Text, word.FragmentIndices,
                word.SourceSpans, word.GlyphIndices, word.Bounds }).ToArray(),
            lines = layout.Lines.Select(line => new { line.Index, line.FragmentIndices, line.WordIndices,
                line.SourceSpans, line.Bounds, line.BaselineAngleDegrees,
                baseDirection = line.BaseDirection.ToString() }).ToArray(),
            blocks = layout.Blocks.Select(block => new { block.Index, block.LineIndices, block.Bounds }).ToArray(),
            layout.ReadingOrder,
            issues = layout.Issues.Select(issue => new { kind = issue.Kind.ToString(), issue.FragmentIndices,
                issue.LineIndex, issue.BlockIndex }).ToArray(),
            note = "Original source indices and nullable provenance remain inspectable. Metric geometry is not ink, reading order or OCR. Missing geometry is not synthesized. All observations are unexecuted; no correctness or performance claim." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token,
        PdfTextLayoutStage stage = PdfTextLayoutStage.Fragments)
    {
        if (Array.IndexOf(Controls, control) < 0 && !(control == "word-cap" && stage == PdfTextLayoutStage.Words) &&
            !((control is "block-cap" or "depth-cap") && stage == PdfTextLayoutStage.ReadingOrder))
            throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var recipe = control switch { "word-cap" or "block-cap" => "language", "depth-cap" => "columns", _ => "forms" };
        var source = await Extract(recipe, asynchronous, token).ConfigureAwait(false);
        var limit = control switch { "glyph-cap" => "MaxGlyphs", "word-cap" => "MaxWords",
            "block-cap" => "MaxBlocks", "depth-cap" => "MaxLayoutDepth", _ => "MaxWork" };
        bool refused = false; object? diagnostic = null;
        try { _ = source.Text.AnalyzeLayout(Options(false, source.Page, control, stage), token); }
        catch (ArgumentException error) when (control == "missing-page-info" &&
            error.GetType() == typeof(ArgumentException) && error.ParamName == "options")
        { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
        catch (PdfException error) when (control != "missing-page-info" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.Operation == "AnalyzeLayout"
            && error.LimitName == limit)
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The fixed provenance refusal unexpectedly succeeded.");
        return new { status = Status, control, asynchronous, refused, diagnostic,
            note = "Extraction setup is outside the narrow catch. Unexpected success, unrelated errors and cancellation propagate; this is not an executed check." };
    }
}
