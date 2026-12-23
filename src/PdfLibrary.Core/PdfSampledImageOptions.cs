namespace PdfLibrary;

public enum PdfRenderingIntent
{ RelativeColorimetric = 0, AbsoluteColorimetric = 1, Perceptual = 2, Saturation = 3 }

public sealed class PdfSampledImageOptions
{
    public int Width { get; init; }
    public int Height { get; init; }
    public PdfColorSpace ColorSpace { get; init; } = null!;
    public int BitsPerComponent { get; init; } = 8;
    public ReadOnlyMemory<decimal> Decode { get; init; }
    public ReadOnlyMemory<byte> Alpha { get; init; }
    public int AlphaBitsPerComponent { get; init; } = 8;
    public bool Interpolate { get; init; }
    public PdfRenderingIntent? Intent { get; init; }
}
