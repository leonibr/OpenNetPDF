namespace OpenNetPdf;

public abstract class PdfAnnotationStampContent
{
    private protected PdfAnnotationStampContent() { }
}

/// <summary>Live same-builder shaped content; admission retains an independent private glyph recording.</summary>
public sealed class PdfAnnotationStampText : PdfAnnotationStampContent
{
    public PdfShapedParagraph Paragraph { get; }
    public decimal FontSize { get; }
    public decimal LineHeight { get; }
    public PdfAnnotationStampText(PdfShapedParagraph Paragraph,decimal FontSize=12,decimal LineHeight=14)
    {
        ArgumentNullException.ThrowIfNull(Paragraph);
        this.Paragraph=Paragraph;this.FontSize=FontSize;this.LineHeight=LineHeight;
    }
}

/// <summary>Live same-builder admitted image, including its existing mask/color/optional-content closure.</summary>
public sealed class PdfAnnotationStampImage : PdfAnnotationStampContent
{
    public PdfImage Image { get; }
    public PdfAnnotationStampImage(PdfImage Image)
    {ArgumentNullException.ThrowIfNull(Image);this.Image=Image;}
}
