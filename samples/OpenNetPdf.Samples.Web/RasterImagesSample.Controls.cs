namespace OpenNetPdf.Samples.Web;

internal static partial class RasterImagesSample
{
    internal static readonly string[] Controls = ["decoded-cap", "singular-transform", "pre-cancel"];
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = SourceLimit, MaxPages = 1, MaxIndirectObjects = 128,
        MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 65536,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        MaxLifetimeWork = 250000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(string? control = null) => new() {
        Dpi = 96,
        Limits = new() {
            MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = control == "decoded-cap" ? 1 : 16777216,
            MaxWork = 100000000, MaxCommands = 4096, MaxPathSegments = 32768,
            MaxGlyphs = 128, MaxGlyphPoints = 65536, MaxResourceDepth = 16,
            MaxGroupDepth = 8, MaxResourceInvocations = 512, MaxFunctionEvaluations = 4096,
            MaxDiagnostics = 32, MaxFontProgramBytes = 65536, Deadline = TimeSpan.FromSeconds(30)
        }
    };
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source(control == "singular-transform" ? "singular" : "raw-rgb", asynchronous, token).ConfigureAwait(false), false);
        var document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        using var forced = CancellationTokenSource.CreateLinkedTokenSource(token);
        string operation = asynchronous ? "RenderAsync" : "Render";
        bool preCancelled = control == "pre-cancel";
        object? diagnostic = null;
        var options = RenderOptions(control);
        try {
            if (preCancelled) forced.Cancel();
            using var unexpected = asynchronous
                ? await PdfRasterizer.RenderAsync(document, 0, options, preCancelled ? forced.Token : token).ConfigureAwait(false)
                : PdfRasterizer.Render(document, 0, options, preCancelled ? forced.Token : token);
        }
        catch (PdfException error) when (control == "decoded-cap" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.Operation == operation && error.LimitName == "MaxDecodedBytes") {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
        }
        catch (PdfException error) when (control == "singular-transform" && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-040" && error.Operation == operation
            && error.Data["PdfLibrary.RenderReason"] is string reason && reason == "SingularRenderImageTransform") {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, reason };
        }
        catch (OperationCanceledException error) when (preCancelled && error.CancellationToken == forced.Token) {
            diagnostic = new { kind = "OperationCanceledException", originalTokenRetained = true };
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The image rendering control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic, sourceClosed = true,
            qualification = "Valid source acquisition precedes the narrow rendering catch. The decoded cap is cumulative across source/render resources. No control has run; unrelated failures propagate."
        };
    }
}
