namespace OpenNetPdf.Samples.Web;

internal static partial class AnnotationLinksSample
{
    internal static async Task<object> NativeStyleControl(bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(Native(), false);
        using var builder = Builder();
        var source = asynchronous
            ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
        try
        {
            var options = new PdfImportOptions
            {
                MaxPagesPerImport = 1, MaxCopiedBytes = 8388608,
                MaxClosureObjects = 4096, MaxReferenceDepth = 64,
                Deadline = TimeSpan.FromSeconds(60)
            };
            if (asynchronous) await builder.ImportPagesAsync(source, [0], options, token).ConfigureAwait(false);
            else builder.ImportPages(source, [0], options, token);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        var before = Snapshot(builder, 1, token); object? diagnostic = null;
        try { builder.ResizePage(0, new(300, 400), PdfPageResizeMode.ScaleContent, token); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-043"
            && error.Operation == "ResizePage" && error.LimitName is null
            && error.Data["PdfLibrary.UnsupportedBoundary"] as string == "I45-link-nonuniform-border-scaling")
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (diagnostic is null) throw new InvalidOperationException("The native nonuniform scalar-style edit did not produce its selected refusal.");
        return new
        {
            status = "Implemented — verification deferred", control = "native-nonuniform-style",
            asynchronous, diagnostic, before, after = Snapshot(builder, 1, token),
            note = "Native BS and legacy Border are separate retained facts. Valid source acquisition/import/closure precedes the narrow ResizePage catch. Snapshots are observations without rollback assertions; unexpected diagnostics and cancellation propagate."
        };
    }
}
