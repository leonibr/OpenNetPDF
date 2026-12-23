namespace PdfLibrary;

/// <summary>Filled highlight regions in counterclockwise P1–P4 order, with baseline P1–P2.</summary>
public sealed class PdfHighlightAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    public PdfHighlightAnnotationDefinition(PdfPageBox Rectangle,IReadOnlyList<PdfAnnotationQuad> Quads) : base(Rectangle)
    {ArgumentNullException.ThrowIfNull(Quads);this.Quads=Quads;}
}
