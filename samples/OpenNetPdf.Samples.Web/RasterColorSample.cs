namespace OpenNetPdf.Samples.Web;

internal static partial class RasterColorSample
{
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = 262144, MaxPages = 1, MaxIndirectObjects = 128,
        MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 65536,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        MaxLifetimeWork = 250000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions() => new() {
        Dpi = 96,
        Limits = new() {
            MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = 16777216,
            MaxWork = 100000000, MaxCommands = 4096, MaxPathSegments = 32768,
            MaxGlyphs = 128, MaxGlyphPoints = 65536, MaxResourceDepth = 16,
            MaxGroupDepth = 8, MaxResourceInvocations = 512, MaxFunctionEvaluations = 4096,
            MaxDiagnostics = 32, MaxFontProgramBytes = 65536, Deadline = TimeSpan.FromSeconds(30)
        }
    };
    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(Source(recipe, token), false);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        PdfRenderedPage? pixels = null;
        try {
            try {
                pixels = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, RenderOptions(), token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, 0, RenderOptions(), token);
            }
            finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            return new(pixels, new {
                status = "Implemented — verification deferred", recipe, asynchronous,
                pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi, pixels.SourcePageIndex,
                pixels.EffectiveRegion, pixels.EffectiveRotation, format = pixels.Format.ToString(), pixels.Report,
                construction = Construction(recipe), sourceClosed = true,
                qualification = "Fixed original calibrated/default/Indexed sources and actual owned pixels. Selected mathematical sRGB mapping is explicit; this is not a measured color proof or an ICC/CMYK conversion claim. No rendering, pixel or performance check has run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(ControlSource(control, token), false);
        string expected = ControlReason(control);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        string operation = asynchronous ? "RenderAsync" : "Render"; object? diagnostic = null;
        try {
            using var unexpected = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, RenderOptions(), token).ConfigureAwait(false)
                : PdfRasterizer.Render(document, 0, RenderOptions(), token);
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-040"
            && error.Operation == operation && error.Data["PdfLibrary.RenderReason"] is string reason && reason == expected) {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, reason };
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The color rendering control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic, sourceClosed = true,
            qualification = "Valid original source acquisition precedes the narrow Render catch. No control has run; unrelated failures propagate. Refusal is not CMYK color rendering."
        };
    }
}
