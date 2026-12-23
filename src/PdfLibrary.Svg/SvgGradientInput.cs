namespace PdfLibrary;

// All inherited source attributes and computed stop styles are resolved by the
// XML owner before numeric gradient geometry is lowered by the bounded helper.
internal readonly record struct SvgColorStop(decimal Offset,decimal R,decimal G,decimal B,decimal Alpha);
internal sealed record SvgGradientInput(bool Radial,Dictionary<string,string> Attributes,SvgColorStop[] Stops);
internal enum SvgGradientSpread { Pad,Repeat,Reflect }
internal sealed record SvgGradientPlan(bool Radial,decimal[] Coordinates,decimal[] Matrix,
    decimal DomainEnd,SvgGradientSpread Spread,bool LinearRgb,SvgColorStop[] Stops,SvgRect PaintBounds,
    decimal DomainStart=0,bool Empty=false,SvgColorStop? Solid=null,bool RequiresAnalyticRadial=false);
