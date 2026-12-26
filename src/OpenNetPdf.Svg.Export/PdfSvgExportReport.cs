namespace OpenNetPdf;

public enum PdfSvgExportReason
{
    VisualSnapshot, ViewerAntialiasing, HairlineAtExportScale, DegenerateFillAtExportScale, StrokeOutlinedAtExportScale, DeviceGrayAssumption, DeviceRgbAssumption,
    CalibratedIntentRelativeMapping, OutputGamutClipping, IccIntentTagFallback,
    IccModelIntentMapping, AlternateSpotColor, AllColorantsScreenGray, IccLut8XyzCompatibility,
    TextOutlined, ExplicitFontSubstitution, SyntheticVerticalPhantoms, ImageSamplesNormalized, ImageMaskBaked,
    ImageMaskResampled, ImageSamplingViewerDependent, PatternAtExportScale,
    RequestedAppearanceExclusion, PageRasterized
}

public sealed class PdfSvgExportReportEntry
{
    public PdfSvgExportReason Reason { get; }
    public string FeatureId { get; }
    public long? SourceObjectNumber { get; }
    public int? SourceGeneration { get; }
    public long? SourceOffset { get; }
    public IReadOnlyList<int> OccurrencePath { get; }
    public long OccurrenceCount { get; }
    internal PdfSvgExportReportEntry(PdfSvgExportReason reason, PdfRenderSource source, long count)
    {
        Reason = reason; FeatureId = "PDF-070"; SourceObjectNumber = source.ObjectNumber;
        SourceGeneration = source.Generation; SourceOffset = source.Offset;
        OccurrencePath = Array.AsReadOnly(Array.Empty<int>()); OccurrenceCount = count;
    }
}

/// <summary>Detached facts about a successfully written visual SVG snapshot.</summary>
public sealed class PdfSvgExportReport
{
    public PdfSvgExportMode Mode { get; }
    public int SourcePageIndex { get; }
    public PdfPageBox EffectiveRegion { get; }
    public int EffectiveRotation { get; }
    public double Width { get; }
    public double Height { get; }
    public double Dpi { get; }
    public long BytesWritten { get; }
    public long PathCount { get; }
    public long OutlinedGlyphCount { get; }
    public int ImageResourceCount { get; }
    public long NormalizedImagePixels { get; }
    public int? RasterWidth { get; }
    public int? RasterHeight { get; }
    /// <summary>Actual original-source renderer diagnostics for explicit page rasterization.</summary>
    public PdfRenderReport? RasterReport { get; }
    public IReadOnlyList<PdfSvgExportReportEntry> Entries { get; }
    internal PdfSvgExportReport(int page, SvgExportFrame frame, double dpi, long bytes,
        long paths,long glyphs,int images,long imagePixels, PdfSvgExportReportEntry[] entries,
        PdfSvgExportMode mode=PdfSvgExportMode.Vector,int? rasterWidth=null,int? rasterHeight=null,PdfRenderReport? rasterReport=null)
    {
        Mode = mode; SourcePageIndex = page; EffectiveRegion = frame.Region;
        EffectiveRotation = frame.Rotation; Width = frame.Width; Height = frame.Height;
        Dpi = dpi; BytesWritten = bytes; PathCount = paths;OutlinedGlyphCount=glyphs;
        ImageResourceCount=images;NormalizedImagePixels=imagePixels;Entries = Array.AsReadOnly(entries);
        RasterWidth=rasterWidth;RasterHeight=rasterHeight;RasterReport=rasterReport;
    }
}
