namespace PdfLibrary;

// A control hull encloses the complete Bezier, regardless of its extrema.
// Interval arithmetic includes every binary64 transform/expansion rounding step.
// No source points, decoded programs or borrowed operand arrays are retained.
internal sealed class RedactionPathGeometry : IDisposable
{
    private readonly RedactionBudget budget;
    private readonly record struct Interval(double Low, double High);
    private readonly record struct Point(Interval X, Interval Y);
    private readonly record struct Style(double Width, int Cap, int Join, double Miter);
    private sealed record Saved(Style Style, Saved? Previous);
    private Style style = new(1, 0, 0, 10);
    private Saved? saved;
    private int depth;
    private long segments;
    private bool disposed, hasCurrent, hasHull;
    private Point current, start;
    private double left, bottom, right, top;

    internal RedactionPathGeometry(RedactionBudget budget)
    {
        this.budget = budget;
        budget.Reserve(512); // fixed state, including prepaid cleanup
    }

    internal void Observe(PdfRedactionOperator command)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Work(128);
        var n = command.Numbers;
        switch (command.Operator)
        {
            case "q":
                if (depth >= budget.Limits.MaxDepth) throw budget.Limit("MaxDepth");
                budget.Reserve(96);
                try { saved = new(style, saved); depth++; }
                catch { budget.Release(96); throw; }
                break;
            case "Q":
                if (saved is null) throw Geometry();
                style = saved.Style; saved = saved.Previous; depth--; budget.Release(96);
                break;
            case "w":
                Need(n, 1); if (n[0] < 0) throw Geometry(); style = style with { Width = n[0] }; break;
            case "J":
                Need(n, 1); if (n[0] is not (0 or 1 or 2)) throw Geometry();
                style = style with { Cap = (int)n[0] }; break;
            case "j":
                Need(n, 1); if (n[0] is not (0 or 1 or 2)) throw Geometry();
                style = style with { Join = (int)n[0] }; break;
            case "M":
                Need(n, 1); if (n[0] < 1) throw Geometry(); style = style with { Miter = n[0] }; break;
            case "m":
                Need(n, 2); Segment(); current = start = Transform(n[0], n[1], command.Matrix);
                hasCurrent = true; break;
            case "l":
                Need(n, 2); RequireCurrent(); Segment(); Include(current);
                current = Transform(n[0], n[1], command.Matrix); Include(current); break;
            case "c":
                Need(n, 6); RequireCurrent(); Segment(); Include(current);
                Include(Transform(n[0], n[1], command.Matrix)); Include(Transform(n[2], n[3], command.Matrix));
                current = Transform(n[4], n[5], command.Matrix); Include(current); break;
            case "v":
                Need(n, 4); RequireCurrent(); Segment(); Include(current);
                // First control is the already transformed current point.
                Include(Transform(n[0], n[1], command.Matrix));
                current = Transform(n[2], n[3], command.Matrix); Include(current); break;
            case "y":
                Need(n, 4); RequireCurrent(); Segment(); Include(current);
                Include(Transform(n[0], n[1], command.Matrix));
                current = Transform(n[2], n[3], command.Matrix); Include(current); break;
            case "re":
                Need(n, 4); Segment(4); Validate(command.Matrix);
                var x = Scalar(n[0]); var y = Scalar(n[1]);
                var x2 = Add(x, Scalar(n[2])); var y2 = Add(y, Scalar(n[3]));
                start = current = Transform(x, y, command.Matrix);
                Include(start); Include(Transform(x2, y, command.Matrix));
                Include(Transform(x2, y2, command.Matrix)); Include(Transform(x, y2, command.Matrix));
                hasCurrent = true; break;
            case "h":
                RequireCurrent(); Segment(); Include(current); Include(start); current = start; break;
            // Paint/clip/reset ownership belongs to the operation. Dashes may
            // conservatively select the whole undashed stroke envelope.
        }
    }

    internal PdfPageBox? Bounds(bool stroke, PdfRenderMatrix paintMatrix)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Work(128);
        if (!hasHull)
        {
            // A moveto-only round/square cap can still be interpreted as a
            // degenerate stroke. Include its location conservatively.
            if (!stroke || !hasCurrent) return null;
            Include(current);
        }
        double dx = 0, dy = 0;
        if (stroke)
        {
            if (style.Width == 0) throw Geometry(); // device hairline has no user-space radius
            Validate(paintMatrix);
            var radius = Multiply(Scalar(style.Width), Scalar(0.5));
            // A square cap fits within twice the radius. Miter joins fit
            // within MiterLimit radii (this factor also bounds bevel/round).
            double factor = Math.Max(2, style.Join == 0 ? style.Miter : 1);
            radius = Multiply(radius, Scalar(factor));
            dx = Multiply(radius, Add(Scalar(Math.Abs(paintMatrix.A)), Scalar(Math.Abs(paintMatrix.C)))).High;
            dy = Multiply(radius, Add(Scalar(Math.Abs(paintMatrix.B)), Scalar(Math.Abs(paintMatrix.D)))).High;
        }
        var horizontal = Add(new(left, right), new(-dx, dx));
        var vertical = Add(new(bottom, top), new(-dy, dy));
        // Returned detached box storage remains under the operation budget.
        budget.Reserve(64);
        try { return new(horizontal.Low, vertical.Low, horizontal.High, vertical.High); }
        catch { budget.Release(64); throw; }
    }

    internal void ResetPath()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Work(1); hasCurrent = hasHull = false;
        current = start = default; left = bottom = right = top = 0;
    }

    private void Segment(int count = 1)
    {
        if (count > budget.Limits.MaxPathSegments - segments) throw budget.Limit("MaxPathSegments");
        budget.Work(count); segments += count;
    }
    private void RequireCurrent() { if (!hasCurrent) throw Geometry(); }
    private void Need(double[] values, int count)
    {
        if (values.Length != count) throw Geometry();
        for (int i = 0; i < count; i++) if (!double.IsFinite(values[i])) throw Geometry();
    }
    private Point Transform(double x, double y, PdfRenderMatrix matrix)
    {
        Validate(matrix); return Transform(Scalar(x), Scalar(y), matrix);
    }
    private Point Transform(Interval x, Interval y, PdfRenderMatrix m) => new(
        Add(Add(Multiply(Scalar(m.A), x), Multiply(Scalar(m.C), y)), Scalar(m.E)),
        Add(Add(Multiply(Scalar(m.B), x), Multiply(Scalar(m.D), y)), Scalar(m.F)));
    private void Validate(PdfRenderMatrix m)
    {
        var determinant = Add(Multiply(Scalar(m.A), Scalar(m.D)), Negate(Multiply(Scalar(m.B), Scalar(m.C))));
        Scalar(m.E); Scalar(m.F);
        if (determinant.Low <= 0 && determinant.High >= 0) throw Geometry();
    }
    private void Include(Point point)
    {
        if (!hasHull) { left = point.X.Low; right = point.X.High; bottom = point.Y.Low; top = point.Y.High; hasHull = true; }
        else { left = Math.Min(left, point.X.Low); right = Math.Max(right, point.X.High);
            bottom = Math.Min(bottom, point.Y.Low); top = Math.Max(top, point.Y.High); }
    }
    private Interval Scalar(double value)
    {
        if (!double.IsFinite(value)) throw Geometry(); return new(value, value);
    }
    private Interval Outward(double low, double high)
    {
        low = Math.BitDecrement(low); high = Math.BitIncrement(high);
        if (!double.IsFinite(low) || !double.IsFinite(high)) throw Geometry();
        return new(low, high);
    }
    private Interval Add(Interval a, Interval b) => Outward(a.Low + b.Low, a.High + b.High);
    private static Interval Negate(Interval value) => new(-value.High, -value.Low);
    private Interval Multiply(Interval a, Interval b)
    {
        double aa = a.Low * b.Low, ab = a.Low * b.High, ba = a.High * b.Low, bb = a.High * b.High;
        return Outward(Math.Min(Math.Min(aa, ab), Math.Min(ba, bb)), Math.Max(Math.Max(aa, ab), Math.Max(ba, bb)));
    }
    private PdfException Geometry() => budget.Unsupported("I63-geometry-profile");
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        while (saved is not null) { saved = saved.Previous; budget.Release(96); }
        style = default; current = start = default; hasCurrent = hasHull = false;
        left = bottom = right = top = 0; depth = 0; budget.Release(512);
    }
}
