namespace PdfLibrary;

public enum PdfSvgExportMode { Vector = 0, RasterizedPage = 1 }
public enum PdfSvgAppearanceMode { Include = 0, ContentOnly = 1 }

/// <summary>Controls a bounded visual export of an original PDF page.</summary>
public sealed class PdfSvgExportOptions
{
    public bool LeaveOpen { get; init; } = true;
    public PdfSvgExportMode Mode { get; init; } = PdfSvgExportMode.Vector;
    public PdfRenderPageBox PageBox { get; init; } = PdfRenderPageBox.Crop;
    public PdfPageBox? Region { get; init; }
    public int AdditionalRotation { get; init; }
    public PdfRgba32? Background { get; init; }
    public double Dpi { get; init; } = 96;
    public PdfSvgAppearanceMode Appearances { get; init; } = PdfSvgAppearanceMode.Include;
    public PdfOptionalContentState? OptionalContentState { get; init; }
    public IReadOnlyList<PdfRenderFontBinding> FontBindings { get; init; } = [];
    public PdfSvgExportLimits Limits { get; init; } = new();
}

/// <summary>Whole-export ceilings; they never raise the reader's own limits.</summary>
public sealed class PdfSvgExportLimits
{
    public long MaxOutputBytes { get; init; } = 67_108_864;
    public long MaxAccountedStorageBytes { get; init; } = 268_435_456;
    public long MaxDecodedBytes { get; init; } = 268_435_456;
    public long MaxWork { get; init; } = 100_000_000;
    public long MaxCommands { get; init; } = 1_000_000;
    public long MaxPathSegments { get; init; } = 1_000_000;
    public long MaxGlyphs { get; init; } = 100_000;
    public long MaxGlyphPoints { get; init; } = 1_000_000;
    public long MaxFontProgramBytes { get; init; } = 67_108_864;
    public int MaxResources { get; init; } = 16_384;
    public long MaxXmlElements { get; init; } = 1_000_000;
    public int MaxResourceDepth { get; init; } = 64;
    public int MaxGroupDepth { get; init; } = 32;
    public long MaxResourceInvocations { get; init; } = 100_000;
    public long MaxFunctionEvaluations { get; init; } = 1_000_000;
    public long MaxImagePixels { get; init; } = 16_777_216;
    public long MaxRasterPixels { get; init; } = 16_777_216;
    public int MaxRasterWidth { get; init; } = 16_384;
    public int MaxRasterHeight { get; init; } = 16_384;
    public int MaxDiagnostics { get; init; } = 1_024;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
