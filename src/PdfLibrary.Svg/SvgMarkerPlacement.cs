namespace PdfLibrary;

internal enum SvgMarkerKind { Start,Mid,End }
internal readonly record struct SvgMarkerPlacement(SvgMarkerKind Kind,double X,double Y,double Angle);
