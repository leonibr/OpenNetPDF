namespace OpenNetPdf;

[Flags]
public enum PdfAssetKinds { Image = 1, Font = 2, Path = 4, All = 7 }
public enum PdfAssetKind { Image, Font, Path, AuxiliaryStream }
public enum PdfAssetRepresentation { EncodedStream, DecodedStream }
public enum PdfAssetMetadataKind { Null, Boolean, Number, Name, ByteString, Array, Dictionary, AssetReference }
public readonly record struct PdfAssetMatrix(double A, double B, double C, double D, double E, double F);

/// <summary>Bounds a closed inventory of ordinarily executed page assets and their dependencies.</summary>
public sealed class PdfAssetExtractionOptions
{
    public PdfAssetKinds Kinds { get; init; } = PdfAssetKinds.All;
    public int MaxAssets { get; init; } = 4096;
    public int MaxOccurrences { get; init; } = 100_000;
    public int MaxFormDepth { get; init; } = 64;
    public int MaxFormInvocations { get; init; } = 10_000;
    public int MaxPathSegments { get; init; } = 100_000;
    public int MaxMetadataNodes { get; init; } = 262_144;
    public int MaxMetadataDepth { get; init; } = 64;
    public long MaxEncodedBytes { get; init; } = 67_108_864;
    public long MaxDecodedBytes { get; init; } = 67_108_864;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 33_554_432;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Controls exact payload or PDF transport output to a caller-owned stream.</summary>
public sealed class PdfAssetCopyOptions
{
    public PdfAssetRepresentation Representation { get; init; }
    public bool LeaveOpen { get; init; } = true;
    public long MaxOutputBytes { get; init; } = 67_108_864;
    public long MaxDecodedBytes { get; init; } = 67_108_864;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>An immutable description with an opaque binding to its original live reader.</summary>
public sealed class PdfAsset
{
    public int Index { get; }
    public PdfAssetKind Kind { get; }
    public long? EncodedByteLength { get; }
    public long? SourceObjectNumber { get; }
    public int? SourceGeneration { get; }
    public long? SourceOffset { get; }
    public PdfAssetMetadata Metadata { get; }
    public PdfAssetImageInfo? Image { get; }
    public PdfAssetFontInfo? Font { get; }
    public PdfAssetPathInfo? Path { get; }
    internal PdfAssetBinding Binding { get; }
    internal PdfAsset(int index, PdfAssetKind kind, long? length, long? number, int? generation,
        long? offset, PdfAssetMetadata metadata, PdfAssetImageInfo? image, PdfAssetBinding binding, PdfAssetFontInfo? font = null, PdfAssetPathInfo? path = null)
    {
        Index = index; Kind = kind; EncodedByteLength = length; SourceObjectNumber = number;
        SourceGeneration = generation; SourceOffset = offset; Metadata = metadata; Image = image; Binding = binding; Font = font; Path = path;
    }
}

internal sealed class PdfAssetBinding(object owner, long number, int generation, long start, long length)
{
    internal object? Owner = owner;
    internal readonly long Number = number, Start = start, Length = length;
    internal readonly int Generation = generation;
    internal PdfAssetBinding? Next;
}

public sealed class PdfAssetOccurrence
{
    public int Index { get; }
    public int AssetIndex { get; }
    public IReadOnlyList<int> InvocationPath { get; }
    public PdfAssetMatrix Transform { get; }
    public bool HasClipping { get; }
    public bool HasTransparency { get; }
    public IReadOnlyList<int> DependencyAssetIndices { get; }
    public PdfAssetMetadata GraphicsState { get; }
    internal PdfAssetOccurrence(int index, int asset, int[] path, PdfAssetMatrix transform,
        bool clipping, bool transparency, int[] dependencies, PdfAssetMetadata graphicsState)
    {
        Index = index; AssetIndex = asset; InvocationPath = Array.AsReadOnly(path); Transform = transform;
        HasClipping = clipping; HasTransparency = transparency; DependencyAssetIndices = Array.AsReadOnly(dependencies); GraphicsState = graphicsState;
    }
}

public sealed class PdfAssetImageInfo
{
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public int? BitsPerComponent { get; }
    public bool IsImageMask { get; }
    public IReadOnlyList<int> DependencyAssetIndices { get; }
    internal PdfAssetImageInfo(int width, int height, int? bits, bool mask, int[] dependencies)
    { PixelWidth = width; PixelHeight = height; BitsPerComponent = bits; IsImageMask = mask; DependencyAssetIndices = Array.AsReadOnly(dependencies); }
}

public sealed class PdfAssetFontInfo
{
    public string Subtype { get; }
    public string? BaseFontName { get; }
    public string? ProgramSubtype { get; }
    public bool IsEmbedded { get; }
    public IReadOnlyList<int> DependencyAssetIndices { get; }
    internal PdfAssetFontInfo(string subtype, string? baseFont, string? program, bool embedded, int[] dependencies)
    { Subtype = subtype; BaseFontName = baseFont; ProgramSubtype = program; IsEmbedded = embedded; DependencyAssetIndices = Array.AsReadOnly(dependencies); }
}

public sealed class PdfAssetPathInfo
{
    public string PaintOperator { get; }
    public IReadOnlyList<PdfAssetPathSegment> Segments { get; }
    public PdfAssetMetadata PaintState { get; }
    internal PdfAssetPathInfo(string paint, PdfAssetPathSegment[] segments, PdfAssetMetadata state)
    { PaintOperator = paint; Segments = Array.AsReadOnly(segments); PaintState = state; }
}

public sealed class PdfAssetPathSegment
{
    public string Operator { get; }
    public IReadOnlyList<double> Coordinates { get; }
    public PdfAssetMatrix Transform { get; }
    internal PdfAssetPathSegment(string operation, double[] coordinates, PdfAssetMatrix transform)
    { Operator = operation; Coordinates = Array.AsReadOnly(coordinates); Transform = transform; }
}

public sealed class PdfAssetMetadata
{
    public PdfAssetMetadataKind Kind { get; }
    public bool? Boolean { get; }
    public double? Number { get; }
    public string? Name { get; }
    public IReadOnlyList<byte> Bytes { get; }
    public IReadOnlyList<PdfAssetMetadata> Items { get; }
    public IReadOnlyList<PdfAssetMetadataEntry> Entries { get; }
    public int? AssetIndex { get; }
    internal PdfAssetMetadata(PdfAssetMetadataKind kind, bool? boolean = null, double? number = null,
        string? name = null, byte[]? bytes = null, PdfAssetMetadata[]? items = null,
        PdfAssetMetadataEntry[]? entries = null, int? asset = null)
    {
        Kind = kind; Boolean = boolean; Number = number; Name = name; AssetIndex = asset;
        Bytes = bytes is null ? Array.Empty<byte>() : Array.AsReadOnly(bytes);
        Items = items is null ? Array.Empty<PdfAssetMetadata>() : Array.AsReadOnly(items);
        Entries = entries is null ? Array.Empty<PdfAssetMetadataEntry>() : Array.AsReadOnly(entries);
    }
}

public sealed record PdfAssetMetadataEntry(string Name, PdfAssetMetadata Value);
