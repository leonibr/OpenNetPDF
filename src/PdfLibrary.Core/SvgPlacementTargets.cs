namespace PdfLibrary;

public sealed partial class PdfPageBuilder
{
    internal void PlaceSvg(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal scale,decimal x,decimal y,PdfPageBox destination,bool empty,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.PlaceSvgNative(identity,group,scale,x,y,destination,empty,token);}
}
public sealed partial class PdfTransparencyGroupBuilder
{
    internal void PlaceSvg(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal scale,decimal x,decimal y,PdfPageBox destination,bool empty,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.PlaceSvgNative(identity,group,scale,x,y,destination,empty,token);}
}
public sealed partial class PdfTilingPatternBuilder
{
    internal void PlaceSvg(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal scale,decimal x,decimal y,PdfPageBox destination,bool empty,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.PlaceSvgNative(identity,group,scale,x,y,destination,empty,token);}
}
