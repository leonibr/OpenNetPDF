namespace OpenNetPdf;

/// <summary>Authors solid strikeouts on the oriented quad center lines of canonical counterclockwise quads.</summary>
public sealed class PdfStrikeOutAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    public decimal StrokeWidth { get; init; } = 1;

    public PdfStrikeOutAnnotationDefinition(PdfPageBox Rectangle, IReadOnlyList<PdfAnnotationQuad> Quads) : base(Rectangle)
    { ArgumentNullException.ThrowIfNull(Quads); this.Quads = Quads; }
}
