namespace OpenNetPdf;

public enum PdfRenderPageBox { Crop=0,Media=1,Bleed=2,Trim=3,Art=4 }
public readonly record struct PdfRgba32(byte R,byte G,byte B,byte A);
public enum PdfRenderedPixelFormat { Rgba32StraightSrgb }
public enum PdfRenderAppearanceMode { IncludeVisible=0,ContentOnly=1 }
public sealed record PdfRenderFontBinding(PdfAsset SourceFont,ReadOnlyMemory<byte> Program);

public sealed class PdfRenderOptions
{
    public double Dpi { get; init; }=96;
    public PdfRenderPageBox PageBox { get; init; }=PdfRenderPageBox.Crop;
    public PdfPageBox? Region { get; init; }
    public int AdditionalRotation { get; init; }
    public PdfRgba32 Background { get; init; }=new(255,255,255,255);
    public IReadOnlyList<PdfRenderFontBinding> FontBindings { get; init; }=[];
    /// <summary>Null uses default Initial/View. An explicit state must belong to this document and use View.</summary>
    public PdfOptionalContentState? OptionalContentState {get;init;}
    /// <summary>Include eligible normal appearances, or explicitly exclude them with report entries.</summary>
    public PdfRenderAppearanceMode AppearanceMode {get;init;}=PdfRenderAppearanceMode.IncludeVisible;
    public PdfRenderLimits Limits { get; init; }=new();
}

public sealed class PdfRenderLimits
{
    public int MaxWidth { get; init; }=16384;
    public int MaxHeight { get; init; }=16384;
    public long MaxPixels { get; init; }=16777216;
    public long MaxOutputBytes { get; init; }=67108864;
    public long MaxAccountedStorageBytes { get; init; }=268435456;
    public long MaxDecodedBytes { get; init; }=268435456;
    public long MaxWork { get; init; }=100000000;
    public long MaxCommands { get; init; }=1000000;
    public long MaxPathSegments { get; init; }=1000000;
    public long MaxGlyphs { get; init; }=100000;
    public long MaxGlyphPoints { get; init; }=1000000;
    public int MaxResourceDepth { get; init; }=64;
    public int MaxGroupDepth { get; init; }=32;
    public long MaxResourceInvocations { get; init; }=100000;
    public long MaxFunctionEvaluations { get; init; }=1000000;
    public int MaxDiagnostics { get; init; }=1024;
    public long MaxFontProgramBytes { get; init; }=67108864;
    public TimeSpan Deadline { get; init; }=TimeSpan.FromSeconds(30);
}

public enum PdfRenderReason
{
    DeviceRgbAssumption,DeviceGrayAssumption,UnhintedText,ExplicitFontSubstitution,
    AlternateSpotColor,OutputGamutClipping,RequestedAppearanceExclusion,SyntheticVerticalPhantoms,CalibratedIntentRelativeMapping,
    IccIntentTagFallback,IccModelIntentMapping,AllColorantsScreenGray,IccLut8XyzCompatibility
}
public sealed class PdfRenderReportEntry
{
    public PdfRenderReason Reason { get; }
    public string FeatureId { get; }
    public long? SourceObjectNumber { get; }
    public long? SourceOffset { get; }
    public IReadOnlyList<int> OccurrencePath { get; }
    public long OccurrenceCount { get; }
    internal PdfRenderReportEntry(PdfRenderReason reason,PdfRenderSource source,long count)
    {Reason=reason;FeatureId="PDF-040";SourceObjectNumber=source.ObjectNumber;SourceOffset=source.Offset;OccurrencePath=Array.AsReadOnly(Array.Empty<int>());OccurrenceCount=count;}
}
public sealed class PdfRenderReport
{
    public IReadOnlyList<PdfRenderReportEntry> Entries { get; }
    internal PdfRenderReport(PdfRenderReportEntry[] owned)=>Entries=Array.AsReadOnly(owned);
}
