namespace PdfLibrary;

/// <summary>Ordered closed nonzero-fill polygon vertices; complete painted bounds must fit Rectangle.</summary>
public sealed class PdfPolygonAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationPoint> Vertices {get;}
    public PdfAnnotationBorder Border {get;init;}=new();
    public PdfAnnotationColor? InteriorColor {get;init;}
    public PdfPolygonAnnotationDefinition(PdfPageBox Rectangle,IReadOnlyList<PdfAnnotationPoint> Vertices):base(Rectangle)
    {ArgumentNullException.ThrowIfNull(Vertices);this.Vertices=Vertices;}
}
