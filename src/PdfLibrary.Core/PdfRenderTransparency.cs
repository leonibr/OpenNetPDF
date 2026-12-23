namespace PdfLibrary;

internal readonly record struct PdfRenderRectangle(double Left,double Bottom,double Right,double Top);
internal sealed record PdfRenderSoftMask(long Identity,bool Luminosity,ReadOnlyMemory<double> Backdrop,
    PdfRenderFunctionProgram? Transfer,PdfRenderSource Source);
internal readonly record struct PdfRenderCompositeState(double Stroke,double Fill,PdfBlendMode Blend,
    bool AlphaIsShape,bool TextKnockout,PdfRenderSoftMask? Mask)
{
    internal static PdfRenderCompositeState Initial=>new(1,1,PdfBlendMode.Normal,false,true,null);
}
internal sealed record PdfRenderGroup(bool Transparency,bool Isolated,bool Knockout,
    PdfRenderColorSpace? ColorSpace,PdfRenderRectangle Box,PdfRenderMatrix FormToPage,PdfRenderSource Source);
