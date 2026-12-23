namespace PdfLibrary;

// Angle is SVG degrees.
internal readonly record struct SvgTextPathLocation(double X,double Y,double Angle,bool Present);

// One bounded source path. Its measured native cubics are shared by glyph
// placement; discontinuous subpaths retain their own tangents and distances.
internal sealed partial class SvgTextPathMeasure
{
    internal const double PositionTolerance=.001;
    internal static partial SvgTextPathMeasure Build(IReadOnlyList<SvgNativeCommand> geometry,
        SvgImportBudget budget,double scaleBound=1);
    internal partial SvgTextPathLocation Locate(double distance,SvgImportBudget budget);
    internal partial double TotalLength {get;}
    // Actual vector band between two offsets from the measured path. Distances
    // are physical arc units; subpath gaps must remain separate silhouettes.
    internal partial void AppendDecoration(double start,double end,double firstOffset,double secondOffset,
        SvgImportBudget budget,List<SvgNativeCommand> commands);
}
