namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfImage AddSampledImage(ReadOnlyMemory<byte> samples, PdfSampledImageOptions options,
        CancellationToken cancellationToken = default)
    {
        using var op = ImageOwnerOperation.Begin(this, nameof(AddSampledImage), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options);
        RequireCapacity(this.options.MaxImages, images.Length + (long)copiedImageCount + 1, "MaxImages", op.Name);
        var space = RequireColorSpace(options.ColorSpace);
        var width = options.Width; var height = options.Height; var bits = options.BitsPerComponent;
        var alphaBits = options.AlphaBitsPerComponent; var sourceAlpha = options.Alpha;
        var sourceDecode = options.Decode; var interpolate = options.Interpolate; var intent = options.Intent;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (bits is not (1 or 2 or 4 or 8 or 16) || space.Kind == ColorSpaceKind.Indexed && bits == 16)
            throw new ArgumentOutOfRangeException(nameof(options.BitsPerComponent));
        if (alphaBits is not (8 or 16)) throw new ArgumentOutOfRangeException(nameof(options.AlphaBitsPerComponent));
        if (intent is < PdfRenderingIntent.RelativeColorimetric or > PdfRenderingIntent.Saturation)
            throw new ArgumentOutOfRangeException(nameof(options.Intent));
        RequireCapacity(this.options.MaxImageDimension, Math.Max(width, height), "MaxImageDimension", op.Name);
        RequireCapacity(this.options.MaxImagePixels, (long)width * height, "MaxImagePixels", op.Name);
        var rowBits = checked((long)width * space.Components * bits); var rowBytes = (rowBits + 7) / 8;
        var alphaRow = sourceAlpha.IsEmpty ? 0 : checked((long)width * (alphaBits / 8));
        RequireCapacity(this.options.MaxImageRowBytes, rowBytes + alphaRow, "MaxImageRowBytes", op.Name);
        var length = checked(rowBytes * height); var alphaLength = checked(alphaRow * height);
        RequireCapacity(this.options.MaxImageDecodedBytes, length + alphaLength, "MaxImageDecodedBytes", op.Name);
        if (samples.Length != length) throw new ArgumentException("Sample length does not match the packed rows.", nameof(samples));
        if (sourceAlpha.Length != alphaLength) throw new ArgumentException("Alpha length does not match the image.", nameof(options));
        if (length > Array.MaxLength || alphaLength > Array.MaxLength) throw op.Budget.Limit("MaxImageDecodedBytes");
        if (!sourceDecode.IsEmpty && sourceDecode.Length != space.Components * 2)
            throw new ArgumentException("Decode length does not match the color space.", nameof(options));
        byte[]? color = null, alpha = null; decimal[]? decode = null; PdfImage? image = null; PdfImage[]? candidate = null;
        var committed = false;
        try
        {
            op.Reserve(ArrayStorage(samples.Length)); op.Work(samples.Length); color = new byte[samples.Length];
            CopySampleBytes(samples, color, op);
            if (!sourceAlpha.IsEmpty)
            { op.Reserve(ArrayStorage(sourceAlpha.Length)); op.Work(sourceAlpha.Length); alpha = new byte[sourceAlpha.Length]; CopySampleBytes(sourceAlpha, alpha, op); }
            if (!sourceDecode.IsEmpty)
            {
                op.Reserve(ArrayStorage(sourceDecode.Length, 16)); op.Work(sourceDecode.Length); decode = new decimal[sourceDecode.Length];
                for (var i = 0; i < decode.Length; i++) { op.Work(1); decode[i] = sourceDecode.Span[i]; }
                for (var i = 0; i < decode.Length; i++)
                {
                    op.Work(1); PatternNumber(decode[i], nameof(options.Decode));
                    if ((i & 1) != 0 && decode[i - 1] > decode[i]) throw new ArgumentException("Decode endpoints must be ordered.", nameof(options));
                }
            }
            if ((rowBits & 7) != 0)
            {
                var unusedMask = (1 << (8 - (int)(rowBits & 7))) - 1;
                for (var y = 0; y < height; y++)
                { op.Work(1); if ((color[(int)((y + 1) * rowBytes - 1)] & unusedMask) != 0) throw new ArgumentException("Unused row bits must be zero.", nameof(samples)); }
            }
            op.Reserve(ImageStorage); op.Work(1);
            image = new(this, width, height, space.Components, color, alpha, bits, alphaBits)
            { ColorSpaceIdentity = space, Decode = decode ?? [], Interpolate = interpolate, Intent = intent };
            var retained = ImageStorage + ArrayStorage(color.Length) + (alpha is null ? 0 : ArrayStorage(alpha.Length))
                + (decode is null ? 0 : ArrayStorage(decode.Length, 16));
            candidate = PrepareImageRegistration(image, op, out var slots);
            op.Commit(retained + slots); var previous = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= previous; committed = true; return image;
        }
        finally { color = alpha = null; decode = null; candidate = null; if (!committed) image?.Release(); image = null; }
    }

    public PdfImage WithImageColorSpace(PdfImage image, PdfColorSpace space, CancellationToken cancellationToken = default)
    {
        using var op = ImageOwnerOperation.Begin(this, nameof(WithImageColorSpace), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(image); var definition = RequireColorSpace(space);
        RequireCapacity(options.MaxImages, images.Length + (long)copiedImageCount + 1, "MaxImages", op.Name);
        if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to a different builder.", nameof(image));
        _ = image.Payload;
        if (image.OptionalContentIdentity is not null)
            RequireCapacity(options.MaxOptionalContentNodes, optionalContentNodes + VisitOptionalCommands(null, op.Work) + 1,
                "MaxOptionalContentNodes", op.Name);
        if (definition.Components != image.Components) throw new ArgumentException("Color component counts differ.", nameof(space));
        if (image.Kind is not (PdfImageKind.Sampled or PdfImageKind.Jpeg)
            || image.Kind == PdfImageKind.Jpeg && (definition.Kind is not (ColorSpaceKind.Gray or ColorSpaceKind.Rgb or ColorSpaceKind.CalGray or ColorSpaceKind.CalRgb or ColorSpaceKind.IccBased))
            || definition.Kind == ColorSpaceKind.Indexed && image.Precision == 16)
            throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
        op.Reserve(ImageStorage); op.Work(1); PdfImage? binding = new(image, definition); PdfImage[]? candidate = null; var committed = false;
        try
        {
            candidate = PrepareImageRegistration(binding, op, out var slots);
            op.Commit(ImageStorage + slots); var previous = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= previous; committed = true; return binding;
        }
        finally { candidate = null; if (!committed) binding?.Release(); binding = null; }
    }

    private PdfImage[] PrepareImageRegistration(PdfImage image, ImageOwnerOperation op, out long slots)
    {
        RequireCapacity(options.MaxImages, images.Length + (long)copiedImageCount + 1, "MaxImages", op.Name);
        if (images.Length == Array.MaxLength) throw op.Budget.Limit("MaxImages");
        slots = ArrayStorage(images.Length + 1, IntPtr.Size); op.Reserve(slots); op.Work(images.Length + 1L);
        var candidate = new PdfImage[images.Length + 1];
        for (var i = 0; i < images.Length; i++) { op.Work(1); candidate[i] = images[i]; }
        candidate[^1] = image; return candidate;
    }

    private static void CopySampleBytes(ReadOnlyMemory<byte> source, byte[] destination, ImageOwnerOperation op)
    {
        for (var at = 0; at < source.Length; at += 1024)
        { var count = Math.Min(1024, source.Length - at); op.Work(count); source.Span.Slice(at, count).CopyTo(destination.AsSpan(at, count)); }
    }
}
