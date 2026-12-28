namespace OpenNetPdf;

internal static partial class SvgGeometry
{
    private readonly record struct ArcInterval(double Start, double End, Point First, Point Last, int Depth);

    // SVG 1.1 F.6 endpoint-to-center construction. Radii are absolute and
    // enlarged when necessary; the author endpoints remain the emitted endpoints.
    private static void EndpointArc(double rx, double ry, double rotation, bool large, bool sweep,
        Point end, ref GeometryWriter writer)
    {
        writer.Budget.Work(128);
        var start = writer.Current;
        if (start == end) return;
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        if (rx == 0 || ry == 0) { writer.Line(end); return; }
        var phi = (rotation % 360) * (Math.PI / 180);
        var cos = Math.Cos(phi); var sin = Math.Sin(phi);
        var halfX = (start.X - end.X) / 2; var halfY = (start.Y - end.Y) / 2;
        var xp = writer.Finite(cos * halfX + sin * halfY);
        var yp = writer.Finite(-sin * halfX + cos * halfY);
        var ux = writer.Finite(xp / rx); var uy = writer.Finite(yp / ry);
        var length = Hypot(ux, uy, ref writer);
        var enlarged = length > 1;
        if (enlarged)
        {
            rx = writer.Finite(rx * length); ry = writer.Finite(ry * length);
            ux = writer.Finite(xp / rx); uy = writer.Finite(yp / ry);
        }
        var norm = writer.Finite(ux * ux + uy * uy);
        if (norm == 0) throw writer.Budget.Unsupported("SvgArcNumericalDegeneracy");
        // Once enlarged, the center is the endpoint midpoint by F.6.6.
        var coefficient = enlarged ? 0 : Math.Sqrt(Math.Max(0, (1 - norm) / norm));
        if (large == sweep) coefficient = -coefficient;
        var cxp = writer.Finite(coefficient * rx * uy);
        var cyp = writer.Finite(-coefficient * ry * ux);
        var center = writer.Checked(new(cos * cxp - sin * cyp + start.X / 2 + end.X / 2,
            sin * cxp + cos * cyp + start.Y / 2 + end.Y / 2));
        var sx = writer.Finite((xp - cxp) / rx); var sy = writer.Finite((yp - cyp) / ry);
        var ex = writer.Finite((-xp - cxp) / rx); var ey = writer.Finite((-yp - cyp) / ry);
        var theta = Math.Atan2(sy, sx);
        var delta = Math.Atan2(writer.Finite(sx * ey - sy * ex), writer.Finite(sx * ex + sy * ey));
        if (sweep && delta < 0) delta += 2 * Math.PI;
        else if (!sweep && delta > 0) delta -= 2 * Math.PI;
        if (delta == 0) throw writer.Budget.Unsupported("SvgArcNumericalDegeneracy");
        ParametricArc(center, rx, ry, cos, sin, theta, delta, start, end, ref writer);
    }

    private static double Hypot(double x, double y, ref GeometryWriter writer)
    {
        writer.Budget.Work(12); x = Math.Abs(x); y = Math.Abs(y);
        var maximum = Math.Max(x, y); if (maximum == 0) return 0;
        var ratio = Math.Min(x, y) / maximum;
        return writer.Finite(maximum * Math.Sqrt(1 + ratio * ratio));
    }

    private static Point EllipsePoint(Point center, double rx, double ry, double cos, double sin,
        double angle, ref GeometryWriter writer)
    {
        writer.Budget.Work(16);
        var x = rx * Math.Cos(angle); var y = ry * Math.Sin(angle);
        return writer.Checked(new(center.X + cos * x - sin * y, center.Y + sin * x + cos * y));
    }
    private static Point EllipseDerivative(double rx, double ry, double cos, double sin,
        double angle, ref GeometryWriter writer)
    {
        writer.Budget.Work(16);
        var x = -rx * Math.Sin(angle); var y = ry * Math.Cos(angle);
        return writer.Checked(new(cos * x - sin * y, sin * x + cos * y));
    }

    private static void ParametricArc(Point center, double rx, double ry, double cos, double sin,
        double theta, double delta, Point first, Point last, ref GeometryWriter writer)
    {
        // Cubic Hermite interpolation: scalar error <= max|f''''| h^4/384.
        // Each coordinate's derivative is bounded by rx+ry, so twice that
        // scalar bound conservatively bounds Euclidean position error, even
        // after rotation. An extra factor two protects the comparison arithmetic.
        // Endpoint construction discrepancies are included via the Hermite
        // endpoint basis (nonnegative, summing to one), not sampled away.
        writer.Budget.Work(16);
        var radiusBound = writer.Finite(rx + ry);
        var magnitude = Math.Max(Math.Max(Math.Abs(center.X), Math.Abs(center.Y)), radiusBound);
        var numerical = writer.Finite((magnitude + 1) * 2.2737367544323206e-13);
        var lowering = writer.Finite(numerical + .000000708);
        if (writer.Finite(lowering * writer.ScaleBound) >= .01)
            throw writer.Budget.Limit("MaxPathSegments");
        Span<ArcInterval> stack = stackalloc ArcInterval[33];
        var count = 1;
        stack[0] = new(theta, writer.Finite(theta + delta), first, last, 0);
        while (count != 0)
        {
            writer.Budget.Work(128);
            var item = stack[--count];
            var h = writer.Finite(item.End - item.Start);
            var analyticFirst = EllipsePoint(center, rx, ry, cos, sin, item.Start, ref writer);
            var analyticLast = EllipsePoint(center, rx, ry, cos, sin, item.End, ref writer);
            var firstError = Hypot(item.First.X - analyticFirst.X, item.First.Y - analyticFirst.Y, ref writer);
            var lastError = Hypot(item.Last.X - analyticLast.X, item.Last.Y - analyticLast.Y, ref writer);
            var endpointError = Math.Max(firstError, lastError);
            var h2 = h * h;
            var error = writer.Finite(radiusBound * (h2 * h2 / 96) + endpointError);
            // Convex-hull propagation of <=.5e-6 rounding on each control
            // coordinate. The binary64 arithmetic envelope is separate from
            // the analytic approximation and is conservatively included here.
            var transformed = writer.Finite((error + lowering) * writer.ScaleBound);
            if (transformed <= .01)
            {
                var d0 = EllipseDerivative(rx, ry, cos, sin, item.Start, ref writer);
                var d1 = EllipseDerivative(rx, ry, cos, sin, item.End, ref writer);
                var third = h / 3;
                writer.Cubic(new(item.First.X + third * d0.X, item.First.Y + third * d0.Y),
                    new(item.Last.X - third * d1.X, item.Last.Y - third * d1.Y), item.Last,markerVertex:item.End==theta+delta);
                continue;
            }
            if (item.Depth == 32) throw writer.Budget.Limit("MaxPathSegments");
            var middle = item.Start + h / 2;
            if (middle == item.Start || middle == item.End) throw writer.Budget.Limit("MaxPathSegments");
            var point = EllipsePoint(center, rx, ry, cos, sin, middle, ref writer);
            stack[count++] = new(middle, item.End, point, item.Last, item.Depth + 1);
            stack[count++] = new(item.Start, middle, item.First, point, item.Depth + 1);
        }
    }
}
