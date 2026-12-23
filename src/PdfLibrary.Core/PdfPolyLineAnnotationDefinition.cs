namespace PdfLibrary;

/// <summary>Ordered open polyline vertices; complete painted bounds must fit Rectangle.</summary>
public sealed class PdfPolyLineAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<PdfAnnotationPoint> Vertices {get;}
    public PdfAnnotationBorder Border {get;init;}=new();
    public PdfAnnotationColor? InteriorColor {get;init;}
    public PdfLineEndingStyle StartEnding {get;init;}=PdfLineEndingStyle.None;
    public PdfLineEndingStyle EndEnding {get;init;}=PdfLineEndingStyle.None;
    public PdfPolyLineAnnotationDefinition(PdfPageBox Rectangle,IReadOnlyList<PdfAnnotationPoint> Vertices):base(Rectangle)
    {ArgumentNullException.ThrowIfNull(Vertices);this.Vertices=Vertices;}
}
