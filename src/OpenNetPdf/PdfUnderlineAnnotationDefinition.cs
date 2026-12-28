namespace OpenNetPdf;

/// <summary>Authors solid underlines on the oriented P1-to-P2 baselines of canonical counterclockwise quads.</summary>
public sealed class PdfUnderlineAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    public decimal StrokeWidth { get; init; } = 1;

    public PdfUnderlineAnnotationDefinition(PdfPageBox Rectangle, IReadOnlyList<PdfAnnotationQuad> Quads) : base(Rectangle)
    { ArgumentNullException.ThrowIfNull(Quads); this.Quads = Quads; }
}
