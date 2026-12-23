namespace PdfLibrary;

internal sealed partial class SvgTextPathMeasure
{
    private readonly record struct DecorationFrame(Cubic Curve, bool Line, int Depth,
        double StartLow, double StartHigh, double EndLow, double EndHigh);
    private readonly record struct DecorationPair(decimal X, decimal Y, decimal OtherX, decimal OtherY);

    internal partial void AppendDecoration(double start, double end, double firstOffset, double secondOffset,
        SvgImportBudget budget, List<SvgNativeCommand> commands)
    {
        budget.Work(16);
        if (!double.IsFinite(start) || !double.IsFinite(end) || !double.IsFinite(firstOffset)
            || !double.IsFinite(secondOffset) || start < 0 || end < start || end > totalLength)
            throw budget.Malformed("SvgTextPathDecoration");
        if (start == end || firstOffset == secondOffset || pieces.Count == 0) return;
        double offset = Math.Max(Math.Abs(firstOffset), Math.Abs(secondOffset));
        // Neither endpoint may choose a source subpath by an uncertain length.
        foreach (var gap in gaps)
        {
            budget.Work(4);
            if (gap.Low != gap.High && (start >= gap.Low && start <= gap.High || end >= gap.Low && end <= gap.High))
                throw budget.Limit("MaxTextPathPrecision");
        }

        budget.Reserve(16448);
        List<DecorationPair>? contour = null;
        try
        {
            budget.Work(66); var stack = new DecorationFrame[33]; contour = new();
            long identity = long.MinValue; int gapIndex = 0;
            foreach (var piece in pieces)
            {
                budget.Work(16);
                // Build retains every explicit Move, even at a coincident point.
                while (gapIndex < gaps.Count && gaps[gapIndex].High <= piece.StartHigh
                    && gaps[gapIndex].Low <= piece.StartLow)
                {
                    budget.Work(2); Flush(); gapIndex++;
                }
                if (piece.EndHigh <= start || piece.StartLow >= end) continue;
                int count = 0;
                stack[count++] = new(piece.Curve, piece.Line, 0,
                    piece.StartLow, piece.StartHigh, piece.EndLow, piece.EndHigh);
                while (count != 0)
                {
                    budget.Work(16); var frame = stack[--count]; stack[count] = default;
                    if (frame.EndHigh <= start || frame.StartLow >= end) continue;
                    double cutError = Math.Max(Math.Max(0, start - frame.StartLow), Math.Max(0, frame.EndHigh - end));
                    bool hasCone = DecorationCone(frame.Curve, frame.Line, budget,
                        out var firstNormal, out var lastNormal, out double variation);
                    double flatness = frame.Line ? 0 : DecorationFlatness(frame.Curve, budget);
                    // C(t) minus its endpoint interpolant is a cubic whose two
                    // interior controls are bounded by flatness. Both the true
                    // normal and the interpolated endpoint normals lie within
                    // variation of the same direction: offset error <=2|d|v.
                    // Cut extension, endpoint encoding and joins have separate
                    // smaller allowances, leaving margin below tolerance.
                    double error = hasCone ? Up(flatness + Up(2 * offset * variation, budget), budget) : double.PositiveInfinity;
                    if (hasCone && cutError <= tolerance / 16 && error <= tolerance / 4)
                    {
                        var a = DecorationPoint(frame.Curve.A, firstNormal, firstOffset, secondOffset, budget);
                        var z = DecorationPoint(frame.Curve.D, lastNormal, firstOffset, secondOffset, budget);
                        if (contour.Count == 0)
                        { Grow(contour, 80, budget); contour.Add(a); }
                        else if (!DecorationJoin(contour[^1], a, budget))
                            throw budget.Limit("MaxTextPathPrecision");
                        Grow(contour, 80, budget); contour.Add(z);
                    }
                    else
                    {
                        if (frame.Depth == 32)
                            throw budget.Limit(hasCone ? "MaxTextPathSubdivisionDepth" : "MaxTextPathPrecision");
                        Split(frame.Curve, ref identity, budget, out var left, out var right);
                        var length = Length(left, frame.Line, budget);
                        double low = SumDown(frame.StartLow, length.Low, budget);
                        double high = SumUp(frame.StartHigh, length.High, budget);
                        stack[count++] = new(right, frame.Line, frame.Depth + 1, low, high, frame.EndLow, frame.EndHigh);
                        stack[count++] = new(left, frame.Line, frame.Depth + 1, frame.StartLow, frame.StartHigh, low, high);
                    }
                }
            }
            Flush();

            void Flush()
            {
                if (contour!.Count < 2) { contour.Clear(); return; }
                // One silhouette, not independent overlapping strips: the opposite
                // boundary is traversed backwards and capped only at subpath ends.
                budget.Add(commands, new(SvgNativeVerb.Move, contour[0].X, contour[0].Y));
                for (int i = 1; i < contour.Count; i++)
                { budget.Work(1); budget.Add(commands, new(SvgNativeVerb.Line, contour[i].X, contour[i].Y)); }
                for (int i = contour.Count - 1; i >= 0; i--)
                { budget.Work(1); budget.Add(commands, new(SvgNativeVerb.Line, contour[i].OtherX, contour[i].OtherY)); }
                budget.Add(commands, new(SvgNativeVerb.Close)); contour.Clear();
            }
        }
        finally
        {
            int capacity = contour?.Capacity ?? 0; contour?.Clear(); contour = null;
            if (capacity != 0) budget.Release(64L + 80L * capacity);
            budget.Release(16448);
        }
    }

    private DecorationPair DecorationPoint(Point point, DecorationVector normal, double first,
        double second, SvgImportBudget budget)
    {
        budget.Work(128);
        var a = At(first); var z = At(second); return new(a.X, a.Y, z.X, z.Y);
        (decimal X, decimal Y) At(double distance)
        {
            Bound x = Add(point.X, Multiply(normal.X, Bound.Exact(distance), budget), budget);
            Bound y = Add(point.Y, Multiply(normal.Y, Bound.Exact(distance), budget), budget);
            decimal px = budget.Number(x.Center), py = budget.Number(y.Center);
            // Include the native six-decimal command encoding in the certificate.
            Bound dx = Absolute(Subtract(x, DecorationDecimal(px, budget), budget));
            Bound dy = Absolute(Subtract(y, DecorationDecimal(py, budget), budget));
            if (Up(dx.High + dy.High, budget) > tolerance / 16) throw budget.Limit("MaxTextPathPrecision");
            return (px, py);
        }
    }

    private bool DecorationJoin(DecorationPair a, DecorationPair z, SvgImportBudget budget)
    {
        budget.Work(96);
        return Gap(a.X, a.Y, z.X, z.Y) <= tolerance / 16
            && Gap(a.OtherX, a.OtherY, z.OtherX, z.OtherY) <= tolerance / 16;
        double Gap(decimal x, decimal y, decimal dx, decimal dy)
            => Up(Absolute(Subtract(DecorationDecimal(x, budget), DecorationDecimal(dx, budget), budget)).High
                + Absolute(Subtract(DecorationDecimal(y, budget), DecorationDecimal(dy, budget), budget)).High, budget);
    }

    private static Bound DecorationDecimal(decimal value, SvgImportBudget budget)
    {
        double number = (double)value;
        return value == decimal.Truncate(value) ? Bound.Exact(number) : new(Down(number, budget), Up(number, budget));
    }
}
