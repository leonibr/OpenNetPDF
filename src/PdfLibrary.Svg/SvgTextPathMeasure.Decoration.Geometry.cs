namespace PdfLibrary;

internal sealed partial class SvgTextPathMeasure
{
    private readonly record struct DecorationVector(Bound X, Bound Y, bool Zero = false);

    private static DecorationVector DecorationEdge(Point from, Point to, SvgImportBudget budget)
        => Same(from, to) ? new(Bound.Exact(0), Bound.Exact(0), true)
            : new(Subtract(to.X, from.X, budget), Subtract(to.Y, from.Y, budget));

    private static bool DecorationNormal(DecorationVector edge, SvgImportBudget budget, out DecorationVector normal)
    {
        budget.Work(96); normal = default;
        if (edge.Zero) return false;
        var x = Absolute(edge.X); var y = Absolute(edge.Y);
        var square = Add(Multiply(x, x, budget), Multiply(y, y, budget), budget);
        double low = Math.Max(0, Down(Math.Sqrt(Math.Max(0, square.Low)), budget));
        double high = Up(Math.Sqrt(Math.Max(0, square.High)), budget);
        if (low <= 0) return false;
        Bound reciprocal = new(Down(1 / high, budget), Up(1 / low, budget));
        // SVG positive normal is the rotated tangent (-dy,dx).
        normal = new(Multiply(new(-edge.Y.High, -edge.Y.Low), reciprocal, budget), Multiply(edge.X, reciprocal, budget));
        return true;
    }

    private static bool DecorationCone(Cubic curve, bool line, SvgImportBudget budget,
        out DecorationVector firstNormal, out DecorationVector lastNormal, out double variation)
    {
        budget.Work(512); firstNormal = lastNormal = default; variation = 0;
        var first = line ? DecorationEdge(curve.A, curve.D, budget) : DecorationEdge(curve.A, curve.B, budget);
        var middle = line ? first : DecorationEdge(curve.B, curve.C, budget);
        var last = line ? first : DecorationEdge(curve.C, curve.D, budget);
        var reference = !first.Zero ? first : !middle.Zero ? middle : last;
        var end = !last.Zero ? last : !middle.Zero ? middle : first;
        // The derivative is a nonnegative Bernstein combination of control
        // edges. Exact zero edges can be factored away, including zero endpoint
        // speed, without discarding original contour points. Positive dot
        // products certify a nonvanishing direction cone; cross/dot bounds its
        // angle. For |theta|<pi/2, unit-normal distance <=tan(|theta|).
        if (!DecorationNormal(reference, budget, out firstNormal)
            || !DecorationNormal(end, budget, out lastNormal)) return false;
        double maximum = 0;
        if (!Contains(first) || !Contains(middle) || !Contains(last)) return false;
        variation = maximum; return true;

        bool Contains(DecorationVector edge)
        {
            if (edge.Zero) return true;
            Bound dot = Add(Multiply(reference.X, edge.X, budget), Multiply(reference.Y, edge.Y, budget), budget);
            if (dot.Low <= 0) return false;
            Bound cross = Subtract(Multiply(reference.X, edge.Y, budget), Multiply(reference.Y, edge.X, budget), budget);
            maximum = Math.Max(maximum, Up(Absolute(cross).High / dot.Low, budget));
            return true;
        }
    }

    private static double DecorationFlatness(Cubic curve, SvgImportBudget budget)
    {
        budget.Work(256);
        Bound third = new(Down(1d / 3, budget), Up(1d / 3, budget));
        Bound twoThirds = new(Down(2d / 3, budget), Up(2d / 3, budget));
        return Math.Max(ControlError(curve.B, twoThirds, third), ControlError(curve.C, third, twoThirds));
        double ControlError(Point control, Bound a, Bound d)
        {
            Bound x = Add(Multiply(curve.A.X, a, budget), Multiply(curve.D.X, d, budget), budget);
            Bound y = Add(Multiply(curve.A.Y, a, budget), Multiply(curve.D.Y, d, budget), budget);
            return Up(Absolute(Subtract(control.X, x, budget)).High + Absolute(Subtract(control.Y, y, budget)).High, budget);
        }
    }
}
