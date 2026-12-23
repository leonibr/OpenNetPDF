namespace PdfLibrary;

internal static partial class PdfTrueTypeOutline
{
    // These are metric records, never appended contour/attachment-map points.
    // Vertical records retain their original glyph identity until actually used.
    private struct EffectiveMetrics
    {
        internal PdfRenderPoint Left, Right, Top, Bottom;
        internal ushort Glyph;
        internal int XMin, YMax;
        internal bool Available, VerticalReady, UndefinedSelection;
    }

    private static void InitializeMetrics(OwnedGlyphPoints shape, PdfRenderTrueTypeProgram program,
        ushort glyph, int xMin, int yMax, IPdfRenderBudget budget, PdfRenderSource source, bool chargePoints = true)
    {
        if (program.MetricView is not { } view) return; // Existing01 raw-outline/externally shifted path.
        budget.Check(); budget.Work(12);
        var (advance, bearing) = MetricRecord(program, glyph, view.HmtxOffset, view.HmtxLength,
            view.HorizontalMetricCount, budget, source);
        double left = xMin - bearing;
        if (chargePoints) budget.GlyphPoints(4);
        shape.Metrics = new EffectiveMetrics
        {
            Left = new(left, 0), Right = new(left + advance, 0),
            Glyph = glyph, XMin = xMin, YMax = yMax, Available = true
        };
    }

    private static (int Advance, int Bearing) MetricRecord(PdfRenderTrueTypeProgram program, ushort glyph,
        int offset, int length, int count, IPdfRenderBudget budget, PdfRenderSource source)
    {
        var reader = new GlyphReader(program.Bytes.Span, budget, source);
        reader.Step(8);
        if (count < 1 || count > program.GlyphCount || !reader.Range(offset, length)
            || 4L * count + 2L * (program.GlyphCount - count) > length || glyph >= program.GlyphCount)
            throw reader.Invalid();
        int advanceOffset = 4 * Math.Min(glyph, count - 1);
        int bearingOffset = glyph < count ? 4 * glyph + 2 : 4 * count + 2 * (glyph - count);
        int advance = reader.UInt16(offset + advanceOffset);
        int bearing = unchecked((short)reader.UInt16(offset + bearingOffset));
        return (advance, bearing);
    }

    private static PdfRenderPoint AttachmentPoint(OwnedGlyphPoints shape, int index, PdfRenderTrueTypeProgram program,
        IPdfRenderBudget budget, PdfRenderSource source)
    {
        budget.Check(); budget.Work(4);
        if (index >= 0 && index < shape.PointCount) return new(shape.X[index], shape.Y[index]);
        int role = index - shape.PointCount;
        if (role is < 0 or > 3) throw budget.Unsupported("I47-truetype-program", source);
        if (!shape.Metrics.Available) throw budget.Unsupported("I47-truetype-phantom-attachment", source);
        RequireMetricSelection(shape.Metrics, budget, source);
        if (role == 0) return shape.Metrics.Left;
        if (role == 1) return shape.Metrics.Right;

        // A horizontal font with unused or broken optional vertical tables does
        // not acquire a vertical role merely by drawing or selecting its metrics.
        var initial = program.MetricView!;
        if (initial.LegacyVerticalProfile) throw budget.Unsupported("I47-truetype-vertical-metrics-profile", source);
        if (!shape.Metrics.VerticalReady)
        {
            var view = program.AcquireVerticalMetrics is { } acquire ? acquire() : initial;
            if (!view.VerticalMetricsValidated || view.VerticalOrigin is null || view.LegacyVerticalProfile)
                throw budget.Unsupported("I47-truetype-vertical-metrics-profile", source);
            var metrics = shape.Metrics;
            double top, bottom;
            if (view.VerticalOrigin == PdfRenderVerticalMetricOrigin.Vmtx)
            {
                if (view.VmtxOffset is not { } offset || view.VmtxLength is not { } length || view.VerticalMetricCount is not { } count)
                    throw budget.Unsupported("I47-truetype-program", source);
                var (height, bearing) = MetricRecord(program, metrics.Glyph, offset, length, count, budget, source);
                top = metrics.YMax + bearing; bottom = top - height;
            }
            else
            {
                if (view.VerticalOrigin is not (PdfRenderVerticalMetricOrigin.Os2Typographic or PdfRenderVerticalMetricOrigin.Hhea)
                    || view.VmtxOffset is not null || view.VmtxLength is not null || view.VerticalMetricCount is not null)
                    throw budget.Unsupported("I47-truetype-program", source);
                if ((int)view.DefaultAscender - view.DefaultDescender < 0)
                    throw budget.Unsupported("I47-truetype-vertical-metrics-profile", source);
                top = view.DefaultAscender; bottom = view.DefaultDescender;
            }
            budget.Work(4); metrics.Top = new(0, top); metrics.Bottom = new(0, bottom);
            metrics.VerticalReady = true; shape.Metrics = metrics;
            // Core's lazy acquisition records synthetic fallback once per font.
        }
        return role == 2 ? shape.Metrics.Top : shape.Metrics.Bottom;
    }

    private static void SelectComponentMetrics(OwnedGlyphPoints parent, OwnedGlyphPoints child, Component component,
        IPdfRenderBudget budget)
    {
        if ((component.Flags & 0x200) == 0) return;
        budget.Work(8);
        var metrics = child.Metrics;
        metrics.UndefinedSelection |= component.A <= 0 || component.D <= 0 || component.B != 0 || component.C != 0;
        parent.Metrics = metrics; parent.MetricsSelected = true;
    }

    private static void RequireMetricSelection(EffectiveMetrics metrics, IPdfRenderBudget budget, PdfRenderSource source)
    {
        if (metrics.UndefinedSelection) throw budget.Unsupported("I47-truetype-use-my-metrics-transform", source);
    }

    private static void NormalizePenOrigin(OwnedGlyphPoints points, IPdfRenderBudget budget, PdfRenderSource source)
    {
        // MetricView and removal of Core's01 shift are activated together. Children
        // retain raw design coordinates through every attachment and placement.
        if (!points.Metrics.Available || points.PointCount == 0) return;
        budget.Check(); budget.Work(1); RequireMetricSelection(points.Metrics, budget, source);
        double origin = points.Metrics.Left.X;
        if (!double.IsFinite(origin)) throw budget.Unsupported("I47-truetype-transform", source);
        if (origin == 0) return;
        for (int i = 0; i < points.PointCount; i++)
        {
            budget.Check(); budget.Work(2); double value = points.X[i] - origin;
            if (!double.IsFinite(value)) throw budget.Unsupported("I47-truetype-transform", source);
            points.X[i] = value;
        }
    }
}
