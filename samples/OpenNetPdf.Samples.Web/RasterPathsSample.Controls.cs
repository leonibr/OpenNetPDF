namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPathsSample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source("fill-rules", asynchronous, token).ConfigureAwait(false), false);
        using var forced = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool preCancelled = control == "pre-cancel";
        var renderToken = preCancelled ? forced.Token : token;
        var options = RenderOptions("fill-rules", control);
        string operation = asynchronous ? "RenderAsync" : "Render";
        string? limit = control switch {
            "width-cap" => "MaxWidth", "pixels-cap" => "MaxPixels", "output-cap" => "MaxOutputBytes", _ => null
        };
        object? diagnostic = null;
        var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try {
            if (preCancelled) forced.Cancel();
            using var unexpected = asynchronous ? await PdfRasterizer.RenderAsync(source, 0, options, renderToken).ConfigureAwait(false)
                : PdfRasterizer.Render(source, 0, options, renderToken);
        }
        catch (PdfException error) when (!preCancelled && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.Operation == operation && error.LimitName == limit) {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
        }
        catch (OperationCanceledException error) when (preCancelled && error.CancellationToken == forced.Token) {
            diagnostic = new { kind = "OperationCanceledException", originalTokenRetained = true };
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The rendering control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic, sourceClosed = true,
            qualification = "Fixed valid source acquisition precedes the narrow rendering catch. These are unexecuted refusal consumers, not test results. Unrelated failures propagate."
        };
    }
}
