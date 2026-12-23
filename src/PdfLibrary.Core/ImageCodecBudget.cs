namespace PdfLibrary;

internal interface IImageRowDecoder : IDisposable
{
    int Width { get; }
    int Height { get; }
    int Components { get; }
    int Precision { get; }
    bool HasAlpha { get; }
    bool ReadRow(Span<byte> destination);
    void Complete();
}

internal sealed class ImageCodecLimits
{
    internal long MaxImageEncodedBytes { get; init; } = 16_777_216;
    internal int MaxImageDimension { get; init; } = 16_384;
    internal long MaxImagePixels { get; init; } = 16_777_216;
    internal long MaxImageDecodedBytes { get; init; } = 67_108_864;
    internal int MaxImageMarkers { get; init; } = 1024;
    internal int MaxImageCodecRecords { get; init; } = 65_536;
    internal int MaxImageCodecDepth { get; init; } = 32;
    internal int MaxImageRowBytes { get; init; } = 1_048_576;
    internal long MaxImageCodecScratchBytes { get; init; } = 67_108_864;
    internal int MaxTiffDirectories { get; init; } = 1024;
    internal int MaxTiffBlocks { get; init; } = 65_536;
    internal int MaxJbig2Segments { get; init; } = 4096;
    internal int MaxJbig2Symbols { get; init; } = 65_536;
    internal long MaxJbig2SymbolPixels { get; init; } = 16_777_216;
    internal int MaxJpxTiles { get; init; } = 1024;
    internal int MaxJpxTileParts { get; init; } = 4096;
    internal int MaxJpxCodeBlocks { get; init; } = 65_536;
    internal int MaxJpxPackets { get; init; } = 262_144;
    internal int MaxJpxLayers { get; init; } = 256;
    internal int MaxJpxDecompositionLevels { get; init; } = 32;
    internal int MaxJpegScans { get; init; } = 256;
    internal static ImageCodecLimits From(PdfBuildOptions options) => new()
    {
        MaxImageEncodedBytes = options.MaxImageEncodedBytes,
        MaxImageDimension = options.MaxImageDimension,
        MaxImagePixels = options.MaxImagePixels,
        MaxImageDecodedBytes = options.MaxImageDecodedBytes,
        MaxImageMarkers = options.MaxImageMarkers,
        MaxImageCodecRecords = options.MaxImageCodecRecords,
        MaxImageCodecDepth = options.MaxImageCodecDepth,
        MaxImageRowBytes = options.MaxImageRowBytes,
        MaxImageCodecScratchBytes = options.MaxImageCodecScratchBytes,
        MaxTiffDirectories = options.MaxTiffDirectories,
        MaxTiffBlocks = options.MaxTiffBlocks,
        MaxJbig2Segments = options.MaxJbig2Segments,
        MaxJbig2Symbols = options.MaxJbig2Symbols,
        MaxJbig2SymbolPixels = options.MaxJbig2SymbolPixels,
        MaxJpxTiles = options.MaxJpxTiles,
        MaxJpxTileParts = options.MaxJpxTileParts,
        MaxJpxCodeBlocks = options.MaxJpxCodeBlocks,
        MaxJpxPackets = options.MaxJpxPackets,
        MaxJpxLayers = options.MaxJpxLayers,
        MaxJpxDecompositionLevels = options.MaxJpxDecompositionLevels,
        MaxJpegScans = options.MaxJpegScans,
    };
    internal static ImageCodecLimits From(PdfOpenOptions options, ImageCodecLimits? ceiling = null) => new()
    {
        MaxImageEncodedBytes = ceiling is null ? options.MaxImageEncodedBytes : Math.Min(options.MaxImageEncodedBytes, ceiling.MaxImageEncodedBytes),
        MaxImageDimension = ceiling is null ? options.MaxImageDimension : Math.Min(options.MaxImageDimension, ceiling.MaxImageDimension),
        MaxImagePixels = ceiling is null ? options.MaxImagePixels : Math.Min(options.MaxImagePixels, ceiling.MaxImagePixels),
        MaxImageDecodedBytes = ceiling is null ? options.MaxImageDecodedBytes : Math.Min(options.MaxImageDecodedBytes, ceiling.MaxImageDecodedBytes),
        MaxImageMarkers = ceiling is null ? options.MaxImageMarkers : Math.Min(options.MaxImageMarkers, ceiling.MaxImageMarkers),
        MaxImageCodecRecords = ceiling is null ? options.MaxImageCodecRecords : Math.Min(options.MaxImageCodecRecords, ceiling.MaxImageCodecRecords),
        MaxImageCodecDepth = ceiling is null ? options.MaxImageCodecDepth : Math.Min(options.MaxImageCodecDepth, ceiling.MaxImageCodecDepth),
        MaxImageRowBytes = ceiling is null ? options.MaxImageRowBytes : Math.Min(options.MaxImageRowBytes, ceiling.MaxImageRowBytes),
        MaxImageCodecScratchBytes = ceiling is null ? options.MaxImageCodecScratchBytes : Math.Min(options.MaxImageCodecScratchBytes, ceiling.MaxImageCodecScratchBytes),
        MaxTiffDirectories = ceiling is null ? options.MaxTiffDirectories : Math.Min(options.MaxTiffDirectories, ceiling.MaxTiffDirectories),
        MaxTiffBlocks = ceiling is null ? options.MaxTiffBlocks : Math.Min(options.MaxTiffBlocks, ceiling.MaxTiffBlocks),
        MaxJbig2Segments = ceiling is null ? options.MaxJbig2Segments : Math.Min(options.MaxJbig2Segments, ceiling.MaxJbig2Segments),
        MaxJbig2Symbols = ceiling is null ? options.MaxJbig2Symbols : Math.Min(options.MaxJbig2Symbols, ceiling.MaxJbig2Symbols),
        MaxJbig2SymbolPixels = ceiling is null ? options.MaxJbig2SymbolPixels : Math.Min(options.MaxJbig2SymbolPixels, ceiling.MaxJbig2SymbolPixels),
        MaxJpxTiles = ceiling is null ? options.MaxJpxTiles : Math.Min(options.MaxJpxTiles, ceiling.MaxJpxTiles),
        MaxJpxTileParts = ceiling is null ? options.MaxJpxTileParts : Math.Min(options.MaxJpxTileParts, ceiling.MaxJpxTileParts),
        MaxJpxCodeBlocks = ceiling is null ? options.MaxJpxCodeBlocks : Math.Min(options.MaxJpxCodeBlocks, ceiling.MaxJpxCodeBlocks),
        MaxJpxPackets = ceiling is null ? options.MaxJpxPackets : Math.Min(options.MaxJpxPackets, ceiling.MaxJpxPackets),
        MaxJpxLayers = ceiling is null ? options.MaxJpxLayers : Math.Min(options.MaxJpxLayers, ceiling.MaxJpxLayers),
        MaxJpxDecompositionLevels = ceiling is null ? options.MaxJpxDecompositionLevels : Math.Min(options.MaxJpxDecompositionLevels, ceiling.MaxJpxDecompositionLevels),
        MaxJpegScans = ceiling is null ? options.MaxJpegScans : Math.Min(options.MaxJpegScans, ceiling.MaxJpegScans),
    };
}

