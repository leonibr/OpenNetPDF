namespace PdfLibrary;

public enum PdfPngPixelMode { Rgba8 = 0, Rgb8 = 1 }

/// <summary>Finite limits and stream ownership for raster PNG output.</summary>
public sealed class PdfPngWriteOptions
{
    public bool LeaveOpen { get; init; } = true;
    public long MaxOutputBytes { get; init; } = 67_108_864;
    public long MaxAccountedStorageBytes { get; init; } = 8_388_608;
    public long MaxWork { get; init; } = 100_000_000;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
    public PdfPngPixelMode PixelMode { get; init; } = PdfPngPixelMode.Rgba8;
    /// <summary>An optional opaque RGB8 backdrop; RGBA8 does not accept a matte.</summary>
    /// <remarks>Each output byte is (source*alpha + matte*(255-alpha) + 127)/255
    /// using integer division over the existing encoded sRGB bytes.</remarks>
    public PdfRgba32? Matte { get; init; }
}

/// <summary>Detached metadata for a completely written PNG.</summary>
public sealed class PdfPngWriteReport
{
    public long BytesWritten { get; }
    public int Width { get; }
    public int Height { get; }
    public PdfPngPixelMode PixelMode { get; }
    public uint PixelsPerMetreX { get; }
    public uint PixelsPerMetreY { get; }
    public bool DpiRounded { get; }
    internal PdfPngWriteReport(long bytesWritten, int width, int height, PdfPngPixelMode pixelMode,
        uint pixelsPerMetre, bool dpiRounded)
    {
        BytesWritten = bytesWritten; Width = width; Height = height; PixelMode = pixelMode;
        PixelsPerMetreX = PixelsPerMetreY = pixelsPerMetre; DpiRounded = dpiRounded;
    }
}
