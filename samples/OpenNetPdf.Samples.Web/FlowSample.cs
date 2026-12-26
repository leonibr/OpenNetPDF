using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web;

internal static partial class FlowSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Presets = ["lists", "columns", "components", "contents",
        "footnotes", "diagnostics", "combined", "missing-reference", "component-cycle",
        "footnote-too-tall", "attempt-quota", "relayout-limit"];
    private const int OutputLimit = 1_048_576;
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal sealed record TextView(PdfFlowSource Source, int PageIndex, int ColumnIndex,
        int Utf16Start, int Utf16Length, string TextEscaped, decimal X, decimal BaselineY,
        decimal Advance, decimal LineHeight, string Kind);
    internal sealed record PlanView(int PageCount, int LayoutPassCount,
        PdfFlowPagePlacement[] Pages, TextView[] Text, PdfFlowAnchorPlacement[] Anchors,
        PdfFlowFootnotePlacement[] Footnotes, PdfFlowDiagnostic[] Diagnostics, int ImageCount);
    internal sealed record Result(byte[]? Pdf, PlanView? Plan, object Description, bool Refused);

    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 1, MaxIndirectObjects = 1024,
        MaxContentCommandsPerPage = 8192, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 1_048_576,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 250_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfFlowLayoutOptions Options(string preset) => new()
    {
        PageSize = new PdfPageSize(612, 360), FirstPageNumber = 9,
        MarginLeft = 36, MarginRight = 36, MarginTop = 36, MarginBottom = 36,
        MaxInputCodeUnits = 16_384, MaxBlocks = 256, MaxInlines = 512, MaxFonts = 4,
        MaxImages = 1, MaxComponents = 8, MaxComponentExpansions = 32,
        MaxComponentDepth = 8, MaxListDepth = 4, MaxColumns = 3, MaxAnchors = 64,
        MaxReferences = 128, MaxFootnotes = 8, MaxLines = 1024, MaxPages = 8,
        MaxLayoutPasses = preset == "relayout-limit" ? 1 : 8,
        MaxLayoutAttempts = preset == "attempt-quota" ? 1 : 20_000,
        MaxDiagnostics = 128, MaxWork = 100_000_000,
        MaxAccountedStorageBytes = 134_217_728, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, string resource, CancellationToken token)
    {
        using var source = typeof(FlowSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("A fixed licensed flow font is missing.");
        return await builder.EmbedOpenTypeFontAsync(source, new PdfFontOptions
        {
            LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 4_194_304, MaxSubsetBytes = 4_194_304,
            MaxTables = 64, MaxGlyphs = 32_768, MaxSubsetDepth = 64,
            MaxSubsetEdges = 1_000_000
        }, token).ConfigureAwait(false);
    }
    private static PlanView Snapshot(PdfFlowPlan plan) => new(plan.PageCount, plan.LayoutPassCount,
        plan.Pages.ToArray(), plan.Text.Select(p => new TextView(p.Source, p.PageIndex,
            p.ColumnIndex, p.Utf16Start, p.Utf16Length, TypographySample.Display(p.Text),
            p.X, p.BaselineY, p.Advance, p.LineHeight, p.Kind)).ToArray(),
        plan.Anchors.ToArray(), plan.Footnotes.ToArray(), plan.Diagnostics.ToArray(), plan.Images.Count);

    internal static async Task<Result> Run(string preset, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromSeconds(180)); token = request.Token;
        using var builder = Builder();
        var latin = await Font(builder, "sample-i28-amserif.ttf", token).ConfigureAwait(false);
        var arabic = await Font(builder, "sample-i28-amiri.ttf", token).ConfigureAwait(false);
        var japanese = await Font(builder, "sample-i29-amjapanese.ttf", token).ConfigureAwait(false);
        using var imageSource = typeof(FlowSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed flow image is missing.");
        var image = await builder.AddPngAsync(imageSource, new PdfPngOptions
        { LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
            MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 }, token).ConfigureAwait(false);
        var fonts = new PdfFlowFontBinding[]
        {
            new() { Key = "latin", Font = latin, Profile = PdfParagraphTextProfile.Latin },
            new() { Key = "arabic", Font = latin, Profile = PdfParagraphTextProfile.Arabic,
                FallbackFonts = new[] { arabic } },
            new() { Key = "japanese", Font = japanese, Profile = PdfParagraphTextProfile.Japanese }
        };
        var document = Document(preset, fonts, image);
        PlanView view;
        // Catch expected refusals only at Plan. Registration, Emit and I/O faults propagate.
        PdfFlowPlan plan;
        try
        {
            plan = PdfFlowLayout.Plan(builder, document, Options(preset), token);
        }
        catch (PdfFlowLayoutException error) when (ExpectedReason(preset) == error.Reason)
        {
            token.ThrowIfCancellationRequested();
            return new(null, null, new { status = Status, preset, error.Reason, error.Source,
                error.Diagnostics, limitation = "Expected fixed Plan refusal; not independent verification." }, true);
        }
        catch (PdfException error) when (preset == "attempt-quota" &&
            error.Operation == "PlanFlow" && error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.LimitName == "MaxLayoutAttempts")
        {
            token.ThrowIfCancellationRequested();
            return new(null, null, new { status = Status, preset, error.Code,
                error.Operation, error.FeatureId, error.LimitName }, true);
        }
        using (plan)
        {
            if (ExpectedReason(preset) is not null || preset == "attempt-quota")
                throw new InvalidOperationException("The fixed negative flow recipe unexpectedly planned.");
            view = Snapshot(plan);
            // Emit may commit earlier pages before a later failure. This fresh builder is
            // discarded on any failure; only a completely saved result is returned.
            PdfFlowLayout.Emit(plan, token);
        }
        using var first = Slab();
        var saveOptions = new PdfSaveOptions
        { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
        await builder.SaveAsync(first, saveOptions, token).ConfigureAwait(false);
        using var repeated = Slab();
        await builder.SaveAsync(repeated, saveOptions, token).ConfigureAwait(false);
        first.Position = 0;
        await using var reopened = await PdfDocument.OpenAsync(first, new PdfOpenOptions
        {
            LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 1024,
            MaxCollectionEntries = 65_536, MaxTokenBytes = 8192, MaxDirectNesting = 32,
            MaxReferenceTraversalDepth = 32, MaxContentBytesPerStream = OutputLimit,
            MaxLifetimeContentBytes = 8_388_608, MaxContentOperatorsPerPage = 32_768,
            MaxGraphicsStateDepth = 32, MaxFilterChainLength = 4, MaxPredictorRowBytes = 65_536,
            MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDimension = 64,
            MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
            MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 250_000_000,
            MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
        }, token).ConfigureAwait(false);
        var recovered = new object[reopened.PageCount];
        for (var index = 0; index < recovered.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var text = await reopened.GetPageTextAsync(index, new PdfTextExtractionOptions
            { MaxGlyphs = 16_384, MaxTextCodeUnits = 16_384, MaxCMapEntries = 32_768,
                MaxCMapCodeUnits = 65_536, MaxFormInvocations = 64, MaxFormDepth = 16,
                Deadline = TimeSpan.FromSeconds(30) }, token).ConfigureAwait(false);
            var matches = text.FindText("Flow", new PdfTextSearchOptions
            { MaxQueryCodeUnits = 16, MaxMatches = 64, MaxWork = 1_000_000,
                MaxAccountedStorageBytes = 1_048_576, Deadline = TimeSpan.FromSeconds(30) }, token);
            recovered[index] = new { index, textEscaped = TypographySample.Display(text.Text),
                glyphCount = text.Glyphs.Count, flowMatchCount = matches.Count };
        }
        token.ThrowIfCancellationRequested();
        var pdf = first.ToArray();
        return new(pdf, view, new { status = Status, preset, plan = view, recovered,
            firstSaveBytes = first.Length, repeatedSaveBytes = repeated.Length,
            outputBytes = pdf.Length, embedding = "Explicit Subset", firstPageNumber = 9,
            fontBindings = new[]
            {
                new { key = "latin", profile = "Latin", primary = "AMSerif", fallback = "none" },
                new { key = "arabic", profile = "Arabic", primary = "AMSerif", fallback = "Amiri" },
                new { key = "japanese", profile = "Japanese", primary = "AMJapanese", fallback = "none" }
            },
            limits = new { pages = 8, outputBytes = OutputLimit, layoutWork = 100_000_000,
                layoutStorageBytes = 134_217_728, attempts = 20_000, maxPasses = 8,
                outputArrays = 3 * OutputLimit, recipeSeconds = 180 },
            limitation = "Source-authored observations; layout, logical recovery, rendering and performance remain unverified. Page labels are painted references, not PDF PageLabels or clickable PDF links." }, false);
    }
    private static string? ExpectedReason(string preset) => preset switch
    {
        "missing-reference" => "UnresolvedReference", "component-cycle" => "ComponentCycle",
        "footnote-too-tall" => "FootnoteTooTall", "relayout-limit" => "RelayoutLimit", _ => null
    };
}
