namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    // Reuse the published layout's original admission diagnostics, rather than
    // re-admitting an indivisible mapping with guessed/default layout tolerances.
    // All numeric kernels below are also used by the original line analysis.
    internal static (bool Trustworthy, double Height, PdfTextPoint Baseline, double AngleDegrees)
        MeasureTableFragment(PdfTextLayout layout, PdfTextLayoutFragment fragment,
            Action<long> work, Action checkpoint)
    {
        checkpoint(); work(8);
        if ((uint)layout.Stage > (uint)PdfTextLayoutStage.ReadingOrder
            || (uint)layout.CoordinateSpace > (uint)PdfTextLayoutCoordinateSpace.DisplaySpace) throw InvalidSource();
        if ((uint)layout.Stage < (uint)PdfTextLayoutStage.Lines)
            throw new PdfException("UnsupportedFeature", "AnalyzeTables", featureId: "PDF-031");
        if ((uint)fragment.Index >= (uint)layout.Fragments.Count
            || !ReferenceEquals(layout.Fragments[fragment.Index], fragment)
            || fragment.GlyphIndices.Count != fragment.MetricQuads.Count) throw InvalidSource();
        if (fragment.Bounds is null || fragment.GlyphIndices.Count == 0) return default;
        for (int i = 0; i < layout.Issues.Count; i++)
        {
            work(2); if ((i & 127) == 0) checkpoint();
            var issue = layout.Issues[i];
            if (issue.Kind is not (PdfTextLayoutIssueKind.MissingGeometry
                or PdfTextLayoutIssueKind.DegenerateGeometry or PdfTextLayoutIssueKind.MixedOrientation)) continue;
            for (int j = 0; j < issue.FragmentIndices.Count; j++)
            {
                work(2); if ((j & 127) == 0) checkpoint();
                if (issue.FragmentIndices[j] == fragment.Index) return default;
            }
        }
        checkpoint();
        try
        {
            if (layout.CoordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace && layout.PageInfo is null)
                throw InvalidSource();
            Coordinates coordinates;
            try { coordinates = new Coordinates(layout, work); }
            catch (ArgumentException) { throw InvalidSource(); }
            bool located = false;
            double maximumHeight = 0, firstAngle = 0;
            PdfTextPoint firstBaseline = default;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < fragment.MetricQuads.Count; i++)
                {
                    checkpoint(); work(12);
                    int glyphIndex = fragment.GlyphIndices[i];
                    if ((uint)glyphIndex >= (uint)layout.Source.Glyphs.Count) throw InvalidSource();
                    var glyph = layout.Source.Glyphs[glyphIndex];
                    var quad = fragment.MetricQuads[i]; // Already in the layout coordinate space.
                    var vector = pass == 0
                        ? new PdfTextPoint(Derived(quad.BottomRight.X - quad.BottomLeft.X),
                            Derived(quad.BottomRight.Y - quad.BottomLeft.Y))
                        : coordinates.Vector(glyph.Advance, work);
                    if (!Axis(vector, work, out double x, out double y, out double angle)) continue;
                    double height = ProjectedHeight(quad, x, y, work);
                    if (height <= 0) continue;
                    if (!located)
                    {
                        firstBaseline = coordinates.Point(glyph.Baseline, work);
                        firstAngle = angle; located = true;
                    }
                    maximumHeight = Math.Max(maximumHeight, height);
                }
                if (located) break;
            }
            checkpoint();
            return (located, maximumHeight, firstBaseline, firstAngle);
        }
        catch (PdfException error) when (error.Operation != "AnalyzeTables")
        { throw error.InRecoveryOperation("AnalyzeTables"); }
    }
}
