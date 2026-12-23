namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    [Flags]
    private enum WordIssueFlags
    {
        None = 0, Mixed = 1, Overlap = 2, Gap = 4, Cjk = 8, Bidi = 16,
        Indivisible = 32, ExistingIndivisible = 64
    }

    private struct WordIssueSeed
    {
        internal WordIssueFlags Flags;
        internal int GapPartner, BidiPartner;
    }

    private struct FragmentMetric
    {
        internal double X, Y, AxisX, AxisY, Angle, Height;
        internal bool Located, Mixed;
    }

    private struct BaselineCandidate
    {
        internal int Anchor, Epoch, StrongFragment;
        internal byte StrongDirections, FirstDirection;
    }

    // Shared private classification for Words and the subsequent Lines stage:
    // stable first-fragment anchors, explicit hard-separator epochs, no centroid.
    private static void BuildBaselineCandidates(PdfPageText source,
        PdfTextLayoutFragment[] fragments, Settings settings, Coordinates coordinates,
        LayoutBudget budget, WordIssueSeed[] issues, out FragmentMetric[] metrics,
        out int[] assignments, out BaselineCandidate[] candidates, out int candidateCount)
    {
        metrics = budget.Allocate<FragmentMetric>(fragments.Length, 56);
        assignments = budget.Allocate<int>(fragments.Length, 4);
        candidates = budget.Allocate<BaselineCandidate>(fragments.Length, 16);
        candidateCount = 0; var epoch = 0;
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(8);
            var metric = MeasureFragment(source, fragments[i], settings, coordinates, budget);
            metrics[i] = metric;
            if (metric.Mixed) issues[i].Flags |= WordIssueFlags.Mixed;
            var chosen = -1; var qualifying = 0;
            var bestDistance = 0d; var bestAngle = 0d;
            if (metric.Located && !metric.Mixed)
            {
                for (var c = 0; c < candidateCount; c++)
                {
                    budget.Work(4);
                    if (candidates[c].Epoch != epoch) continue;
                    var anchor = metrics[candidates[c].Anchor];
                    if (!anchor.Located || anchor.Mixed) continue;
                    if (!Eligible(anchor, metric, settings, budget, out var distance, out var angle)) continue;
                    qualifying++;
                    budget.Work(6);
                    if (chosen < 0 || distance < bestDistance
                        || distance == bestDistance && angle < bestAngle)
                    {
                        chosen = c; bestDistance = distance; bestAngle = angle;
                    }
                }
            }
            if (qualifying > 1) issues[i].Flags |= WordIssueFlags.Overlap;
            if (chosen < 0)
            {
                if (candidateCount >= settings.MaxLines) throw budget.Limit("MaxLines");
                chosen = candidateCount++;
                candidates[chosen] = new() { Anchor = i, Epoch = epoch, StrongFragment = -1 };
            }
            assignments[i] = chosen;
            var span = fragments[i].SourceSpan;
            for (var p = span.Utf16Start; p < span.Utf16Start + span.Utf16Length;)
            {
                var scalar = ReadScalar(source.Text, ref p, budget);
                if (ParagraphBidi.HardSeparator(scalar)) { budget.Work(1); epoch++; }
                var bidi = ParagraphUnicode.BidiClass(scalar, budget.Work);
                var strong = bidi == ParagraphBidiClass.L ? (byte)1
                    : bidi is ParagraphBidiClass.R or ParagraphBidiClass.AL ? (byte)2 : (byte)0;
                if (strong == 0) continue;
                budget.Work(5);
                ref var line = ref candidates[chosen];
                if (line.StrongDirections == 0) { line.StrongFragment = i; line.FirstDirection = strong; }
                if (line.StrongDirections != 0 && (line.StrongDirections & strong) == 0)
                {
                    issues[i].Flags |= WordIssueFlags.Bidi; issues[i].BidiPartner = line.StrongFragment;
                }
                line.StrongDirections |= strong;
            }
        }
    }

    private static FragmentMetric MeasureFragment(PdfPageText source, PdfTextLayoutFragment fragment,
        Settings settings, Coordinates coordinates, LayoutBudget budget)
    {
        var result = new FragmentMetric(); var degenerate = false;
        // Prefer real nondegenerate bottom edges over advance vectors for the
        // entire fragment. No per-character interpolation of ActualText geometry.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < fragment.MetricQuads.Count; i++)
            {
                budget.Work(12); var quad = fragment.MetricQuads[i];
                var extent = new Extents(); extent.Add(quad, budget);
                if (extent.Degenerate) { degenerate = true; continue; }
                var glyph = source.Glyphs[fragment.GlyphIndices[i]];
                var vector = pass == 0
                    ? new PdfTextPoint(Derived(quad.BottomRight.X - quad.BottomLeft.X),
                        Derived(quad.BottomRight.Y - quad.BottomLeft.Y))
                    : coordinates.Vector(glyph.Advance, budget);
                if (!Axis(vector, budget, out var x, out var y, out var angle)) continue;
                var height = ProjectedHeight(quad, x, y, budget);
                if (height <= 0) continue;
                var baseline = coordinates.Point(glyph.Baseline, budget);
                var item = new FragmentMetric { X = baseline.X, Y = baseline.Y,
                    AxisX = x, AxisY = y, Angle = angle, Height = height, Located = true };
                if (!result.Located) result = item;
                else
                {
                    if (!Eligible(result, item, settings, budget, out _, out _)) result.Mixed = true;
                    result.Height = Math.Max(result.Height, height);
                }
            }
            if (result.Located) break;
        }
        // A fragment carrying degenerate metrics remains explicit, but cannot
        // prove a word gap or serve as a located line anchor.
        if (degenerate) result.Located = false;
        return result;
    }

    private static bool Axis(PdfTextPoint vector, LayoutBudget budget,
        out double x, out double y, out double angle)
        => Axis(vector, budget.WorkCallback, out x, out y, out angle);

    private static bool Axis(PdfTextPoint vector, Action<long> work,
        out double x, out double y, out double angle)
    {
        work(24); var scale = Math.Max(Math.Abs(vector.X), Math.Abs(vector.Y));
        if (scale == 0) { x = y = angle = 0; return false; }
        x = NumericRatio(vector.X, scale); y = NumericRatio(vector.Y, scale);
        var length = Math.Sqrt(x * x + y * y);
        x = NumericRatio(x, length); y = NumericRatio(y, length);
        if (y < 0 || y == 0 && x < 0) { x = -x; y = -y; }
        angle = Derived(Math.Atan2(y, x) * (180 / Math.PI));
        if (angle == 180) angle = 0;
        return true;
    }

    private static bool Eligible(FragmentMetric anchor, FragmentMetric value, Settings settings,
        LayoutBudget budget, out double normalizedDistance, out double angle)
    {
        budget.Work(24);
        angle = Math.Abs(anchor.Angle - value.Angle); angle = Math.Min(angle, 180 - angle);
        var dx = Derived(value.X - anchor.X); var dy = Derived(value.Y - anchor.Y);
        var distance = Math.Abs(Derived(Derived(-anchor.AxisY * dx) + Derived(anchor.AxisX * dy)));
        normalizedDistance = NumericRatio(distance, Math.Max(anchor.Height, value.Height));
        return angle <= settings.Angle && normalizedDistance <= settings.BaselineDistance;
    }

    private static double NumericRatio(double numerator, double denominator)
    {
        var value = Derived(numerator / denominator);
        if (numerator != 0 && value == 0) throw Unsupported();
        return value;
    }

    private static double ProjectedHeight(PdfTextQuad quad, double axisX, double axisY, LayoutBudget budget)
        => ProjectedHeight(quad, axisX, axisY, budget.WorkCallback);

    private static double ProjectedHeight(PdfTextQuad quad, double axisX, double axisY, Action<long> work)
    {
        ProjectQuad(quad, quad.BottomLeft, -axisY, axisX, work, out var min, out var max);
        return Derived(max - min);
    }

    private static void ProjectQuad(PdfTextQuad quad, PdfTextPoint origin, double x, double y,
        LayoutBudget budget, out double min, out double max)
        => ProjectQuad(quad, origin, x, y, budget.WorkCallback, out min, out max);

    private static void ProjectQuad(PdfTextQuad quad, PdfTextPoint origin, double x, double y,
        Action<long> work, out double min, out double max)
    {
        work(32);
        min = max = Project(quad.BottomLeft, origin, x, y);
        var p = Project(quad.BottomRight, origin, x, y); min = Math.Min(min, p); max = Math.Max(max, p);
        p = Project(quad.TopRight, origin, x, y); min = Math.Min(min, p); max = Math.Max(max, p);
        p = Project(quad.TopLeft, origin, x, y); min = Math.Min(min, p); max = Math.Max(max, p);
    }

    private static double Project(PdfTextPoint point, PdfTextPoint origin, double x, double y)
        => Derived(Derived(Derived(point.X - origin.X) * x)
            + Derived(Derived(point.Y - origin.Y) * y));

    private static bool HasWordGap(PdfTextLayoutFragment left, PdfTextLayoutFragment right,
        FragmentMetric leftMetric, FragmentMetric rightMetric, Settings settings, LayoutBudget budget)
    {
        if (!leftMetric.Located || !rightMetric.Located || leftMetric.Mixed || rightMetric.Mixed) return false;
        var origin = new PdfTextPoint(leftMetric.X, leftMetric.Y);
        FragmentInterval(left, origin, leftMetric.AxisX, leftMetric.AxisY, budget, out var leftMin, out var leftMax);
        FragmentInterval(right, origin, leftMetric.AxisX, leftMetric.AxisY, budget, out var rightMin, out var rightMax);
        budget.Work(12);
        var gap = rightMin > leftMax ? Derived(rightMin - leftMax)
            : leftMin > rightMax ? Derived(leftMin - rightMax) : 0;
        return gap > 0 && NumericRatio(gap, Math.Max(leftMetric.Height, rightMetric.Height)) > settings.WordGap;
    }

    private static void FragmentInterval(PdfTextLayoutFragment fragment, PdfTextPoint origin,
        double axisX, double axisY, LayoutBudget budget, out double min, out double max)
    {
        min = max = 0;
        for (var i = 0; i < fragment.MetricQuads.Count; i++)
        {
            ProjectQuad(fragment.MetricQuads[i], origin, axisX, axisY, budget, out var a, out var b);
            budget.Work(3);
            if (i == 0) { min = a; max = b; }
            else { min = Math.Min(min, a); max = Math.Max(max, b); }
        }
    }

    private static int ReadScalar(string text, ref int offset, LayoutBudget budget)
    {
        budget.Work(4); var value = text[offset++];
        return char.IsHighSurrogate(value) ? char.ConvertToUtf32(value, text[offset++]) : value;
    }
}
