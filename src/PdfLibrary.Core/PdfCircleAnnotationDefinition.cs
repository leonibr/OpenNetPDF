namespace PdfLibrary;

/// <summary>Authors an ellipse; Rectangle need not have equal width and height.</summary>
public sealed class PdfCircleAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public PdfAnnotationBorder Border { get; init; } = new();
    public PdfAnnotationColor? InteriorColor { get; init; }
    public PdfCircleAnnotationDefinition(PdfPageBox Rectangle) : base(Rectangle) { }
}
