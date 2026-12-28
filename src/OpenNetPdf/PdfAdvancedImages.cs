namespace OpenNetPdf;

public enum PdfFaxEncoding { Group3OneDimensional, Group3Mixed, Group4 }
public enum PdfDecodedImageColor { Gray, Rgb }
public sealed class PdfCcittOptions
{
    public int Columns { get; init; }
    public int Rows { get; init; }
    public PdfFaxEncoding Encoding { get; init; } = PdfFaxEncoding.Group4;
    public bool EndOfLine { get; init; }
    public bool EncodedByteAlign { get; init; }
    public bool EndOfBlock { get; init; } = true;
    public bool BlackIs1 { get; init; }
    public bool LeaveOpen { get; init; } = true;
}
public sealed class PdfAdvancedImageOptions
{
    public bool LeaveOpen { get; init; } = true;
}
public sealed class PdfImageDecodeOptions
{
    public bool LeaveOpen { get; init; } = true;
    public long MaxOutputBytes { get; init; } = 67_108_864;
}
public sealed record PdfDecodedImageInfo(int PixelWidth, int PixelHeight,
    PdfDecodedImageColor Color, int SamplePrecision, int StorageBitsPerSample,
    bool HasAlpha, int RowBytes, long ByteLength);

internal enum PdfImageKind { Sampled, Jpeg, Ccitt, Jbig2, Jpeg2000 }
