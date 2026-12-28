namespace OpenNetPdf;

public sealed class PdfSvgDrawing
{
    private readonly PdfDocumentBuilder owner;
    private readonly PdfTransparencyGroup group;
    private readonly decimal width,height;
    private readonly PdfSvgImportReport report;
    internal PdfSvgDrawing(PdfDocumentBuilder owner,PdfTransparencyGroup group,decimal width,decimal height,PdfSvgImportReport report)
    {this.owner=owner;this.group=group;this.width=width;this.height=height;this.report=report;}
    public decimal Width {get{owner.SvgCheckAlive();return width;}}
    public decimal Height {get{owner.SvgCheckAlive();return height;}}
    public PdfSvgImportReport Report {get{owner.SvgCheckAlive();return report;}}
    public void Draw(PdfPageBuilder target,PdfPageBox destination,CancellationToken cancellationToken=default)
    {ArgumentNullException.ThrowIfNull(target);var m=Placement(destination);target.PlaceSvg(owner,group,m.Scale,m.X,m.Y,destination,width==0||height==0,cancellationToken);}
    public void Draw(PdfTransparencyGroupBuilder target,PdfPageBox destination,CancellationToken cancellationToken=default)
    {ArgumentNullException.ThrowIfNull(target);var m=Placement(destination);target.PlaceSvg(owner,group,m.Scale,m.X,m.Y,destination,width==0||height==0,cancellationToken);}
    public void Draw(PdfTilingPatternBuilder target,PdfPageBox destination,CancellationToken cancellationToken=default)
    {ArgumentNullException.ThrowIfNull(target);var m=Placement(destination);target.PlaceSvg(owner,group,m.Scale,m.X,m.Y,destination,width==0||height==0,cancellationToken);}
    private (decimal Scale,decimal X,decimal Y) Placement(PdfPageBox box)
    {
        ArgumentNullException.ThrowIfNull(box);owner.SvgCheckAlive();
        if(!double.IsFinite(box.Left)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Right)||!double.IsFinite(box.Top)
            ||box.Right<=box.Left||box.Top<=box.Bottom||box.Left< -1000000||box.Bottom< -1000000||box.Right>1000000||box.Top>1000000)
            throw new ArgumentOutOfRangeException(nameof(box));
        if(width==0||height==0)return(0,0,0);
        decimal left=(decimal)box.Left,bottom=(decimal)box.Bottom,w=(decimal)box.Right-left,h=(decimal)box.Top-bottom;
        decimal scale=decimal.Round(Math.Min(w/width,h/height),6,MidpointRounding.ToZero);
        if(scale<=0)throw new ArgumentOutOfRangeException(nameof(box));
        return(scale,decimal.Round(left+(w-width*scale)/2,6),decimal.Round(bottom+(h-height*scale)/2,6));
    }
}
