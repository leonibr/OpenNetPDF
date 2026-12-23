namespace PdfLibrary;

public sealed partial class PdfDocument
{
    private static bool SamePageGeometry(PdfPageGeometry a, PdfPageGeometry b)
        => a.MediaBox == b.MediaBox && a.ExplicitCropBox == b.ExplicitCropBox && a.Rotation == b.Rotation
            && a.ExplicitBleedBox == b.ExplicitBleedBox && a.ExplicitTrimBox == b.ExplicitTrimBox && a.ExplicitArtBox == b.ExplicitArtBox && a.SourceTransparencyGroup == b.SourceTransparencyGroup;

    public static PdfVersionInfo InspectVersion(Stream source, PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
        => (PdfVersionInfo)EditionInspector.Inspect(source, false, options, cancellationToken);
    public static async Task<PdfVersionInfo> InspectVersionAsync(Stream source, PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
        => (PdfVersionInfo)await EditionInspector.InspectAsync(source, false, options, cancellationToken).ConfigureAwait(false);
    public static PdfDocumentInfoInspection InspectDocumentInfo(Stream source, PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
        => (PdfDocumentInfoInspection)EditionInspector.Inspect(source, true, options, cancellationToken);
    public static async Task<PdfDocumentInfoInspection> InspectDocumentInfoAsync(Stream source, PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
        => (PdfDocumentInfoInspection)await EditionInspector.InspectAsync(source, true, options, cancellationToken).ConfigureAwait(false);
    public PdfVersionInfo GetVersionInfo(CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(cancellationToken, "GetVersionInfo"); budget.Work(1);
            return budget.SourceVersionInfo!;
        }
        finally { Exit(); }
    }
}
