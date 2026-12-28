namespace OpenNetPdf;

/// <summary>Authors supplied text/image artwork. The stamp name makes no approval or authenticity claim.</summary>
public sealed class PdfStampAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public PdfAnnotationStampContent Content { get; }
    public PdfStampName StampName { get; init; } = PdfStampName.Draft;
    public PdfStampAnnotationDefinition(PdfPageBox Rectangle,PdfAnnotationStampContent Content) : base(Rectangle)
    {ArgumentNullException.ThrowIfNull(Content);this.Content=Content;}
}
