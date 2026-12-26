namespace OpenNetPdf.Samples.Web;

// Consumers of the integrated selected I34 public contract.
internal static partial class ColorSample
{
    internal const string Status = "Implemented; verification deferred";
    internal const string PendingStatus = "Consumer source prepared; Core integration pending; verification deferred";
    internal static string StatusFor(string recipe) => recipe is "cmyk" or "calibrated" or "lab" or "icc-v2" or "icc-v4" or "icc-lut" or "indexed" or "spot" or "devicen" or "nchannel" or "overprint" or "defaults" or "groups-patterns" or "output-intents" or "journey" ? Status : PendingStatus;
    internal static readonly string[] Recipes = ["cmyk", "calibrated", "lab", "icc-v2", "icc-v4", "icc-lut", "indexed", "spot", "devicen", "nchannel", "overprint", "defaults", "groups-patterns", "output-intents", "journey"];
    internal static bool IsRecipe(string recipe) => Array.IndexOf(Recipes, recipe) >= 0;
    internal static string[] Presets(string recipe) => recipe switch
    {
        "cmyk" => ["process"], "calibrated" => ["gray", "rgb"],
        "icc-v2" or "icc-v4" => ["gray", "rgb", "rgb-forward"],
        "icc-lut" => ["gray-lut8", "rgb-lut16", "cmyk-lut16", "gray-mab", "rgb-mab", "cmyk-mab"],
        "indexed" => ["rgb", "cmyk", "lab", "cal-gray", "icc"],
        "spot" => ["custom", "process-cyan", "all", "none"],
        "devicen" => ["two-spots", "process-subset", "repeated-none", "sixteen-inks"],
        "nchannel" => ["cmyk-process", "rgb-process", "without-default"],
        "overprint" => ["mode0-relative", "mode1-absolute", "mode1-perceptual", "mode1-saturation", "spot-mode1", "source-sparse"],
        "defaults" => ["identity-rgb", "cal-gray", "cal-rgb", "icc-rgb", "icc-cmyk", "separation-gray", "devicen-rgb", "lexical-rgb"],
        "groups-patterns" => ["group-cmyk", "group-cal-gray", "group-cal-rgb", "group-icc-rgb", "group-icc-cmyk", "pattern-cmyk", "pattern-lab", "pattern-spot", "pattern-devicen"],
        "output-intents" => ["pdfx", "pdfa1", "pdfe1", "ordered-list", "ignore-import", "source-external"],
        "journey" => ["mixed-graph", "intent-conflict"],
        "lab" => ["neutral", "chromatic", "source-clamp"], _ => []
    };
    internal static bool IsPreset(string recipe, string preset) => Array.IndexOf(Presets(recipe), preset) >= 0;
    internal sealed record Result(byte[] Pdf, object Description);
    private const int OutputLimit = 1_048_576;
    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 4, MaxFonts = 2, MaxImages = 2, MaxIndirectObjects = 128, MaxColorSpaces = 16,
        MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536,
        MaxImageDecodedBytes = 65_536, MaxImageRowBytes = 1024,
        MaxColorComponents = 16, MaxColorSpaceDepth = 8, MaxColorDataBytes = 65_536,
        MaxFunctions = 16, MaxFunctionSamples = 1024, MaxPatternDataBytes = 65_536,
        MaxPatterns = 4, MaxShadings = 4, MaxMeshRecords = 16, MaxPatternDepth = 8, MaxSoftMasks = 2,
        MaxOutputIntents = 4, MaxOutputIntentTextBytes = 4096,
        MaxTransparencyStates = 8, MaxTransparencyGroups = 2, MaxTransparencyDepth = 8,
        MaxIccProfiles = 4, MaxIccProfileBytes = 8192, MaxIccTags = 32,
        MaxIccCurveSamples = 1024, MaxIccTableEntries = 4096,
        MaxContentCommandsPerPage = 256, MaxTextCodeUnitsPerRun = 128,
        MaxLifetimeTextCodeUnits = 4096, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 20_000_000, MaxLifetimeWork = 100_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 4, MaxIndirectObjects = 128,
        MaxImageResources = 2, MaxImageMaskResources = 2, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 65_536,
        MaxColorSpaces = 16, MaxColorComponents = 16, MaxColorSpaceDepth = 8,
        MaxFunctions = 16, MaxFunctionSamples = 1024, MaxPatternDataBytes = 65_536,
        MaxPatterns = 4, MaxShadings = 4, MaxMeshRecords = 16, MaxPatternDepth = 8, MaxSoftMasks = 2,
        MaxOutputIntents = 4, MaxOutputIntentTextBytes = 4096,
        MaxTransparencyStates = 8, MaxTransparencyGroups = 2, MaxTransparencyDepth = 8,
        MaxColorDataBytes = 65_536, MaxIccProfiles = 4, MaxIccProfileBytes = 8192,
        MaxIccTags = 32, MaxIccCurveSamples = 1024, MaxIccTableEntries = 4096,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task Save(PdfDocumentBuilder builder, Stream stream, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(stream, options, token).ConfigureAwait(false);
        else builder.Save(stream, options, token);
    }
    private static async Task<PdfDocument> Open(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(stream, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(stream, OpenOptions(), token);
    }
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    internal static async Task<Result> Run(string recipe, string preset, bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(recipe, preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        if (recipe == "lab" && preset == "source-clamp")
            return await SourceLab(asynchronous, token).ConfigureAwait(false);
        if (recipe == "overprint" && preset == "source-sparse")
            return await SourceOverprint(asynchronous, token).ConfigureAwait(false);
        if (recipe == "output-intents" && preset == "source-external")
            return await SourceExternalIntents(asynchronous, token).ConfigureAwait(false);
        if (recipe == "journey") return await Journey(preset, asynchronous, token).ConfigureAwait(false);
        using var builder = Builder();
        using var fontInput = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
        var fontOptions = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512, MaxSubsetBytes = 65_536,
            MaxSubsetDepth = 32, MaxSubsetEdges = 4096 };
        var font = asynchronous ? await builder.EmbedTrueTypeFontAsync(fontInput, fontOptions, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(fontInput, fontOptions, token);
        var (space, components) = await Space(builder, recipe, preset, asynchronous, token).ConfigureAwait(false);
        var composition = recipe == "groups-patterns" ? PrepareComposition(builder, preset, space, components, token) : null;
        var defaults = recipe == "defaults"
            ? await DefaultSpaces(builder, preset, asynchronous, token).ConfigureAwait(false) : default;
        var sampledImage = recipe == "indexed" ? builder.AddSampledImage(new byte[] { 0x1B, 0xE4 },
            new PdfSampledImageOptions { Width = 4, Height = 2, ColorSpace = space, BitsPerComponent = 2 }, token)
            : recipe is "spot" or "devicen" or "nchannel" or "overprint" or "defaults"
                ? AddInkImage(builder, space, token, recipe == "overprint" ? PdfRenderingIntent.Saturation : null) : null;
        for (var index = 0; index < 2; index++)
        {
            var page = builder.AddPage(new PdfPageSize(612, 792));
            if (composition?.Group is not null) page.SetBlendingColorSpace(space, token);
            if (recipe == "defaults") page.SetDefaultColorSpaces(index == 0 ? defaults.First : defaults.Second, token);
            page.DrawText(font, $"Native color: {recipe} / {preset}", 32, 744, 15, token);
            page.SaveGraphicsState(token);
            if (recipe == "overprint") ApplyOverprint(page, preset, token);
            if (recipe == "cmyk")
            {
                page.SetFillCmyk(components[0], components[1], components[2], components[3], token);
                page.SetStrokeCmyk(components[0], components[1], components[2], components[3], token);
            }
            else { page.SetFillColor(space, components, token); page.SetStrokeColor(space, components, token); }
            Box(page, 40, 450 - index * 40, token);
            page.DrawText(font, "Text inherits the selected fill color", 40, 400, 14, token);
            // Reuse the same immutable handle through the general consumer API.
            page.SetFillColor(space, components, token); page.SetStrokeColor(space, components, token);
            page.MoveTo(40, 370, token); page.LineTo(430, 370, token); page.Stroke(token);
            page.RestoreGraphicsState(token);
            if (sampledImage is not null) page.DrawImage(sampledImage, 40, 130, 256, 160, token);
            if (composition is not null) PaintComposition(page, composition, space, components, token);
            page.DrawText(font, "Native definitions; no local color conversion", 32, 40, 11, token);
        }
        using var first = Slab(); using var repeated = Slab();
        await Save(builder, first, asynchronous, token).ConfigureAwait(false);
        await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        using var destination = Builder();
        var source = await Open(first, asynchronous, token).ConfigureAwait(false);
        try
        {
            var importOptions = new PdfImportOptions
            {
                OutputIntents = recipe == "output-intents" && preset == "ignore-import"
                    ? PdfOutputIntentImportMode.Ignore : PdfOutputIntentImportMode.PreserveCompatible
            };
            if (asynchronous) await destination.ImportPagesAsync(source, [1, 0], importOptions, token).ConfigureAwait(false);
            else destination.ImportPages(source, [1, 0], importOptions, token);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        first.Dispose(); // Imported resources must survive the source owner.
        using var rewritten = Slab();
        await Save(destination, rewritten, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(rewritten, asynchronous, token).ConfigureAwait(false);
        string[] text;
        try
        {
            text = new string[reopened.PageCount];
            for (var index = 0; index < text.Length; index++)
            {
                var options = new PdfTextExtractionOptions { MaxGlyphs = 512, MaxTextCodeUnits = 512,
                    Deadline = TimeSpan.FromSeconds(30) };
                var result = asynchronous ? await reopened.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                    : reopened.GetPageText(index, options, token);
                text[index] = result.Text;
            }
        }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(rewritten.ToArray(), new { status = StatusFor(recipe), recipe, preset, asynchronous,
            componentCount = space.ComponentCount, components, pageText = text,
            renderingState = recipe == "overprint" ? new
            {
                intent = OverprintIntent(preset).ToString(), imageIntent = "Saturation",
                strokingOverprint = true, nonstrokingOverprint = true,
                mode = preset == "mode0-relative" ? 0 : 1,
                declaredStrokingAlpha = .75m, declaredNonstrokingAlpha = .6m, declaredBlendMode = "Multiply",
                expectation = "Overprint-only gs preserves earlier alpha/blend; q/Q restores state. These are declared expectations, not observed state or rendering."
            } : null,
            repeatedSaveBytes = repeated.Length, rewrittenBytes = rewritten.Length,
            limitation = "Native resource preservation only. Text extraction is not color evaluation, visual comparison, calibrated-device evidence or print conformance. Verification deferred." });
    }

    private static async Task<(PdfColorSpace Space, decimal[] Components)> Space(PdfDocumentBuilder builder,
        string recipe, string preset, bool asynchronous, CancellationToken token)
    {
        decimal[] white = [.9642m, 1m, .8249m];
        if (recipe == "cmyk") return (builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token), [.1m, .7m, .2m, .15m]);
        if (recipe == "calibrated" && preset == "gray")
            return (builder.AddCalGray(new() { WhitePoint = white, Gamma = 2.2m }, token), [.45m]);
        if (recipe == "calibrated")
            return (builder.AddCalRgb(new() { WhitePoint = white, Gamma = new decimal[] { 2.2m, 2.2m, 2.2m },
                Matrix = new decimal[] { .9642m, 0, 0, 0, 1, 0, 0, 0, .8249m } }, token), [.2m, .6m, .8m]);
        if (recipe == "lab")
            return (builder.AddLab(new() { WhitePoint = white, Range = new decimal[] { -80, 80, -90, 90 } }, token),
                preset == "neutral" ? [60m, 0m, 0m] : [60m, 20m, -30m]);
        if (recipe == "icc-lut") return await LutSpace(builder, preset, asynchronous, token).ConfigureAwait(false);
        if (recipe == "indexed") return await IndexedSpace(builder, preset, asynchronous, token).ConfigureAwait(false);
        if (recipe is "spot" or "devicen") return InkSpace(builder, recipe, preset, token);
        if (recipe == "nchannel") return NChannelSpace(builder, preset, token);
        if (recipe == "overprint") return OverprintSpace(builder, preset, token);
        if (recipe == "groups-patterns") return await CompositionSpace(builder, preset, asynchronous, token).ConfigureAwait(false);
        if (recipe == "output-intents") return await OutputIntentSpace(builder, preset, asynchronous, token).ConfigureAwait(false);
        if (recipe == "defaults")
        {
            var device = DefaultDevice(preset);
            return (builder.GetDeviceColorSpace(device, token), device == PdfDeviceColorSpace.Gray ? [.45m]
                : device == PdfDeviceColorSpace.Cmyk ? [.1m, .7m, .2m, .15m] : [.2m, .6m, .8m]);
        }
        var version = recipe == "icc-v2" ? 2 : 4;
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream($"sample-color/v{version}-{preset}.icc")
            ?? throw new InvalidOperationException("The fixed original ICC descriptor is missing.");
        var options = new PdfIccProfileOptions { LeaveOpen = true };
        var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, options, token).ConfigureAwait(false)
            : builder.RegisterIccProfile(input, options, token);
        var alternate = builder.GetDeviceColorSpace(preset == "gray" ? PdfDeviceColorSpace.Gray : PdfDeviceColorSpace.Rgb, token);
        return (builder.AddIccBased(profile, alternate, cancellationToken: token), preset == "gray" ? [.45m] : [.2m, .6m, .8m]);
    }
    private static async Task<(PdfColorSpace Space, decimal[] Components)> LutSpace(PdfDocumentBuilder builder,
        string preset, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream($"sample-color/{preset}.icc")
            ?? throw new InvalidOperationException("The fixed original ICC LUT descriptor is missing.");
        var options = new PdfIccProfileOptions { LeaveOpen = true };
        var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, options, token).ConfigureAwait(false)
            : builder.RegisterIccProfile(input, options, token);
        var gray = preset.StartsWith("gray-", StringComparison.Ordinal);
        var cmyk = preset.StartsWith("cmyk-", StringComparison.Ordinal);
        var alternate = builder.GetDeviceColorSpace(gray ? PdfDeviceColorSpace.Gray
            : cmyk ? PdfDeviceColorSpace.Cmyk : PdfDeviceColorSpace.Rgb, token);
        return (builder.AddIccBased(profile, alternate, cancellationToken: token),
            gray ? [.45m] : cmyk ? [.1m, .7m, .2m, .15m] : [.2m, .6m, .8m]);
    }
    private static void Box(PdfPageBuilder page, decimal x, decimal y, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + 390, y, token); page.LineTo(x + 390, y + 180, token);
        page.LineTo(x, y + 180, token); page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
}