// One invocation borrows the same owner's accounting. No decoder owns a caller
// stream, resets a lifetime budget, or retains this context after its disposal.
internal sealed class ImageCodecBudget(ImageCodecLimits limits, Action<long> work,
    Action checkpoint, Action<long> storage, Action<long> decoded, string operation,
    long? sourceOffset = null) : IDisposable
{
    internal ImageCodecLimits Limits { get; } = limits;
    private ImageCodecBudget? accountingOwner;
    private long borrowedStorage;
    private bool closed;
    private long scratch, produced, records;
    private int depth;
    internal void Check() { ObjectDisposedException.ThrowIf(closed, this); if (accountingOwner is { } owner) owner.Check(); else checkpoint(); }
    internal ImageCodecBudget WithoutProduction()
    {
        Reserve(256);
        try { return new(Limits, work, checkpoint, storage, decoded, operation, sourceOffset) { accountingOwner = this, borrowedStorage = 256 }; }
        catch { Release(256); throw; }
    }
    public void Dispose()
    {
        if (closed) return; closed = true;
        var owner = accountingOwner; accountingOwner = null;
        var held = borrowedStorage; borrowedStorage = 0;
        if (held != 0) owner!.Release(held);
    }
    internal void Work(long amount = 1)
    {
        if (accountingOwner is { } owner) { owner.Work(amount); return; }
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Check();
        while (amount != 0) { var step = Math.Min(1024, amount); work(step); amount -= step; Check(); }
    }
    internal void Reserve(long bytes)
    {
        if (accountingOwner is { } owner) { owner.Reserve(bytes); return; }
        Check();
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        if (bytes > Limits.MaxImageCodecScratchBytes - scratch) throw Limit("MaxImageCodecScratchBytes");
        storage(bytes); scratch += bytes;
    }
    internal void Release(long bytes)
    {
        if (accountingOwner is { } owner) { owner.Release(bytes); return; }
        if (bytes < 0 || bytes > scratch) throw new InvalidOperationException("Codec scratch accounting mismatch.");
        storage(-bytes); scratch -= bytes;
    }
    internal void Produced(long bytes)
    {
        if (accountingOwner is not null) { Check(); return; }
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        // Actual production consumes lifetime prefixes even if a following
        // checkpoint or image-local ceiling refuses the attempt.
        decoded(bytes);
        if (bytes > Limits.MaxImageDecodedBytes - produced)
        { produced = Limits.MaxImageDecodedBytes; throw Limit("MaxImageDecodedBytes"); }
        produced += bytes; Check();
    }
    internal void Record(long count = 1)
    {
        if (accountingOwner is { } owner) { owner.Record(count); return; }
        Work(1);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count > Limits.MaxImageCodecRecords - records) throw Limit("MaxImageCodecRecords");
        records += count;
    }
    internal void Enter()
    { if (accountingOwner is { } owner) { owner.Enter(); return; } Work(1); if (depth >= Limits.MaxImageCodecDepth) throw Limit("MaxImageCodecDepth"); depth++; }
    internal void Leave()
    { if (accountingOwner is { } owner) { owner.Leave(); return; } if (depth == 0) throw new InvalidOperationException("Codec depth accounting mismatch."); depth--; }
    internal PdfException Malformed(long? offset = null) => new("MalformedInput", operation,
        featureId: "PDF-015", sourceOffset: sourceOffset ?? offset);
    internal PdfException Unsupported(long? offset = null) => new("UnsupportedFeature", operation,
        featureId: "PDF-015", sourceOffset: sourceOffset ?? offset);
    internal PdfException Limit(string name, long? offset = null) => new("ResourceLimitExceeded", operation,
        limitName: name, featureId: "PDF-080", sourceOffset: sourceOffset ?? offset);
}
