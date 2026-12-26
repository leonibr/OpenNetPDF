namespace OpenNetPdf.Samples.Web;

// Public consumers of the approved I32 contract; promotion belongs to the integrator.
internal static partial class PatternSample
{
    internal const string Status = "Implemented; verification deferred";
    internal const string JourneyStatus = Status;
    internal static string StatusFor(string recipe) => recipe == "journey" ? JourneyStatus : Status;
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Recipes = ["tiling", "uncolored", "axial", "radial", "stops", "function",
        "mesh-free", "mesh-lattice", "patch-coons", "patch-tensor", "journey"];
    internal static bool IsRecipe(string recipe) => Array.IndexOf(Recipes, recipe) >= 0;
    internal sealed record Result(byte[] Pdf, object Description);
    internal sealed record ControlResult(object Description, bool Refused);
    private static decimal[] Identity() => [1, 0, 0, 1, 0, 0];
    private static MemoryStream Slab()
    { var result = new MemoryStream(new byte[OutputLimit], true); result.SetLength(0); return result; }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 4, MaxImages = 2, MaxStampsPerPage = 8, MaxIndirectObjects = 1024,
        MaxPatterns = 48, MaxShadings = 48, MaxFunctions = 96, MaxGradientStops = 16,
        MaxPatternDepth = 16, MaxPatternInvocations = 1024, MaxMeshRecords = 128,
        MaxFunctionSamples = 1024, MaxPatternDataBytes = 262_144,
        MaxTransparencyStates = 64, MaxTransparencyGroups = 16, MaxSoftMasks = 8,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 512,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 24,
        MaxTextCodeUnitsPerRun = 256, MaxLifetimeTextCodeUnits = 16_384,
        MaxLifetimeImageDecodedBytes = 65_536, MaxContentBytesPerStream = OutputLimit,
        MaxLifetimeContentBytes = 8_388_608, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 20_000_000, MaxLifetimeWork = 200_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 1024,
        MaxPatterns = 48, MaxShadings = 48, MaxFunctions = 96, MaxGradientStops = 16,
        MaxPatternDepth = 16, MaxPatternInvocations = 1024, MaxMeshRecords = 128,
        MaxFunctionSamples = 1024, MaxPatternDataBytes = 262_144,
        MaxTransparencyStates = 64, MaxTransparencyGroups = 16, MaxSoftMasks = 8,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 512,
        MaxTokenBytes = 8192, MaxCollectionEntries = 8192, MaxDirectNesting = 32,
        MaxReferenceTraversalDepth = 32, MaxContentOperatorsPerPage = 8192, MaxGraphicsStateDepth = 24,
        MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 8_388_608,
        MaxImageResources = 2, MaxImageMaskResources = 2, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 200_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
    { input.Position = 0; return asynchronous
        ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
        : PdfDocument.Open(input, OpenOptions(), token); }
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(PatternSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512, MaxSubsetBytes = 65_536,
            MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(input, options, token);
    }
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(PatternSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG is missing.");
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64,
            MaxPixels = 4096, MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
        return asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false)
            : builder.AddPng(input, options, token);
    }
    private static async Task<object[]> Describe(PdfDocument reader, bool asynchronous, CancellationToken token)
    {
        var pages = new object[reader.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var options = new PdfTextExtractionOptions { MaxGlyphs = 8192, MaxTextCodeUnits = 8192,
                MaxFormDepth = 16, MaxFormInvocations = 256, Deadline = TimeSpan.FromSeconds(30) };
            var text = asynchronous ? await reader.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                : reader.GetPageText(index, options, token);
            pages[index] = new { index, geometry = reader.GetPageInfo(index, token), text = text.Text };
        }
        return pages;
    }
    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (!IsRecipe(recipe)) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder();
        var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
        switch (recipe)
        {
            case "tiling": Tiling(builder, font, await Image(builder, asynchronous, token).ConfigureAwait(false), token); break;
            case "uncolored": Uncolored(builder, font, token); break;
            case "axial": Axial(builder, font, token); break;
            case "radial": Radial(builder, font, token); break;
            case "stops": Stops(builder, font, token); break;
            case "function": Functions(builder, font, token); break;
            case "mesh-free": MeshFree(builder, font, token); break;
            case "mesh-lattice": MeshLattice(builder, font, token); break;
            case "patch-coons": Patch(builder, font, false, token); break;
            case "patch-tensor": Patch(builder, font, true, token); break;
            case "journey": JourneySource(builder, font, await Image(builder, asynchronous, token).ConfigureAwait(false), token); break;
        }
        using var generated = Slab();
        await Save(builder, generated, asynchronous, token).ConfigureAwait(false);
        var reader = await Open(generated, asynchronous, token).ConfigureAwait(false);
        object[] pages;
        try { pages = await Describe(reader, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reader, asynchronous).ConfigureAwait(false); }
        if (recipe == "journey") return await Journey(generated, pages, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested(); var bytes = generated.ToArray();
        return new(bytes, new { status = Status, recipe, asynchronous, pages, outputBytes = bytes.Length,
            limits = Limits(), extraction = "Pattern-cell and mask text are decorative and suppressed. Page text painted with a pattern remains page text. Reports are observations, not assertions or independent oracles.",
            copying = "These generated-document recipes exercise save/open/extraction. The journey exercises separate copy/stamp/geometry/revision consumers; unsupported dependencies must refuse before publication.",
            limitation = "Native PDF resources; no evaluation, rasterization, visual comparison or measured performance claim. Verification deferred." });
    }
    private static object Limits() => new { maxPages = 8, maxOutputBytes = OutputLimit,
        maxPatterns = 48, maxShadings = 48, maxFunctions = 96, maxGradientStops = 16,
        maxPatternDepth = 16, maxPatternInvocations = 1024, maxMeshRecords = 128,
        maxFunctionSamples = 1024, maxPatternDataBytes = 262_144,
        storageBytesPerOwner = 67_108_864, operationWork = 20_000_000, lifetimeWork = 200_000_000,
        operationDeadlineSeconds = 30, recipeDeadlineSeconds = 180,
        buffers = "Fixed 1 MiB nonexpanding output slabs; detached response array at most 1 MiB. Core does not bound an external consumer's rasterization." };
    private static PdfPageBuilder Page(PdfDocumentBuilder builder, PdfFont font, string title, CancellationToken token)
    {
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.SetBlendingColorSpace(PdfBlendingColorSpace.DeviceRgb, token);
        page.DrawText(font, title, 28, 752, 15, token);
        page.DrawText(font, "Native PDF recipe; verification and rendering deferred", 28, 32, 10, token);
        return page;
    }
    private static void Box(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
        page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
    private static void Box(PdfTilingPatternBuilder cell, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        cell.MoveTo(x, y, token); cell.LineTo(x + width, y, token);
        cell.LineTo(x + width, y + height, token); cell.LineTo(x, y + height, token);
        cell.ClosePath(token); cell.Fill(PdfFillRule.Nonzero, token);
    }
    private static PdfShadingOptions RgbBounds(decimal width = 240, decimal height = 160) => new()
    { Bounds = new PdfPageBox(0, 0, (double)width, (double)height), Background = new decimal[] { .9m, .9m, .9m }, AntiAlias = true };
    private static PdfFunction Ramp(PdfDocumentBuilder builder, CancellationToken token) => builder.AddExponentialFunction(new()
    { C0 = new decimal[] { .1m, .25m, .9m }, C1 = new decimal[] { .95m, .2m, .1m }, Exponent = 1 }, token);
}
