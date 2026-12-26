namespace OpenNetPdf;

// Numeric, typed importer facts. The optional package supplies no PDF source or
// executable calculator text. Core snapshots everything before publication.
internal readonly record struct SvgNativeStop(decimal Offset,decimal R,decimal G,decimal B,decimal Alpha);
internal enum SvgNativeSpread { Pad,Repeat,Reflect }
internal abstract record SvgNativePaintSource;
internal sealed record SvgNativeGradientSource(bool Radial,ReadOnlyMemory<decimal> Coordinates,
    ReadOnlyMemory<decimal> Matrix,ReadOnlyMemory<decimal> LocalMatrix,ReadOnlyMemory<decimal> Bounds,
    decimal DomainStart,decimal DomainEnd,SvgNativeSpread Spread,bool LinearRgb,ReadOnlyMemory<SvgNativeStop> Stops,
    bool RequiresAnalyticRadial=false):SvgNativePaintSource;
internal sealed record SvgNativePatternSource(ReadOnlyMemory<decimal> Bounds,ReadOnlyMemory<decimal> Matrix,
    decimal XStep,decimal YStep,IReadOnlyList<SvgNativeCommand> Commands):SvgNativePaintSource;
internal sealed record SvgNativeMaskSource(ReadOnlyMemory<decimal> Bounds,IReadOnlyList<SvgNativeCommand> Commands,bool Luminosity,bool SvgLuminance=false,bool LinearRgb=false);
