using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("OpenNetPdf.Svg")]

namespace OpenNetPdf;

// Typed optional-package input. No PDF source/operator strings cross this seam.
internal enum SvgNativeVerb { Move,Line,Cubic,Close,Fill,Stroke,Save,Restore,Transform,Clip,End,
    FillRgb,StrokeRgb,LineWidth,LineCap,LineJoin,MiterLimit,Dash,Alpha,BeginOpacityGroup,EndOpacityGroup,FillPaint,StrokePaint,Text,Image }
internal readonly record struct SvgNativeCommand(SvgNativeVerb Verb,decimal X=0,decimal Y=0,
    decimal X2=0,decimal Y2=0,decimal X3=0,decimal Y3=0,PdfFillRule Rule=PdfFillRule.Nonzero,
    ReadOnlyMemory<decimal> Dash=default,SvgNativePaintSource? Paint=null,SvgNativeMaskSource? Mask=null,bool MarkerVertex=true,SvgNativeTextSource? Text=null,SvgNativeImageSource? Image=null);

public sealed partial class PdfPageBuilder
{
    internal void DrawSvgNative(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal a,decimal e,decimal f,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.AppendSvgNative(identity,group,a,e,f,token);}
}
public sealed partial class PdfTransparencyGroupBuilder
{
    internal void DrawSvgNative(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal a,decimal e,decimal f,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.AppendSvgNative(identity,group,a,e,f,token);}
}
public sealed partial class PdfTilingPatternBuilder
{
    internal void DrawSvgNative(PdfDocumentBuilder expected,PdfTransparencyGroup group,decimal a,decimal e,decimal f,CancellationToken token)
    {if(!ReferenceEquals(owner,expected))throw new ArgumentException("Drawing belongs to a different builder.");owner.AppendSvgNative(identity,group,a,e,f,token);}
}
