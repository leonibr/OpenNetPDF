namespace OpenNetPdf;

/// <summary>Authors a rectangle with a bounded inset outline and optional interior fill.</summary>
public sealed class PdfSquareAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public PdfAnnotationBorder Border { get; init; } = new();
    public PdfAnnotationColor? InteriorColor { get; init; }
    public PdfSquareAnnotationDefinition(PdfPageBox Rectangle) : base(Rectangle) { }
}
