namespace OpenNetPdf;

// Borrowed only during the guarded synchronous Image callback. Canonical rows
// are top-to-bottom, interleaved unsigned native samples: one byte per sample
// for precision<=8 and two big-endian bytes for precision>8. Decode is applied
// by the consuming sampler, never by ToUnicode, palette guesses or host codecs.
internal sealed record PdfRenderImagePlane(int Width,int Height,int Components,int Precision,
    int RowBytes,ReadOnlyMemory<byte> Samples,ReadOnlyMemory<double> Decode,
    bool IsStencil,bool Interpolate,ReadOnlyMemory<int> ColorKey,ReadOnlyMemory<double> Matte,
    PdfRenderImagePlane? Mask,PdfRenderSource Source)
{
    // Width, Height and RowBytes describe the source. With a grid, Samples
    // stores only the selected 8-bit JPEG texels in compact row-major order.
    internal PdfRenderSampleGrid? Grid { get; init; }
    internal PdfRenderColorSpace? ColorSpace { get; init; }
    internal PdfRenderingIntent? RenderingIntent { get; init; }
}
