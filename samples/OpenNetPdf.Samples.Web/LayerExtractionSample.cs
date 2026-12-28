namespace OpenNetPdf.Samples.Web;

internal static class LayerExtractionSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["markers", "forms", "actual-visible", "actual-hidden", "mixed-all-on"];
    internal static readonly string[] Controls = ["mixed-actualtext", "foreign-state-visible", "foreign-state-all"];

    private static string Resource(string recipe) => recipe switch
    {
        "markers" => "sample-layers/extraction-markers.pdf",
        "forms" => "sample-layers/extraction-forms.pdf",
        "actual-visible" => "sample-layers/extraction-actual-visible.pdf",
        "actual-hidden" => "sample-layers/extraction-actual-hidden.pdf",
        "mixed-all-on" or "mixed-actualtext" => "sample-layers/extraction-actual-mixed.pdf",
        "foreign-state-visible" or "foreign-state-all" => "sample-layers/extraction-markers.pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    private static Stream Fixture(string name) => typeof(LayerExtractionSample).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("The fixed original extraction fixture is missing.");

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 1, MaxIndirectObjects = 64,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 8,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 1024,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 8192,
        MaxTokenBytes = 8192, MaxCollectionEntries = 2048, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 2048,
        MaxGraphicsStateDepth = 16, MaxContentBytesPerStream = 65_536,
        MaxLifetimeContentBytes = 2_097_152, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 80_000_000,
        Deadline = TimeSpan.FromSeconds(20)
    };

    private static PdfTextExtractionOptions TextOptions(PdfOptionalContentMode mode,
        PdfOptionalContentState? state = null) => new()
    {
        OptionalContentMode = mode, OptionalContentState = state,
        MaxTextCodeUnits = 8192, MaxGlyphs = 2048, MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192,
        MaxFormDepth = 8, MaxFormInvocations = 32, Deadline = TimeSpan.FromSeconds(20)
    };

    private static PdfTextExtractionOptions DefaultTextOptions() => new()
    {
        // Deliberately leave OptionalContentMode and OptionalContentState at defaults.
        MaxTextCodeUnits = 8192, MaxGlyphs = 2048, MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192,
        MaxFormDepth = 8, MaxFormInvocations = 32, Deadline = TimeSpan.FromSeconds(20)
    };

    private static Task<PdfPageText> Extract(PdfDocument document, PdfTextExtractionOptions options,
        bool asynchronous, CancellationToken token) => asynchronous
        ? document.GetPageTextAsync(0, options, token)
        : Task.FromResult(document.GetPageText(0, options, token));

    private static PdfOptionalContentState State(PdfOptionalContent graph, bool enabled, CancellationToken token)
    {
        var overrides = new PdfOptionalContentOverride[graph.Groups.Count];
        for (var i = 0; i < overrides.Length; i++)
        { token.ThrowIfCancellationRequested(); overrides[i] = new(graph.Groups[i].Id, enabled); }
        return graph.Evaluate(new()
        {
            Overrides = overrides, MaxWork = 1_000_000,
            MaxAccountedStorageBytes = 4_194_304, Deadline = TimeSpan.FromSeconds(20)
        }, token);
    }

    private static object TextReport(string label, PdfPageText text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var hiddenMatches = text.FindText("HIDDEN", new()
        {
            MaxQueryCodeUnits = 16, MaxMatches = 32, MaxWork = 100_000,
            MaxAccountedStorageBytes = 262_144, Deadline = TimeSpan.FromSeconds(10)
        }, token);
        return new { label, text.Text, glyphs = text.Glyphs,
            search = new { query = "HIDDEN", matches = hiddenMatches },
            note = "Logical text, glyph metrics and search over this extraction result; no pixel visibility or OCR claim." };
    }

    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var source = Fixture(Resource(recipe));
        var document = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, OpenOptions(), token);
        PdfOptionalContent graph;
        PdfOptionalContentState allOn, allOff;
        PdfPageText defaultText, explicitAll, visibleOn;
        PdfPageText? visibleDefault = null, visibleOff = null;
        try
        {
            graph = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false)
                : document.GetOptionalContent(token);
            allOn = State(graph, true, token); allOff = State(graph, false, token);
            defaultText = await Extract(document, DefaultTextOptions(), asynchronous, token).ConfigureAwait(false);
            explicitAll = await Extract(document, TextOptions(PdfOptionalContentMode.AllContent, allOff), asynchronous, token).ConfigureAwait(false);
            visibleOn = await Extract(document, TextOptions(PdfOptionalContentMode.VisibleOnly, allOn), asynchronous, token).ConfigureAwait(false);
            if (recipe != "mixed-all-on")
            {
                visibleDefault = await Extract(document, TextOptions(PdfOptionalContentMode.VisibleOnly), asynchronous, token).ConfigureAwait(false);
                visibleOff = await Extract(document, TextOptions(PdfOptionalContentMode.VisibleOnly, allOff), asynchronous, token).ConfigureAwait(false);
            }
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        source.Dispose(); token.ThrowIfCancellationRequested();
        // Detached text/search and state projections happen after both input owners close.
        return new
        {
            status = Status, recipe, asynchronous,
            groups = graph.Groups.Select(group => new { group.Id, group.Name }).ToArray(),
            suppliedStates = new { allOn = allOn.GroupStates, allOff = allOff.GroupStates },
            defaultAllContent = TextReport("Default options", defaultText, token),
            explicitAllContent = TextReport("Explicit AllContent with all-OFF state", explicitAll, token),
            visibleAllOn = TextReport("VisibleOnly with source-bound all-ON state", visibleOn, token),
            visibleInitial = visibleDefault is null ? null : TextReport("VisibleOnly with default initial evaluation", visibleDefault, token),
            visibleAllOff = visibleOff is null ? null : TextReport("VisibleOnly with source-bound all-OFF state", visibleOff, token),
            limits = Limits(),
            qualification = "Observations only: no string/coordinate comparisons, truth-table assertions, output oracle or rendering. Hidden commands still execute. Hiding retains source data; it is not redaction or secure erasure.",
            mixedRecipe = recipe == "mixed-all-on" ? "This fixed mixed-span source is evaluated with all groups ON, making its replacement uniform. The separate control requests its default mixed projection." : null
        };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var source = Fixture(Resource(control));
        var document = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, OpenOptions(), token);
        PdfPageText before, after;
        object diagnostic;
        try
        {
            // Setup and the AllContent observation are outside the narrow diagnostic catch.
            var graph = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false)
                : document.GetOptionalContent(token);
            before = await Extract(document, DefaultTextOptions(), asynchronous, token).ConfigureAwait(false);
            var options = TextOptions(PdfOptionalContentMode.VisibleOnly);
            if (control != "mixed-actualtext")
            {
                var differentGraph = new PdfOptionalContent(graph.Groups, graph.Memberships,
                    graph.DefaultConfiguration, graph.Configurations);
                var foreign = State(differentGraph, true, token);
                options = TextOptions(control == "foreign-state-all" ? PdfOptionalContentMode.AllContent
                    : PdfOptionalContentMode.VisibleOnly, foreign);
            }
            var refused = false;
            diagnostic = new { };
            try { await Extract(document, options, asynchronous, token).ConfigureAwait(false); }
            catch (ArgumentException error) when (control != "mixed-actualtext" &&
                error.GetType() == typeof(ArgumentException) && error.ParamName == "options")
            { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
            catch (PdfException error) when (control == "mixed-actualtext" &&
                error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-023" && error.LimitName is null &&
                error.Operation == (asynchronous ? "GetPageTextAsync" : "GetPageText"))
            { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName, error.SourceOffset }; }
            if (!refused) throw new InvalidOperationException("The fixed extraction refusal unexpectedly succeeded.");
            after = await Extract(document, DefaultTextOptions(), asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        source.Dispose(); token.ThrowIfCancellationRequested();
        return new { status = Status, control, asynchronous, refused = true, diagnostic,
            before = TextReport("AllContent before refused projection", before, token),
            after = TextReport("AllContent after refused projection", after, token),
            limits = Limits(),
            note = "Both owners close before reporting. Only the intended diagnostic is handled; unexpected success, unrelated failures and cancellation propagate. No before/after equality assertion." };
    }

    private static object Limits() => new
    {
        sourceBytes = 65_536, pages = 1, indirectObjects = 64, groups = 8, memberships = 8,
        graphNodes = 1024, graphDepth = 16, graphTextBytes = 8192,
        contentOperators = 2048, contentBytesPerStream = 65_536, lifetimeContentBytes = 2_097_152,
        extractionGlyphs = 2048, extractionTextCodeUnits = 8192, cmapEntries = 4096,
        cmapCodeUnits = 8192, formDepth = 8, formInvocations = 32,
        storageBytes = 16_777_216, operationWork = 10_000_000, lifetimeWork = 80_000_000,
        operationDeadlineSeconds = 20, requestDeadlineSeconds = 120,
        inputs = "Fixed original programs with the unmodified licensed ABeeZee font; no uploads, host paths, network access or generated-PDF buffers."
    };
}
