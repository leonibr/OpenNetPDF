namespace PdfLibrary;

/// <summary>Authors triangular zigzags under the oriented P1-to-P2 baselines of canonical counterclockwise quads.</summary>
public sealed class PdfSquigglyAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    public decimal StrokeWidth { get; init; } = 1;
    public decimal SquiggleAmplitude { get; init; } = 1;
    public decimal SquiggleWavelength { get; init; } = 4;

    public PdfSquigglyAnnotationDefinition(PdfPageBox Rectangle, IReadOnlyList<PdfAnnotationQuad> Quads) : base(Rectangle)
    { ArgumentNullException.ThrowIfNull(Quads); this.Quads = Quads; }
}
