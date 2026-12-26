namespace OpenNetPdf;

// Core admits and expands these facts. Arrays are borrowed, immutable, and
// owned by the guarded source execution, including saved graphics states.
internal enum PdfRenderColorSpaceKind
{
    DeviceGray,DeviceRgb,DeviceCmyk,CalGray,CalRgb,Lab,Indexed,IccBased,Separation,DeviceN,Pattern
}

internal sealed record PdfRenderColorSpace(PdfRenderColorSpaceKind Kind,int Components,
    ReadOnlyMemory<double> Domains,ReadOnlyMemory<double> WhitePoint,
    ReadOnlyMemory<double> BlackPoint,ReadOnlyMemory<double> Gamma,
    ReadOnlyMemory<double> Matrix,ReadOnlyMemory<double> LabRange,
    PdfRenderColorSpace? Base,int HighestIndex,ReadOnlyMemory<byte> Lookup,
    PdfRenderSource Source)
{
    internal IccProfileFacts? IccFacts { get; init; }
    internal PdfRenderSource? Profile { get; init; }
    internal PdfRenderIccProgram? IccProgram { get; init; }
    internal PdfRenderFunctionProgram? Tint { get; init; }
    internal uint NoneColorants { get; init; }
    internal bool AllColorant { get; init; }
    internal long Identity { get; init; }
}

internal readonly record struct PdfRenderColorSelection(PdfRenderColorSpace Space,
    ReadOnlyMemory<double> Components,PdfRenderSource Source)
{
    internal PdfRenderShadingPaint? Shading { get; init; }
    internal PdfRenderTilingProgram? Tiling { get; init; }
}

internal enum PdfRenderColorNotice
{
    DeviceGrayAssumption,DeviceRgbAssumption,CalibratedIntentRelativeMapping,OutputGamutClipping,
    IccIntentTagFallback,IccModelIntentMapping,AlternateSpotColor,AllColorantsScreenGray,IccLut8XyzCompatibility
}
