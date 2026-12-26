namespace OpenNetPdf;

/// <summary>Limits for inspecting effective stream headers and Catalog extension declarations.</summary>
public sealed class PdfStreamFeatureInspectionOptions
{
    public int MaxStreams { get; init; } = 4096;
    public int MaxExtensions { get; init; } = 64;
    public long MaxResultBytes { get; init; } = 1_048_576;
    public bool RequireComplete { get; init; }
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Declared filter capability; inspection does not validate parameter semantics.</summary>
public enum PdfStreamFilterCapability
{
    GeneralDecoder = 0,
    StructuredImageOnly = 1,
    Undecoded = 2
}

/// <summary>A detached inventory of effective indexed ordinary stream headers and extensions.</summary>
public sealed class PdfStreamFeatureInspection
{
    public IReadOnlyList<PdfStreamFeatureDeclaration> Streams { get; }
    public IReadOnlyList<PdfExtensionDeclaration> Extensions { get; }
    public bool FilterInventoryComplete { get; }
    public bool ExtensionInspectionComplete { get; }
    public int UninspectedObjectCount { get; }

    // The operation must admit these copies, wrappers and their overlapping input
    // collections against both owner storage and result limits before construction.
    internal PdfStreamFeatureInspection(ReadOnlySpan<PdfStreamFeatureDeclaration> streams,
        ReadOnlySpan<PdfExtensionDeclaration> extensions, bool filterInventoryComplete,
        bool extensionInspectionComplete, int uninspectedObjectCount)
    {
        Streams = Array.AsReadOnly(streams.ToArray());
        Extensions = Array.AsReadOnly(extensions.ToArray());
        FilterInventoryComplete = filterInventoryComplete;
        ExtensionInspectionComplete = extensionInspectionComplete;
        UninspectedObjectCount = uninspectedObjectCount;
    }
}

/// <summary>An effective ordinary stream header; a null offset denotes no safe physical anchor.</summary>
public sealed class PdfStreamFeatureDeclaration
{
    public long ObjectNumber { get; }
    public int Generation { get; }
    public long? SourceOffset { get; }
    public IReadOnlyList<PdfStreamFilterStage> FilterStages { get; }

    internal PdfStreamFeatureDeclaration(long objectNumber, int generation, long? sourceOffset,
        ReadOnlySpan<PdfStreamFilterStage> filterStages)
    {
        ObjectNumber = objectNumber;
        Generation = generation;
        SourceOffset = sourceOffset;
        FilterStages = Array.AsReadOnly(filterStages.ToArray());
    }
}

/// <summary>An ordered filter declaration with exact decoded name bytes, excluding the slash.</summary>
public sealed class PdfStreamFilterStage
{
    public IReadOnlyList<byte> NameBytes { get; }
    public bool ParameterPresent { get; }
    public PdfStreamFilterCapability Capability { get; }

    internal PdfStreamFilterStage(ReadOnlySpan<byte> nameBytes, bool parameterPresent,
        PdfStreamFilterCapability capability)
    {
        NameBytes = Array.AsReadOnly(nameBytes.ToArray());
        ParameterPresent = parameterPresent;
        Capability = capability;
    }
}

/// <summary>A structural extension declaration; its vendor semantics are not supported.</summary>
public sealed class PdfExtensionDeclaration
{
    public IReadOnlyList<byte> PrefixBytes { get; }
    public int BaseVersionMajor { get; }
    public int BaseVersionMinor { get; }
    public long ExtensionLevel { get; }
    public long? SourceOffset { get; }
    public bool SemanticsSupported => false;

    internal PdfExtensionDeclaration(ReadOnlySpan<byte> prefixBytes, int baseVersionMajor,
        int baseVersionMinor, long extensionLevel, long? sourceOffset)
    {
        PrefixBytes = Array.AsReadOnly(prefixBytes.ToArray());
        BaseVersionMajor = baseVersionMajor;
        BaseVersionMinor = baseVersionMinor;
        ExtensionLevel = extensionLevel;
        SourceOffset = sourceOffset;
    }
}
