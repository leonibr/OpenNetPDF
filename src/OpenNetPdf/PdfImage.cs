namespace OpenNetPdf;

public sealed class PdfImage
{
    internal readonly PdfDocumentBuilder Owner;
    internal readonly int Length;
    internal readonly int Components, ColorTransform;
    private byte[]? encoded;
    private byte[]? alpha;
    private byte[]? globals;
    internal readonly int GlobalsLength;
    internal readonly bool EmbeddedAlpha;
    internal readonly PdfImageKind Kind;
    internal readonly int Precision = 8, AlphaPrecision = 8;
    internal readonly CcittDecodeParameters? Fax;
    internal object? ColorSpaceIdentity;
    internal object? OptionalContentIdentity;
    internal PdfImage? ContentEditSource;
    internal long ContentEditBindingStorage;
    internal decimal[] Decode = [];
    internal bool Interpolate;
    internal PdfRenderingIntent? Intent;
    internal bool IsPng => Kind == PdfImageKind.Sampled;
    internal bool HasAlpha => alpha is not null || EmbeddedAlpha;
    internal bool HasGlobals => globals is not null;
    internal int ObjectCount => alpha is not null || HasGlobals ? 2 : 1;
    internal ReadOnlyMemory<byte> Globals => globals is { } data ? data : ReadOnlyMemory<byte>.Empty;
    internal ReadOnlyMemory<byte> Payload => encoded ?? throw new ObjectDisposedException(nameof(PdfImage));
    internal ReadOnlyMemory<byte> Alpha => alpha ?? throw new ObjectDisposedException(nameof(PdfImage));

    internal PdfImage(PdfDocumentBuilder owner, int width, int height, int components, byte[] color, byte[]? alpha, int precision = 8, int alphaPrecision = 8)
    {
        Owner = owner; PixelWidth = width; PixelHeight = height; Components = components;
        encoded = color; this.alpha = alpha; Length = color.Length; Kind = PdfImageKind.Sampled; Precision = precision; AlphaPrecision = alphaPrecision;
    }

    internal PdfImage(PdfDocumentBuilder owner, byte[] encoded, int length, JpegHeader header)
    {
        Owner = owner; this.encoded = encoded; Length = length; Kind = PdfImageKind.Jpeg;
        PixelWidth = header.Width; PixelHeight = header.Height;
        Components = header.Components; ColorTransform = header.ColorTransform;
    }

    internal PdfImage(PdfDocumentBuilder owner, byte[] payload, int length,
        PdfImageKind kind, int width, int height, int components, int precision,
        CcittDecodeParameters? fax = null, byte[]? globals = null, int globalsLength = 0, bool embeddedAlpha = false)
    {
        Owner = owner; encoded = payload; Length = length; Kind = kind;
        PixelWidth = width; PixelHeight = height; Components = components;
        Precision = precision; Fax = fax; this.globals = globals; GlobalsLength = globalsLength; EmbeddedAlpha = embeddedAlpha;
    }

    // Binding aliases immutable owner storage. Each registered binding retains
    // its own references until owner disposal; payload allocation is charged once.
    internal PdfImage(PdfImage source, object? colorSpaceIdentity)
    {
        Owner = source.Owner; Length = source.Length; Components = source.Components;
        ColorTransform = source.ColorTransform; encoded = source.encoded; alpha = source.alpha;
        globals = source.globals; GlobalsLength = source.GlobalsLength; EmbeddedAlpha = source.EmbeddedAlpha;
        Kind = source.Kind; Precision = source.Precision; AlphaPrecision = source.AlphaPrecision;
        Fax = source.Fax; PixelWidth = source.PixelWidth; PixelHeight = source.PixelHeight;
        ColorSpaceIdentity = colorSpaceIdentity; Decode = source.Decode;
        OptionalContentIdentity = source.OptionalContentIdentity;
        Interpolate = source.Interpolate; Intent = source.Intent;
    }

    public int PixelWidth { get; }
    public int PixelHeight { get; }
    internal ReadOnlySpan<byte> Encoded => encoded ?? throw new ObjectDisposedException(nameof(PdfImage));
    internal void Release() { encoded = null; alpha = null; globals = null; ColorSpaceIdentity = null; OptionalContentIdentity = null; ContentEditSource = null; ContentEditBindingStorage = 0; Decode = []; }
}

public sealed class PdfPngOptions
{
    public bool LeaveOpen { get; init; } = true;
    public long MaxInputBytes { get; init; } = 16_777_216;
    public int MaxDimension { get; init; } = 16_384;
    public long MaxPixels { get; init; } = 16_777_216;
    public int MaxChunks { get; init; } = 4096;
    public long MaxDecodedBytes { get; init; } = 67_108_864;
    public long MaxInflatedBytes { get; init; } = 83_886_080;
}

public sealed class PdfJpegOptions
{
    public bool LeaveOpen { get; init; } = true;
    public long MaxInputBytes { get; init; } = 16_777_216;
    public int MaxDimension { get; init; } = 16_384;
    public long MaxPixels { get; init; } = 16_777_216;
    public int MaxMarkers { get; init; } = 1_024;
}

internal readonly record struct JpegHeader(int Width, int Height, int Components, int ColorTransform);
