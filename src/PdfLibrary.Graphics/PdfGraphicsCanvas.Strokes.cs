namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    private readonly record struct StrokePart(int Start, int Count);

    private PdfRenderMatrix Inverse(PdfRenderMatrix value)
    {
        var determinant = Finite(value.A * value.D - value.B * value.C);
        if (determinant == 0) throw budget.Unsupported("SingularRenderStrokeTransform", source);
        var inverse = new PdfRenderMatrix(value.D / determinant, -value.B / determinant,
            -value.C / determinant, value.A / determinant,
            (value.C * value.F - value.D * value.E) / determinant,
            (value.B * value.E - value.A * value.F) / determinant);
        ValidateMatrix(inverse); return inverse;
    }
    private void StrokePath()=>StrokeVertices(path!.Span);
    private void StrokeVertices(ReadOnlySpan<Vertex> vertices)
    {
        edges!.Clear(); boundaries!.Clear(); pointFills!.Clear();
        var effective = matrix.Then(pageToDevice); ValidateMatrix(effective);
        var inverse = Inverse(effective);
        using var contour = new RenderBuffer<PdfRenderPoint>(budget, 16);
        foreach (var vertex in vertices)
        {
            budget.Work(16);
            if (vertex.Move)
            {
                StrokeContour(contour.Span, false, effective);
                contour.Clear(); contour.Add(Checked(inverse.Point(vertex.Point.X, vertex.Point.Y)));
            }
            else
            {
                contour.Add(Checked(inverse.Point(vertex.Point.X, vertex.Point.Y)));
                if (vertex.Close) { StrokeContour(contour.Span, true, effective); contour.Clear(); }
            }
        }
        StrokeContour(contour.Span, false, effective);
        if(svgPolygonSink is null)
        {paintingStroke=true;try{Rasterize(strokeColor,false,null);}finally{paintingStroke=false;}}
    }
    private void StrokeContour(ReadOnlySpan<PdfRenderPoint> points, bool closed, PdfRenderMatrix transform)
    {
        if (points.Length < 2) return;
        if (dash.Length == 0) { StrokePolyline(points, closed, true, true, transform); return; }
        using var dashed = new RenderBuffer<PdfRenderPoint>(budget, 16);
        using var parts = new RenderBuffer<StrokePart>(budget, 8);
        var total = 0d;
        foreach (var item in dash) { budget.Work(1); total = Finite(total + item); }
        var cycleCount = checked((long)dash.Length * ((dash.Length & 1) == 0 ? 1 : 2));
        var cycle = (dash.Length & 1) == 0 ? total : Finite(total * 2);
        var phase = style.DashPhase % cycle; if (phase < 0) phase += cycle;
        long entry = 0;
        while (phase > 0)
        {
            budget.Work(2); var length = dash[(int)(entry % dash.Length)];
            if (length > phase) break;
            phase -= length; entry = (entry + 1) % cycleCount;
        }
        var remaining = dash[(int)(entry % dash.Length)] - phase;
        var partStart = -1; var hasLength = false;
        var lastFrom = points[0]; var lastTo = points[0];
        for (var point = 1; point < points.Length; point++)
        {
            budget.Work(12); var from = points[point - 1]; var to = points[point];
            var length = Distance(from, to);
            if (length == 0) continue;
            hasLength = true;
            lastFrom = from; lastTo = to;
            var consumed = 0d; var at = from;
            while (consumed < length)
            {
                budget.Work(24);
                while (remaining == 0)
                {
                    FinishPart(dashed, parts, ref partStart);
                    if ((entry & 1) == 0 && dash[(int)(entry % dash.Length)] == 0) PaintDashDot(at, from, to, transform);
                    entry = (entry + 1) % cycleCount;
                    remaining = dash[(int)(entry % dash.Length)];
                    budget.Work(2);
                }
                var advance = Math.Min(remaining, length - consumed);
                var nextConsumed = consumed + advance;
                if (!(nextConsumed > consumed)) throw budget.Limit("MaxWork");
                var next = nextConsumed >= length ? to : Lerp(from, to, nextConsumed / length);
                if ((entry & 1) == 0)
                {
                    if (partStart < 0) { partStart = dashed.Count; dashed.Add(at); }
                    dashed.Add(next);
                }
                consumed = nextConsumed; at = next; remaining -= advance;
            }
        }
        if (hasLength)
        {
            while (remaining == 0)
            {
                budget.Work(2);
                if ((entry & 1) == 0 && dash[(int)(entry % dash.Length)] == 0)
                    PaintDashDot(points[^1], lastFrom, lastTo, transform);
                entry = (entry + 1) % cycleCount;
                remaining = dash[(int)(entry % dash.Length)];
            }
        }
        if (!hasLength && (entry & 1) == 0) AddDot(dashed, parts, points[0]);
        FinishPart(dashed, parts, ref partStart);
        if (parts.Count == 0) return;
        var first = parts[0]; var last = parts[parts.Count - 1];
        var seam = closed && dashed[first.Start] == points[0]
            && dashed[last.Start + last.Count - 1] == points[0]
            && FindDifferent(dashed.Span.Slice(first.Start, first.Count), true) is not null
            && FindDifferent(dashed.Span.Slice(last.Start, last.Count), false) is not null;
        for (var i = 0; i < parts.Count; i++)
        {
            budget.Work(2); var part = parts[i];
            StrokePolyline(dashed.Span.Slice(part.Start, part.Count), seam && parts.Count == 1,
                !(seam && i == 0), !(seam && i == parts.Count - 1), transform);
        }
        if (seam && parts.Count > 1)
        {
            var previous = FindDifferent(dashed.Span.Slice(last.Start, last.Count), false);
            var next = FindDifferent(dashed.Span.Slice(first.Start, first.Count), true);
            if (previous is { } before && next is { } after)
                Join(ToStroke(before, transform), ToStroke(points[0], transform), ToStroke(after, transform),
                    StrokeTransform(transform), Radius);
        }
    }
    private void FinishPart(RenderBuffer<PdfRenderPoint> points, RenderBuffer<StrokePart> parts, ref int start)
    {
        if (start < 0) return;
        if (points.Count - start >= 2) parts.Add(new(start, points.Count - start));
        start = -1;
    }
    private void AddDot(RenderBuffer<PdfRenderPoint> points, RenderBuffer<StrokePart> parts, PdfRenderPoint at)
    {
        if (style.Cap != 1) return;
        var start = points.Count; points.Add(at); points.Add(at); parts.Add(new(start, 2));
    }
    private double Radius => style.Width == 0 ? .5 : style.Width / 2;
    private PdfRenderMatrix StrokeTransform(PdfRenderMatrix effective)
        => style.Width == 0 ? PdfRenderMatrix.Identity : effective;
    private PdfRenderPoint ToStroke(PdfRenderPoint point, PdfRenderMatrix effective)
        => style.Width == 0 ? Checked(effective.Point(point.X, point.Y)) : point;
    private PdfRenderPoint? FindDifferent(ReadOnlySpan<PdfRenderPoint> points, bool fromStart)
    {
        var end = fromStart ? points[0] : points[^1];
        for (var i = 1; i < points.Length; i++)
        {
            budget.Work(1); var point = points[fromStart ? i : points.Length - 1 - i];
            if (point != end) return point;
        }
        return null;
    }
    private void StrokePolyline(ReadOnlySpan<PdfRenderPoint> points, bool closed,
        bool capStart, bool capEnd, PdfRenderMatrix effective)
    {
        if (points.Length < 2) return;
        var transform = StrokeTransform(effective); var radius = Radius;
        PdfRenderPoint? previous = null; var currentPoint = ToStroke(points[0], effective);
        PdfRenderPoint? firstDirection = null;
        for (var i = 1; i < points.Length; i++)
        {
            budget.Work(16); var next = ToStroke(points[i], effective);
            if (next == currentPoint) continue;
            Segment(currentPoint, next, transform, radius);
            if (previous is { } before) Join(before, currentPoint, next, transform, radius);
            else firstDirection = next;
            previous = currentPoint; currentPoint = next;
        }
        var firstPoint = ToStroke(points[0], effective);
        if (previous is null)
        {
            if (style.Cap == 1) Disk(firstPoint, transform, radius);
            return;
        }
        if (closed)
        {
            if (currentPoint != firstPoint)
            {
                Segment(currentPoint, firstPoint, transform, radius);
                Join(previous.Value, currentPoint, firstPoint, transform, radius);
                previous = currentPoint;
            }
            if (firstDirection is { } firstNext) Join(previous.Value, firstPoint, firstNext, transform, radius);
        }
        else
        {
            if (capStart && firstDirection is { } firstNext) Cap(firstPoint, firstNext, transform, radius);
            if (capEnd) Cap(currentPoint, previous.Value, transform, radius);
        }
    }
    private PdfRenderPoint Offset(PdfRenderPoint point, double x, double y)
        => Checked(new(Finite(point.X + x), Finite(point.Y + y)));
    private void PaintDashDot(PdfRenderPoint at, PdfRenderPoint from, PdfRenderPoint to, PdfRenderMatrix effective)
    {
        budget.Work(48);
        var transform = StrokeTransform(effective); var radius = Radius;
        var center = ToStroke(at, effective);
        if (style.Cap == 1) { Disk(center, transform, radius); return; }
        if (style.Cap != 2) return;
        from = ToStroke(from, effective); to = ToStroke(to, effective);
        var length = Distance(from, to); if (length == 0) return;
        var dx = (to.X - from.X) / length * radius;
        var dy = (to.Y - from.Y) / length * radius;
        Span<PdfRenderPoint> square = stackalloc PdfRenderPoint[4]
        { Offset(center, -dx - dy, -dy + dx), Offset(center, dx - dy, dy + dx),
          Offset(center, dx + dy, dy - dx), Offset(center, -dx + dy, -dy - dx) };
        Polygon(square, transform);
    }
    private void Segment(PdfRenderPoint from, PdfRenderPoint to, PdfRenderMatrix transform, double radius)
    {
        budget.Work(32); var length = Distance(from, to); if (length == 0) return;
        var nx = -(to.Y - from.Y) / length * radius; var ny = (to.X - from.X) / length * radius;
        Span<PdfRenderPoint> quad = stackalloc PdfRenderPoint[4]
        { Offset(from, nx, ny), Offset(to, nx, ny), Offset(to, -nx, -ny), Offset(from, -nx, -ny) };
        Polygon(quad, transform);
    }
    private void Cap(PdfRenderPoint end, PdfRenderPoint interior,
        PdfRenderMatrix transform, double radius)
    {
        budget.Work(24);
        if (style.Cap == 0) return;
        if (style.Cap == 1) { Disk(end, transform, radius); return; }
        var length = Distance(end, interior); if (length == 0) return;
        var dx = (end.X - interior.X) / length * radius;
        var dy = (end.Y - interior.Y) / length * radius;
        Span<PdfRenderPoint> quad = stackalloc PdfRenderPoint[4]
        { Offset(end, -dy, dx), Offset(end, dx - dy, dy + dx),
            Offset(end, dx + dy, dy - dx), Offset(end, dy, -dx) };
        Polygon(quad, transform);
    }
    private void Join(PdfRenderPoint before, PdfRenderPoint at, PdfRenderPoint after,
        PdfRenderMatrix transform, double radius)
    {
        budget.Work(64);
        var incoming = Distance(before, at); var outgoing = Distance(at, after);
        if (incoming == 0 || outgoing == 0) return;
        var ux = (at.X - before.X) / incoming; var uy = (at.Y - before.Y) / incoming;
        var vx = (after.X - at.X) / outgoing; var vy = (after.Y - at.Y) / outgoing;
        var cross = Finite(ux * vy - uy * vx); var dot = Math.Clamp(ux * vx + uy * vy, -1, 1);
        if (cross == 0 && dot >= 0) return;
        if (style.Join == 1) { Disk(at, transform, radius); return; }
        var side = cross > 0 ? -1d : 1d;
        var first = Offset(at, -uy * side * radius, ux * side * radius);
        var last = Offset(at, -vy * side * radius, vx * side * radius);
        if (style.Join == 0 && dot > -1)
        {
            var factor = side * radius / (1 + dot);
            var mx = Finite(-(uy + vy) * factor); var my = Finite((ux + vx) * factor);
            if (Length(mx, my) / radius <= style.MiterLimit)
            {
                Span<PdfRenderPoint> miter = stackalloc PdfRenderPoint[4] { at, first, Offset(at, mx, my), last };
                Polygon(miter, transform); return;
            }
        }
        Span<PdfRenderPoint> bevel = stackalloc PdfRenderPoint[3] { at, first, last };
        Polygon(bevel, transform);
    }
    private void Disk(PdfRenderPoint center, PdfRenderMatrix transform, double radius)
    {
        budget.Work(32);
        var scale = Finite(Length(transform.A, transform.B) + Length(transform.C, transform.D));
        var deviceRadius = Finite(radius * scale);
        if (deviceRadius == 0) return;
        // Inscribed chords have device-space sagitta <=1/8 pixel. This
        // conservative affine scale also covers anisotropic round caps/joins.
        var angle = deviceRadius <= .125 ? Math.PI / 2 : Math.Sqrt(1d / deviceRadius);
        var countValue = Math.Ceiling(2 * Math.PI / angle);
        if (!double.IsFinite(countValue) || countValue > int.MaxValue) throw budget.Limit("MaxPathSegments");
        var count = Math.Max(4, (int)countValue);
        var previous = Offset(center, radius, 0);
        Span<PdfRenderPoint> triangle = stackalloc PdfRenderPoint[3];
        for (var i = 1; i <= count; i++)
        {
            budget.Work(32); var theta = (double)i / count * 2 * Math.PI;
            var next = i == count ? Offset(center, radius, 0)
                : Offset(center, Math.Cos(theta) * radius, Math.Sin(theta) * radius);
            triangle[0] = center; triangle[1] = previous; triangle[2] = next;
            Polygon(triangle, transform); previous = next;
        }
    }
}
