namespace OpenNetPdf;

internal sealed record PdfPageTransparencyGroup(bool? Isolated, bool? Knockout, PdfBlendingColorSpace? ColorSpace,
    int? Components = null, string? ColorModel = null);

internal sealed record PdfPageGeometry(PdfPageBox MediaBox, PdfPageBox? ExplicitCropBox,
    int Rotation, PdfPageBox? ExplicitBleedBox, PdfPageBox? ExplicitTrimBox,
    PdfPageBox? ExplicitArtBox)
{
    internal PdfPageTransparencyGroup? SourceTransparencyGroup { get; init; }
    internal CopiedPdfValue? ImportedTransparencyGroup { get; init; }
    internal PdfCompatibilityReport? CompatibilityReport { get; init; }
    internal PdfPageBox CropBox => ExplicitCropBox ?? MediaBox;
}
