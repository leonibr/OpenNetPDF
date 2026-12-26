namespace OpenNetPdf;

public enum PdfRedactionSharedContentPolicy { RemoveAllAffectedUses, RefuseShared }

/// <summary>Selects complete path paint units in unrotated page-default user space, including boundary contact.</summary>
public sealed record PdfRedactionRegion(int PageIndex, PdfPageBox Bounds);

/// <summary>Whole-unit path, literal-text and selected whole-image removal in the approved clear-content profile.</summary>
public sealed class PdfRedactionOptions
{
    public IReadOnlyList<PdfRedactionRegion> Regions { get; init; } = Array.Empty<PdfRedactionRegion>();
    /// <summary>Nonempty, strict UTF16 ordinal literals; no normalization or fabricated whitespace. Matches select complete contributing shows.</summary>
    public IReadOnlyList<string> TextMatches { get; init; } = Array.Empty<string>();
    /// <summary>Selects complete supported image units, including shared uses; no replacement samples or overlay concealment.</summary>
    public IReadOnlyList<PdfRedactionRegion> ImageRemovalRegions { get; init; } = Array.Empty<PdfRedactionRegion>();
    /// <summary>Selects supported DeviceGray/DeviceRGB/DeviceCMYK 1/2/4/8/16-bit images whose finite Decode pairs have a native endpoint that maps exactly to process black. Valid color-key arrays are preserved; requests refuse if opaque-black replacement would itself be masked. Conservative inverse cell ranges are replaced.</summary>
    public IReadOnlyList<PdfRedactionRegion> ImageSampleReplacementRegions { get; init; } = Array.Empty<PdfRedactionRegion>();
    /// <summary>Selects cells in supported one-bit ImageMask images whose Decode is [0 1] or [1 0], and makes them transparent so prior page contents remain visible.</summary>
    public IReadOnlyList<PdfRedactionRegion> ImageStencilErasureRegions { get; init; } = Array.Empty<PdfRedactionRegion>();
    /// <summary>Permanently retains the largest rectangular block of complete source cells contained in each requested image region.</summary>
    public IReadOnlyList<PdfRedactionRegion> ImageCropRegions { get; init; } = Array.Empty<PdfRedactionRegion>();
    public PdfRedactionSharedContentPolicy SharedContentPolicy { get; init; }
    public bool LeaveOpen { get; init; }
    public IPdfScratchFactory? ScratchFactory { get; init; }
    public IPdfAsyncScratchFactory? AsyncScratchFactory { get; init; }
    public PdfRedactionLimits Limits { get; init; } = new();
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(60);
}

public sealed class PdfRedactionLimits
{
    public int MaxRequests { get; init; } = 1024;
    public int MaxPages { get; init; } = 4096;
    public int MaxProgramObjects { get; init; } = 100000;
    public long MaxProgramInvocations { get; init; } = 1000000;
    public long MaxGraphEdges { get; init; } = 2000000;
    public int MaxDepth { get; init; } = 64;
    public long MaxPaintUnits { get; init; } = 1000000;
    public long MaxPathSegments { get; init; } = 2000000;
    public long MaxTextCodeUnits { get; init; } = 65536;
    public long MaxGlyphs { get; init; } = 1000000;
    public long MaxFontBytes { get; init; } = 67108864;
    public int MaxImages { get; init; } = 4096;
    public long MaxImagePixels { get; init; } = 64000000;
    public long MaxImageSamples { get; init; } = 256000000;
    public int MaxImageDimension { get; init; } = 32768;
    public long MaxImageRowBytes { get; init; } = 16777216;
    public long MaxImageEncodedBytes { get; init; } = 268435456;
    public long MaxDecodedBytes { get; init; } = 268435456;
    public long MaxRewrittenBytes { get; init; } = 268435456;
    public long MaxOutputBytes { get; init; } = 536870912;
    public long MaxScratchBytes { get; init; } = 1073741824;
    public long MaxAccountedStorageBytes { get; init; } = 268435456;
    public long MaxWork { get; init; } = 200000000;
    public int MaxDiagnostics { get; init; } = 4096;
}
