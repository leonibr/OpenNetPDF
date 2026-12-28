namespace OpenNetPdf.Samples.Web;

internal static partial class RasterIccSample
{
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = 65536, MaxPages = 1, MaxIndirectObjects = 64,
        MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 32768,
        MaxIccProfiles = 4, MaxIccProfileBytes = 8192, MaxIccTags = 64,
        MaxIccCurveSamples = 4096, MaxIccTableEntries = 16384,
        MaxFunctions = 32, MaxFunctionSamples = 4096, MaxColorComponents = 16,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        MaxLifetimeWork = 250000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(bool limitedFunctions = false) => new() {
        Dpi = 96, Limits = new() {
            MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = 16777216,
            MaxWork = 100000000, MaxCommands = 4096, MaxPathSegments = 32768,
            MaxResourceDepth = 16, MaxResourceInvocations = 512, MaxFunctionEvaluations = limitedFunctions ? 1 : 1000000,
            MaxDiagnostics = 64, Deadline = TimeSpan.FromSeconds(30)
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
                pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi, format = pixels.Format.ToString(), pixels.Report,
                sourceClosed = true,
                qualification = "Original bounded teaching ICC profiles and native PDF swatches/images; profiles do not measure a real device or printing condition. No host profile discovery, implicit output-intent default, proofing or physical ink simulation. No input generation, rendering, color comparison or performance check has run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (control != "function-cap") throw new ArgumentOutOfRangeException(nameof(control));
        using var input = new MemoryStream(Source("devicen-cubic", token), false);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        object? diagnostic = null;
        try {
            using var unexpected = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, RenderOptions(true), token).ConfigureAwait(false)
                : PdfRasterizer.Render(document, 0, RenderOptions(true), token);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "RenderAsync" : "Render")
            && error.LimitName == "MaxFunctionEvaluations") {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The function budget control unexpectedly succeeded.");
        token.ThrowIfCancellationRequested();
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic,
            qualification = "A valid cubic sampled source is acquired before rendering with one allowed function evaluation. Narrow quota refusal is not an executed resource-safety result; unrelated errors propagate." };
    }
}
