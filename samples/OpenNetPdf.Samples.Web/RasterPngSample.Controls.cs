namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPngSample
{
    internal static readonly string[] Controls = ["output-cap", "storage-cap", "work-cap", "pre-cancel",
        "rgb-alpha", "rgba-matte", "nonopaque-matte"];

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token, bool asynchronousOutput = false)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        // Source acquisition and rendering precede the narrow encoder catch.
        using var rendered = await RasterPathsSample.Run(control == "rgb-alpha" ? "transparent" : "fill-rules", asynchronous, token).ConfigureAwait(false);
        using var output = new MemoryStream(new byte[OutputLimit], true); output.SetLength(0);
        using var forced = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool preCancelled = control == "pre-cancel";
        var options = new PdfPngWriteOptions {
            LeaveOpen = true, MaxOutputBytes = control == "output-cap" ? 16 : OutputLimit,
            MaxAccountedStorageBytes = control == "storage-cap" ? 1 : 2097152,
            MaxWork = control == "work-cap" ? 1 : 50000000,
            Deadline = TimeSpan.FromSeconds(30),
            PixelMode = control is "rgb-alpha" or "nonopaque-matte" ? PdfPngPixelMode.Rgb8 : PdfPngPixelMode.Rgba8,
            Matte = control == "rgba-matte" ? new PdfRgba32(255, 255, 255, 255)
                : control == "nonopaque-matte" ? new PdfRgba32(255, 255, 255, 128) : null
        };
        string? limit = control switch {
            "output-cap" => "MaxOutputBytes", "storage-cap" => "MaxAccountedStorageBytes",
            "work-cap" => "MaxWork", _ => null
        };
        object? diagnostic = null;
        string operation = asynchronousOutput ? "WritePngAsync" : "WritePng";
        try {
            if (preCancelled) forced.Cancel();
            if (asynchronousOutput) _ = await rendered.Page.WritePngAsync(output, options, preCancelled ? forced.Token : token).ConfigureAwait(false);
            else _ = rendered.Page.WritePng(output, options, preCancelled ? forced.Token : token);
        }
        catch (PdfException error) when (!preCancelled && error.Code == "ResourceLimitExceeded"
            && limit is not null && error.FeatureId == "PDF-080" && error.Operation == operation && error.LimitName == limit) {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
        }
        catch (PdfException error) when (control == "rgb-alpha" && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-070" && error.Operation == operation
            && error.Data["PdfLibrary.PngReason"] is string reason && reason == "RGB8RequiresOpaquePixels") {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, reason };
        }
        catch (ArgumentException error) when (control is "rgba-matte" or "nonopaque-matte" && error.ParamName == "options") {
            diagnostic = new { kind = "ArgumentException", error.ParamName };
        }
        catch (OperationCanceledException error) when (preCancelled && error.CancellationToken == forced.Token) {
            diagnostic = new { kind = "OperationCanceledException", originalTokenRetained = true };
        }
        if (diagnostic is null) throw new InvalidOperationException("The PNG control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred",
            control, asynchronousSource = asynchronous, asynchronousOutput,
            diagnostic, bytesObserved = output.Length, sourceClosed = true,
            qualification = "Fixed valid source and completed rasterization precede the narrow WritePng catch. No control has run; unrelated failures propagate."
        };
    }
}
