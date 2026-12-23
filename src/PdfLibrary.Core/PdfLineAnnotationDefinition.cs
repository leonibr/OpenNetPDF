namespace PdfLibrary;

/// <summary>Authors a basic line and vector endings; comment Contents is not a painted caption.</summary>
public sealed class PdfLineAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public PdfAnnotationPoint Start { get; }
    public PdfAnnotationPoint End { get; }
    public PdfAnnotationBorder Border { get; init; } = new();
    public PdfAnnotationColor? InteriorColor { get; init; }
    public PdfLineEndingStyle StartEnding { get; init; } = PdfLineEndingStyle.None;
    public PdfLineEndingStyle EndEnding { get; init; } = PdfLineEndingStyle.None;

    public PdfLineAnnotationDefinition(PdfPageBox Rectangle,PdfAnnotationPoint Start,PdfAnnotationPoint End) : base(Rectangle)
    {
        ArgumentNullException.ThrowIfNull(Start);ArgumentNullException.ThrowIfNull(End);
        this.Start=Start;this.End=End;
    }
}
