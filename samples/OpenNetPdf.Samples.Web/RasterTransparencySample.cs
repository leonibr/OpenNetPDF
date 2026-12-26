namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTransparencySample
{
    internal static readonly string[] Recipes = ["alpha", "blends-rgb", "blends-gray", "groups",
        "alpha-mask-gray", "alpha-mask-rgb", "luminosity-mask-gray", "luminosity-mask-rgb", "journey",
        "text-knockout-on", "text-knockout-off", "text-state-changes", "text-fill-stroke",
        "group-cal-gray", "group-cal-rgb", "group-icc-rgb", "group-icc-cmyk", "mask-transfer-sampled", "mask-transfer-exponential",
        "mask-transfer-stitching", "mask-clip-reuse", "alpha-singular-calrgb", "combined-fill-stroke"];
    internal static readonly string[] Controls = ["group-depth", "pre-cancel"];
    private static (string Preset, int Page) Selection(string recipe) => recipe switch {
        "alpha" => ("alpha", 0), "blends-rgb" => ("blends", 0), "blends-gray" => ("blends", 1),
        "groups" => ("groups", 0), "alpha-mask-gray" => ("alpha-mask", 0), "alpha-mask-rgb" => ("alpha-mask", 1),
        "luminosity-mask-gray" => ("luminosity-mask", 0), "luminosity-mask-rgb" => ("luminosity-mask", 1),
        "journey" => ("journey", 0), "text-knockout-on" or "text-knockout-off" or "text-state-changes" or "text-fill-stroke" => ("native-text", 0),
        "group-cal-gray" or "group-cal-rgb" or "group-icc-rgb" or "group-icc-cmyk" => ("color-group", 0),
        "mask-transfer-sampled" or "mask-transfer-exponential" or "mask-transfer-stitching" or "mask-clip-reuse"
            or "alpha-singular-calrgb" or "combined-fill-stroke" => ("native-mask", 0),
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = 1048576, MaxPages = 8, MaxIndirectObjects = 512,
        MaxTransparencyStates = 128, MaxTransparencyGroups = 32, MaxSoftMasks = 16,
        MaxTransparencyDepth = 12, MaxTransparencyInvocations = 1024,
        MaxGraphicsStateDepth = 32, MaxContentOperatorsPerPage = 32768,
        MaxContentBytesPerStream = 1048576, MaxLifetimeContentBytes = 8388608,
        MaxAccountedStorageBytes = 67108864, MaxWorkPerOperation = 100000000,
        MaxLifetimeWork = 500000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions Options(bool depthControl = false) => new() {
        Dpi = 36, Limits = new() {
            MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 134217728, MaxDecodedBytes = 16777216,
            MaxWork = 250000000, MaxCommands = 32768, MaxPathSegments = 262144,
            MaxGlyphs = 16384, MaxGlyphPoints = 1000000, MaxFontProgramBytes = 65536,
            MaxResourceDepth = 24, MaxGroupDepth = depthControl ? 1 : 12,
            MaxResourceInvocations = 4096, MaxFunctionEvaluations = 1000000,
            MaxDiagnostics = 64, Deadline = TimeSpan.FromSeconds(30)
        }
    };
    internal static async Task<TransparencySample.Result> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        var selection = Selection(recipe);
        if (selection.Preset == "native-text") return NativeTextSource(recipe, token);
        if (selection.Preset == "native-mask") return NativeMaskSource(recipe, token);
        if (selection.Preset == "color-group") {
            var color = await ColorSample.Run("groups-patterns", recipe, asynchronous, token).ConfigureAwait(false);
            return new(color.Pdf, color.Description);
        }
        return await TransparencySample.Run(selection.Preset, asynchronous, token).ConfigureAwait(false);
    }
    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        var selection = Selection(recipe);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        var source = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        using var input = new MemoryStream(source.Pdf, false);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        PdfRenderedPage? pixels = null;
        try {
            try {
                pixels = asynchronous ? await PdfRasterizer.RenderAsync(document, selection.Page, Options(), token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, selection.Page, Options(), token);
            }
            finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            return new(pixels, new {
                status = "Implemented — verification deferred", recipe, asynchronous,
                sourcePreset = selection.Preset, sourcePage = selection.Page, pixels.Width, pixels.Height, pixels.Stride,
                pixels.Dpi, format = pixels.Format.ToString(), pixels.Report, sourceClosed = true, construction = source.Description,
                qualification = "Composes existing shared transparency authoring sources or original native overlapping-glyph inputs with actual rasterization. Existing authoring sources also reopen and extract logical text; native text sources are fixed CPU-authored bytes. Neither supplies independent verification. No source generation, rendering, pixel or performance check has run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        var source = await Source("groups", asynchronous, token).ConfigureAwait(false);
        using var input = new MemoryStream(source.Pdf, false);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        using var cancelled = new CancellationTokenSource();
        if (control == "pre-cancel") cancelled.Cancel();
        CancellationToken attempt = control == "pre-cancel" ? cancelled.Token : token;
        object? diagnostic = null;
        try {
            using var unexpected = asynchronous
                ? await PdfRasterizer.RenderAsync(document, 0, Options(control == "group-depth"), attempt).ConfigureAwait(false)
                : PdfRasterizer.Render(document, 0, Options(control == "group-depth"), attempt);
        }
        catch (PdfException error) when (control == "group-depth" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.LimitName == "MaxGroupDepth"
            && error.Operation == (asynchronous ? "RenderAsync" : "Render")) {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
        }
        catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == attempt) {
            diagnostic = new { cancelled = true };
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The transparency control unexpectedly succeeded.");
        token.ThrowIfCancellationRequested();
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic,
            qualification = "Valid source acquisition precedes a narrow rendering refusal catch. No control has run." };
    }
}
