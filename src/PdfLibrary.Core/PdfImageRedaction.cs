namespace PdfLibrary;

// Private facts are independently owned; no reader values or borrowed payload
// memory survives the actual interpreter's image acquisition callback.
internal sealed record PdfRedactionImage(PdfRedactionSourceIdentity? Identity, int Width, int Height,
    int Components, int Precision, byte[] ResourceName, byte[] InlineBody, byte[]? Samples = null, bool Interpolate = false,
    int BlackHighMask = 0, double[]? DecodePairs = null, bool DecodeWasIgnored = false, bool Stencil = false,int[]? InlineColorKey = null,
    PdfRedactionImageSoftMask? SoftMask = null,bool HasSoftMask = false,
    PdfRedactionSourceIdentity? HardMaskIdentity = null,bool HasIntrinsicAlpha = false,byte[]? IntrinsicAlphaSamples = null,
    PdfRedactionImageHardMask? HardMask = null);

internal sealed record PdfRedactionImageSoftMask(PdfRedactionSourceIdentity Identity, int Width, int Height,
    byte[] Samples, double[] DecodePairs, bool Interpolate);
internal sealed record PdfRedactionImageHardMask(PdfRedactionSourceIdentity Identity, int Width, int Height,
    byte[] Samples, double[] DecodePairs, bool Interpolate);

internal readonly record struct PdfRedactionImageCropTransform(double A,double B,double C,double D,double E,double F);

internal interface IPdfImageRedactionOperation
{
    int ImageRequestCount { get; }
    int ImageRemovalRequestCount { get; }
    long RemainingImageEncodedBytes { get; }
    bool ImageSampleReplacementTouches(int page, double a, double b, double c, double d, double e, double f);
    bool ImageStencilErasureTouches(int page, double a, double b, double c, double d, double e, double f);
    bool ImageCropTouches(int page, double a, double b, double c, double d, double e, double f);
    void ImageSampleReplacementBytes(long count);
    void AdmitImageGrid(int width,int height,int components,int precision);
    void ImageEncodedBytes(long count);
    void AdmitImage(int width, int height, int components, int precision, long encodedBytes);
}

public sealed partial class PdfDocumentBuilder
{
    internal static void EmitImageRedactionOperator(PdfRedactionOperator command,
        PdfRedactionTextFragment text, Action<ReadOnlyMemory<byte>> binary, Action<long> work,byte[]? replacementInlineBody=null,
        PdfRedactionImageCropTransform? crop=null)
    {
        var image = command.Image ?? throw new InvalidOperationException("Missing typed image invocation.");
        if(crop is { } transform)
        {
            text("q\n");
            EmitRedactionNumber(transform.A,text,work);text(" ");EmitRedactionNumber(transform.B,text,work);text(" ");
            EmitRedactionNumber(transform.C,text,work);text(" ");EmitRedactionNumber(transform.D,text,work);text(" ");
            EmitRedactionNumber(transform.E,text,work);text(" ");EmitRedactionNumber(transform.F,text,work);text(" cm\n");
        }
        if (image.Identity is null)
        {
            var body=replacementInlineBody??image.InlineBody;
            work(body.Length); binary(body);
            if(crop is not null)text("Q\n");
            return;
        }
        work(checked(16L + 3L * image.ResourceName.Length));
        const string hex = "0123456789ABCDEF";
        Span<char> chars = stackalloc char[3];
        text("/");
        foreach (byte b in image.ResourceName)
        {
            work(1);
            if (b is >= 33 and <= 126 && b is not ((byte)'#' or (byte)'%' or (byte)'(' or (byte)')'
                or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/'))
            { chars[0] = (char)b; text(chars[..1]); }
            else { chars[0] = '#'; chars[1] = hex[b >> 4]; chars[2] = hex[b & 15]; text(chars); }
        }
        chars.Clear();
        text(" Do\n");
        if(crop is not null)text("Q\n");
    }
}
