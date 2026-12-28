namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPngSample
{
    internal static readonly string[] Recipes = ["combined", "transparent", "rgb-opaque", "rgb-matte", "rgb-matte-dark", "async-only",
        "image-alpha", "image-jpeg", "image-matte"];
    private const int OutputLimit = 2097152;
    internal sealed record Result(byte[] Png, object Description);

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token, bool asynchronousOutput = false)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        string source = recipe is "transparent" or "rgb-matte" or "rgb-matte-dark" ? "transparent" : "combined";
        string? imageSource = recipe switch { "image-alpha" => "png-rgba", "image-jpeg" => "jpeg-rgb",
            "image-matte" => "matte-interpolate", _ => null };
        using var rendered = imageSource is null
            ? await RasterPathsSample.Run(source, asynchronous, token).ConfigureAwait(false)
            : await RasterImagesSample.Run(imageSource, asynchronous, token).ConfigureAwait(false);
        using var output = new MemoryStream(new byte[OutputLimit], true); output.SetLength(0);
        bool asyncOnly = recipe == "async-only";
        asynchronousOutput |= asyncOnly;
        bool rgb = recipe is "rgb-opaque" or "rgb-matte" or "rgb-matte-dark";
        var options = new PdfPngWriteOptions {
            LeaveOpen = !asyncOnly, MaxOutputBytes = OutputLimit, MaxAccountedStorageBytes = 2097152,
            MaxWork = 50000000, Deadline = TimeSpan.FromSeconds(30),
            PixelMode = rgb ? PdfPngPixelMode.Rgb8 : PdfPngPixelMode.Rgba8,
            Matte = recipe == "rgb-matte" ? new PdfRgba32(255, 255, 255, 255)
                : recipe == "rgb-matte-dark" ? new PdfRgba32(20, 30, 40, 255) : null
        };
        PdfPngWriteReport report;
        bool? destinationAsyncDisposed = null;
        if (asyncOnly) {
            await using var destination = new AsyncDestination(output);
            report = await rendered.Page.WritePngAsync(destination, options, token).ConfigureAwait(false);
            destinationAsyncDisposed = destination.AsynchronouslyDisposed;
        }
        else report = asynchronousOutput
            ? await rendered.Page.WritePngAsync(output, options, token).ConfigureAwait(false)
            : rendered.Page.WritePng(output, options, token);
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new {
            status = "Implemented — verification deferred",
            recipe, imageSource, asynchronousSource = asynchronous, asynchronousOutput, options.Matte,
            encoding = report.PixelMode.ToString(), sourceClosed = true, destinationAsyncDisposed, report,
            qualification = "Original-source managed pixels encoded after document closure. Fixed row filters and stored-DEFLATE preserve alpha with larger uncompressed output. No PNG decode, independent reader, browser, pixel or performance check has run."
        });
    }
}
