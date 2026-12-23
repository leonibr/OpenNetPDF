namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    private readonly record struct Curve(PdfRenderPoint From, PdfRenderPoint First,
        PdfRenderPoint Second, PdfRenderPoint To, int Depth);

    private void AddSegment(RenderBuffer<Vertex> target, PdfRenderPathSegment segment,
        PdfRenderMatrix transform, ref PdfRenderPoint at, ref PdfRenderPoint start,
        ref bool has, ref bool closed)
    {
        if (segment.Verb == PdfRenderPathVerb.Close)
        {
            if (!has) throw budget.Unsupported("RenderPathWithoutCurrentPoint", source);
            if (!closed) Close(target, ref at, start, ref closed);
            return;
        }
        var end = Checked(transform.Point(segment.End.X, segment.End.Y));
        if (segment.Verb == PdfRenderPathVerb.Move)
        {
            AddVertex(target, new(end, Move: true)); at = start = end; has = true; closed = false; return;
        }
        if (!has) throw budget.Unsupported("RenderPathWithoutCurrentPoint", source);
        if (closed) { AddVertex(target, new(at, Move: true)); start = at; closed = false; }
        switch (segment.Verb)
        {
            case PdfRenderPathVerb.Line: AddVertex(target, new(end)); break;
            case PdfRenderPathVerb.Quadratic:
            {
                var control = Checked(transform.Point(segment.Control1.X, segment.Control1.Y));
                var first = Lerp(at, control, 2d / 3);
                var second = Lerp(end, control, 2d / 3);
                Flatten(target, new(at, first, second, end, 0)); break;
            }
            case PdfRenderPathVerb.Cubic:
                Flatten(target, new(at, Checked(transform.Point(segment.Control1.X, segment.Control1.Y)),
                    Checked(transform.Point(segment.Control2.X, segment.Control2.Y)), end, 0)); break;
            case PdfRenderPathVerb.CubicFromCurrent:
                Flatten(target, new(at, at, Checked(transform.Point(segment.Control2.X, segment.Control2.Y)), end, 0)); break;
            default: throw budget.Unsupported("UnknownRenderPathVerb", source);
        }
        at = end;
    }
    private void AddVertex(RenderBuffer<Vertex> target, Vertex vertex)
    { budget.PathSegments(1); target.Add(vertex); }
    private void Close(RenderBuffer<Vertex> target, ref PdfRenderPoint at, PdfRenderPoint start, ref bool closed)
    { AddVertex(target, new(start, Close: true)); at = start; closed = true; }

    private PdfRenderPoint Lerp(PdfRenderPoint from, PdfRenderPoint to, double factor)
        => Checked(new(from.X * (1 - factor) + to.X * factor, from.Y * (1 - factor) + to.Y * factor));
    private static double Length(double x, double y)
    {
        var scale = Math.Max(Math.Abs(x), Math.Abs(y));
        if (scale == 0) return 0;
        x /= scale; y /= scale; return scale * Math.Sqrt(x * x + y * y);
    }
    private double Distance(PdfRenderPoint first, PdfRenderPoint second)
        => Finite(Length(Finite(second.X - first.X), Finite(second.Y - first.Y)));

    private void Flatten(RenderBuffer<Vertex> target, Curve initial)
    {
        // Depth-first de Casteljau subdivision needs at most depth+1 frames.
        Span<Curve> stack = stackalloc Curve[33]; var count = 1; stack[0] = initial;
        while (count != 0)
        {
            budget.Work(64); var curve = stack[--count];
            if (Flat(curve)) { AddVertex(target, new(curve.To)); continue; }
            if (curve.Depth >= 32) throw budget.Limit("MaxCurveSubdivisionDepth");
            var a = Lerp(curve.From, curve.First, .5); var b = Lerp(curve.First, curve.Second, .5);
            var c = Lerp(curve.Second, curve.To, .5); var d = Lerp(a, b, .5); var e = Lerp(b, c, .5);
            var middle = Lerp(d, e, .5);
            stack[count++] = new(middle, e, c, curve.To, curve.Depth + 1);
            stack[count++] = new(curve.From, a, d, middle, curve.Depth + 1);
        }
    }
    private bool Flat(Curve curve)
    {
        // Distance to the finite chord also detects collinear backtracking.
        return ChordDistance(curve.First, curve.From, curve.To) <= .125
            && ChordDistance(curve.Second, curve.From, curve.To) <= .125;
    }
    private double ChordDistance(PdfRenderPoint point, PdfRenderPoint start, PdfRenderPoint end)
    {
        var length = Distance(start, end);
        if (length == 0) return Distance(point, start);
        var dx = Finite(end.X - start.X) / length; var dy = Finite(end.Y - start.Y) / length;
        var px = Finite(point.X - start.X); var py = Finite(point.Y - start.Y);
        var along = Finite(px * dx + py * dy);
        if (along <= 0) return Distance(point, start);
        if (along >= length) return Distance(point, end);
        return Math.Abs(Finite(px * dy - py * dx));
    }
    private void BuildFillEdges(ReadOnlySpan<Vertex> vertices, bool retainBoundaries = true)
    {
        edges!.Clear(); boundaries!.Clear(); pointFills!.Clear();
        var start = 0;
        for (var i = 0; i < vertices.Length; i++)
        {
            budget.Work(2);
            if (vertices[i].Move)
            {
                if (i != 0) AppendFillContour(vertices[start..i], retainBoundaries);
                start = i;
            }
            else if (i == 0) throw budget.Unsupported("RenderPathWithoutCurrentPoint", source);
        }
        if (vertices.Length != 0) AppendFillContour(vertices[start..], retainBoundaries);
    }
    private void AppendFillContour(ReadOnlySpan<Vertex> vertices, bool retainBoundaries)
    {
        // A lone open move is not a zero-area shape. Closing it, or an actual
        // repeated-point segment, is the separate one-device-pixel fill case.
        if (vertices.Length < 2) return;
        var origin = vertices[0].Point; PdfRenderPoint? different = null; var flat = true;
        foreach (var vertex in vertices)
        {
            budget.Work(12);
            if (vertex.Point == origin) continue;
            if (different is null) different = vertex.Point;
            else if (Cross(origin, different.Value, vertex.Point) != 0) flat = false;
        }
        if (retainBoundaries && different is null) { pointFills!.Add(origin); return; }
        var previous = origin;
        for (var i = 1; i < vertices.Length; i++)
        {
            budget.Work(2); var next = vertices[i].Point;
            AddEdge(previous, next);
            if (retainBoundaries && previous != next) boundaries!.Add(new(new(previous, next), flat));
            previous = next;
        }
        AddEdge(previous, origin);
        if (retainBoundaries && previous != origin) boundaries!.Add(new(new(previous, origin), flat));
    }
    private void AddEdge(PdfRenderPoint from, PdfRenderPoint to)
    {
        budget.Work(2);
        if (from == to || from.Y == to.Y) return;
        budget.PathSegments(1); edges!.Add(new(from, to));
    }

    // All stroke component polygons have the same winding after the affine
    // transform, so one nonzero fill computes their union without alpha overdraw.
    private void Polygon(ReadOnlySpan<PdfRenderPoint> points, PdfRenderMatrix transform)
    {
        if (points.Length < 3) return;
        var origin = points[0]; var area = 0d;
        for (var i = 1; i + 1 < points.Length; i++)
        {
            budget.Work(12);
            area = Finite(area + Finite((points[i].X - origin.X) * (points[i + 1].Y - origin.Y)
                - (points[i].Y - origin.Y) * (points[i + 1].X - origin.X)));
        }
        var determinant = Finite(transform.A * transform.D - transform.B * transform.C);
        if (determinant == 0) return;
        var forward = (area > 0) == (determinant > 0);
        if (svgPolygonSink is { } sink)
        {
            budget.PathSegments(points.Length);
            // Existing stroke components are triangles/quads. Preserve their
            // common winding so one SVG nonzero path computes their union.
            Span<PdfRenderPoint> polygon=stackalloc PdfRenderPoint[4];
            if(points.Length>polygon.Length)throw new InvalidOperationException("A stroke component exceeds its fixed geometry envelope.");
            for(int i=0;i<points.Length;i++)
            {budget.Work(16);int index=forward?i:points.Length-1-i;polygon[i]=Checked(transform.Point(points[index].X,points[index].Y));}
            sink(polygon[..points.Length],PdfRenderMatrix.Identity);return;
        }
        for (var i = 0; i < points.Length; i++)
        {
            budget.Work(16);
            var first = forward ? i : points.Length - 1 - i;
            var next = forward ? (i + 1) % points.Length : (points.Length - 2 - i + points.Length) % points.Length;
            var from = Checked(transform.Point(points[first].X, points[first].Y));
            var to = Checked(transform.Point(points[next].X, points[next].Y));
            AddEdge(from, to);
            boundaries!.Add(new(new(from, to), area == 0));
        }
    }
}
