namespace OpenNetPdf.Samples.Web;

internal static class TextLayoutWorkflowSample
{
    internal static readonly string[] Recipes = ["columns", "layers", "rotated", "unlocated"];
    internal static readonly string[] Controls = ["layout-work", "foreign-state", "mixed-actualtext"];

    internal static async Task<object> Run(string recipe, bool asynchronous, bool display, CancellationToken token)
    {
        var resource = recipe switch
        {
            "columns" => "sample-layout/reading-columns.pdf",
            "layers" => "sample-layers/extraction-markers.pdf",
            "rotated" => "sample-layout/lines-90.pdf",
            "unlocated" => "sample-layout/provenance-unlocated.pdf",
            _ => throw new ArgumentOutOfRangeException(nameof(recipe))
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        PdfTextLayout allContent, visibleContent;
        using (var input = typeof(TextLayoutWorkflowSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The fixed layout workflow input is missing."))
        {
            var document = asynchronous
                ? await PdfDocument.OpenAsync(input, TextLayoutProvenanceSample.OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(input, TextLayoutProvenanceSample.OpenOptions(), token);
            try
            {
                var all = Extraction(PdfOptionalContentMode.AllContent);
                var visible = Extraction(PdfOptionalContentMode.VisibleOnly);
                var sourceOrder = Layout(display, PdfTextReadingOrderMode.ContentOrder);
                var columns = Layout(display, PdfTextReadingOrderMode.Columns);
                allContent = asynchronous
                    ? await document.GetPageTextLayoutAsync(0, all, sourceOrder, token).ConfigureAwait(false)
                    : document.GetPageTextLayout(0, all, sourceOrder, token);
                visibleContent = asynchronous
                    ? await document.GetPageTextLayoutAsync(0, visible, columns, token).ConfigureAwait(false)
                    : document.GetPageTextLayout(0, visible, columns, token);
            }
            finally { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
        }
        token.ThrowIfCancellationRequested();
        return new { status = "Implemented — verification deferred",
            recipe, asynchronous, display, allContent, visibleContent,
            sourceLinkedExport = allContent.Source.Text,
            note = "Two operations share one reader and its lifetime budgets. Reader/input close before result serialization. Modes and visibility differ deliberately; this is not an equality, accuracy or memory measurement. Display metadata comes from the facade's actual page." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        PdfOptionalContentState? foreign = null;
        if (control == "foreign-state")
        {
            using var otherInput = typeof(TextLayoutWorkflowSample).Assembly.GetManifestResourceStream("sample-layers/extraction-markers.pdf")
                ?? throw new InvalidOperationException("The foreign-state input is missing.");
            var other = asynchronous
                ? await PdfDocument.OpenAsync(otherInput, TextLayoutProvenanceSample.OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(otherInput, TextLayoutProvenanceSample.OpenOptions(), token);
            try
            {
                var graph = asynchronous ? await other.GetOptionalContentAsync(token).ConfigureAwait(false) : other.GetOptionalContent(token);
                foreign = graph.Evaluate(new() { MaxWork = 1_000_000, MaxAccountedStorageBytes = 4_194_304,
                    Deadline = TimeSpan.FromSeconds(20) }, token);
            }
            finally { if (asynchronous) await other.DisposeAsync().ConfigureAwait(false); else other.Dispose(); }
        }
        var resource = control == "mixed-actualtext" ? "sample-layers/extraction-actual-mixed.pdf"
            : control == "foreign-state" ? "sample-layers/extraction-markers.pdf" : "sample-layout/reading-columns.pdf";
        using var input = typeof(TextLayoutWorkflowSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The layout refusal input is missing.");
        var document = asynchronous
            ? await PdfDocument.OpenAsync(input, TextLayoutProvenanceSample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, TextLayoutProvenanceSample.OpenOptions(), token);
        try
        {
            var extraction = Extraction(control == "mixed-actualtext" ? PdfOptionalContentMode.VisibleOnly : PdfOptionalContentMode.AllContent, foreign);
            var layout = Layout(false, PdfTextReadingOrderMode.ContentOrder, control == "layout-work");
            var operation = asynchronous ? "GetPageTextLayoutAsync" : "GetPageTextLayout";
            bool refused = false; object? diagnostic = null;
            try
            {
                _ = asynchronous ? await document.GetPageTextLayoutAsync(0, extraction, layout, token).ConfigureAwait(false)
                    : document.GetPageTextLayout(0, extraction, layout, token);
            }
            catch (ArgumentException error) when (control == "foreign-state" && error.GetType() == typeof(ArgumentException) && error.ParamName == "options")
            { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
            catch (PdfException error) when (error.Operation == operation &&
                ((control == "layout-work" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxWork") ||
                 (control == "mixed-actualtext" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-023" && error.LimitName is null)))
            { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            if (!refused) throw new InvalidOperationException("The intended facade refusal unexpectedly succeeded.");
            // A normal AllContent operation remains observable after the refusal.
            // This is a consumer journey, not an executed recovery assertion.
            var recovered = asynchronous
                ? await document.GetPageTextLayoutAsync(0, Extraction(PdfOptionalContentMode.AllContent), Layout(false, PdfTextReadingOrderMode.ContentOrder), token).ConfigureAwait(false)
                : document.GetPageTextLayout(0, Extraction(PdfOptionalContentMode.AllContent), Layout(false, PdfTextReadingOrderMode.ContentOrder), token);
            token.ThrowIfCancellationRequested();
            return new { control, asynchronous, refused, diagnostic, recovered,
                note = "Setup is outside the narrow diagnostic catch. A subsequent operation uses the same reader and lifetime budget. All observations remain unexecuted." };
        }
        finally { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    }

    private static PdfTextExtractionOptions Extraction(PdfOptionalContentMode mode, PdfOptionalContentState? state = null) => new()
    {
        OptionalContentMode = mode, OptionalContentState = state, MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
        MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192, MaxFormDepth = 8,
        MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfTextLayoutOptions Layout(bool display, PdfTextReadingOrderMode mode, bool lowWork = false) => new()
    {
        // Exercise the documented default ReadingOrder stage. The facade supplies
        // actual page metadata for display coordinates; no guessed PageInfo.
        ReadingOrderMode = mode,
        CoordinateSpace = display ? PdfTextLayoutCoordinateSpace.DisplaySpace : PdfTextLayoutCoordinateSpace.DefaultUserSpace,
        MaxTextCodeUnits = 8192, MaxGlyphs = 4096, MaxFragments = 8192, MaxWords = 4096,
        MaxLines = 1024, MaxBlocks = 1024, MaxIssues = 8192, MaxLayoutDepth = 16,
        MaxWork = lowWork ? 1 : 5_000_000, MaxAccountedStorageBytes = 8_388_608, Deadline = TimeSpan.FromSeconds(20)
    };
}
