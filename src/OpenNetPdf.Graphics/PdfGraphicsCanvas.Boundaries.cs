namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas
{
    private double Cross(PdfRenderPoint origin, PdfRenderPoint along, PdfRenderPoint point)
        => Finite(Finite(along.X - origin.X) * Finite(point.Y - origin.Y)
            - Finite(along.Y - origin.Y) * Finite(point.X - origin.X));

    private RenderBuffer<Edge>? rowEdges;
    private double edgeRow;

    // Include both endpoints: symbolic perturbation can put a point on
    // either side of a vertex at an exact integer Y.
    private ReadOnlySpan<Edge> EdgesNear(double y)
    {
        var all = edges!.Span;
        if (all.Length < 8) return all;
        double row = Math.Floor(y);
        if (row != edgeRow)
        {
            rowEdges ??= new(budget, 32);
            rowEdges.Clear();
            foreach (var edge in all)
            {
                budget.Work(4);
                if (Math.Max(edge.From.Y, edge.To.Y) >= row && Math.Min(edge.From.Y, edge.To.Y) <= row + 1)
                    rowEdges.Add(edge);
            }
            edgeRow = row;
        }
        return rowEdges!.Span;
    }

    private void CollectBoundaryCoverage(bool evenOdd)
    {
        edgeRow = double.NaN;
        boundaryHits!.Clear();
        foreach (var point in pointFills!.Span)
        {
            budget.Work(8);
            if (point.X >= 0 && point.X < width && point.Y >= 0 && point.Y < height)
                boundaryHits.Add(new((int)Math.Floor(point.Y) * width + (int)Math.Floor(point.X), ushort.MaxValue, FullPixel: true));
        }
        foreach (var boundary in boundaries!.Span)
        {
            budget.Work(1); WalkBoundary(boundary, evenOdd);
        }
        SortBoundaryHits();
    }

    private bool ClipToViewport(Edge edge, out PdfRenderPoint from, out PdfRenderPoint to)
    {
        budget.Work(32); var low = 0d; var high = 1d;
        var dx = Finite(edge.To.X - edge.From.X); var dy = Finite(edge.To.Y - edge.From.Y);
        if (!ClipAxis(edge.From.X, dx, width, ref low, ref high)
            || !ClipAxis(edge.From.Y, dy, height, ref low, ref high))
        { from = to = default; return false; }
        from = Lerp(edge.From, edge.To, low); to = Lerp(edge.From, edge.To, high);
        // These are clipping roundoff corrections only; source path locations
        // and the winding edges remain unchanged.
        from = new(Math.Clamp(from.X, 0, width), Math.Clamp(from.Y, 0, height));
        to = new(Math.Clamp(to.X, 0, width), Math.Clamp(to.Y, 0, height));
        return true;
    }
    private static bool ClipAxis(double origin, double delta, int maximum, ref double low, ref double high)
    {
        if (delta == 0) return origin >= 0 && origin <= maximum;
        var first = -origin / delta; var last = (maximum - origin) / delta;
        if (first > last) (first, last) = (last, first);
        low = Math.Max(low, first); high = Math.Min(high, last); return low <= high;
    }

    private void WalkBoundary(BoundarySegment boundary, bool evenOdd)
    {
        var edge = boundary.Edge;
        // A zero-area line has no oriented inside. Give its extent the same
        // floor-inclusive, ceiling-exclusive direction regardless of reversal.
        if (boundary.Flat && (Math.Abs(edge.To.X - edge.From.X) >= Math.Abs(edge.To.Y - edge.From.Y)
            ? edge.To.X < edge.From.X : edge.To.Y < edge.From.Y)) edge = new(edge.To, edge.From);
        if (!ClipToViewport(edge, out var from, out var to)) return;
        var dx = to.X - from.X; var dy = to.Y - from.Y;
        if (dx == 0 && dy == 0)
        {
            AddBoundaryContact(boundary, from, from, to, evenOdd); return;
        }
        var stepX = Math.Sign(dx); var stepY = Math.Sign(dy);
        var gridX = stepX > 0 ? Math.Floor(from.X) + 1 : Math.Ceiling(from.X) - 1;
        var gridY = stepY > 0 ? Math.Floor(from.Y) + 1 : Math.Ceiling(from.Y) - 1;
        var position = 0d;
        AddBoundaryContact(boundary, from, from, to, evenOdd);
        while (position < 1)
        {
            budget.Work(48);
            var tx = stepX == 0 ? double.PositiveInfinity : (gridX - from.X) / dx;
            var ty = stepY == 0 ? double.PositiveInfinity : (gridY - from.Y) / dy;
            var next = Math.Min(1, Math.Min(tx, ty));
            if (!(next > position)) throw budget.Unsupported("NonProgressingRenderBoundary", source);
            var middle = Lerp(from, to, position + (next - position) / 2);
            AddBoundaryContact(boundary, middle, from, to, evenOdd);
            if (next == 1)
            {
                if (!boundary.Flat) AddBoundaryContact(boundary, to, from, to, evenOdd);
                break;
            }
            var crossing = Lerp(from, to, next);
            // Pin the exact crossed grid coordinate instead of moving a corner
            // by an interpolation ulp into the wrong neighboring pixel.
            if (tx == next) crossing = crossing with { X = gridX };
            if (ty == next) crossing = crossing with { Y = gridY };
            AddBoundaryContact(boundary, crossing, from, to, evenOdd);
            if (tx == next) gridX += stepX;
            if (ty == next) gridY += stepY;
            position = next;
        }
    }

    private void AddBoundaryContact(BoundarySegment boundary, PdfRenderPoint point,
        PdfRenderPoint from, PdfRenderPoint to, bool evenOdd)
    {
        budget.Work(12);
        var x = (int)Math.Floor(point.X); var y = (int)Math.Floor(point.Y);
        ContactCell(boundary, point, from, to, x, y, evenOdd);
        if (boundary.Flat) return;
        // A boundary exactly on a device grid line needs the inside adjacent
        // cell as well. Classification excludes its ceiling-side exterior.
        if (point.X == x) ContactCell(boundary, point, from, to, x - 1, y, evenOdd);
        if (point.Y == y) ContactCell(boundary, point, from, to, x, y - 1, evenOdd);
        if (point.X == x && point.Y == y) ContactCell(boundary, point, from, to, x - 1, y - 1, evenOdd);
    }
    private void ContactCell(BoundarySegment boundary, PdfRenderPoint point,
        PdfRenderPoint from, PdfRenderPoint to, int x, int y, bool evenOdd)
    {
        budget.Work(24);
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        if (!boundary.Flat)
        {
            bool inside;
            if (point.X > x && point.X < x + 1 && point.Y > y && point.Y < y + 1)
            {
                // Both infinitesimal normals stay in this pixel. Testing both
                // preserves thin slivers whichever direction the edge runs.
                var normal = new PdfRenderPoint(-(to.Y - from.Y), to.X - from.X);
                inside = InsideNear(point, normal, boundary.Edge, evenOdd)
                    || InsideNear(point, new(-normal.X, -normal.Y), boundary.Edge, evenOdd);
            }
            else inside = InsideNear(point, new(x + .5 - point.X, y + .5 - point.Y), boundary.Edge, evenOdd);
            if (!inside) return;
        }
        var sampleX = (int)Math.Clamp(Math.Floor((point.X - x) * 4), 0, 3);
        var sampleY = (int)Math.Clamp(Math.Floor((point.Y - y) * 4), 0, 3);
        boundaryHits!.Add(new(y * width + x, (ushort)(1 << (sampleY * 4 + sampleX))));
    }

    private bool InsideNear(PdfRenderPoint point, PdfRenderPoint direction, Edge support, bool evenOdd)
    {
        // Winding at P + epsilon*D, represented symbolically. No arbitrary
        // tolerance can jump over a valid very thin region or across a hole.
        var winding = 0;
        foreach (var edge in EdgesNear(point.Y))
        {
            budget.Work(64);
            var fromY = CompareNear(point.Y, direction.Y, edge.From.Y);
            var toY = CompareNear(point.Y, direction.Y, edge.To.Y);
            if (!(fromY >= 0 && toY < 0) && !(fromY < 0 && toY >= 0)) continue;
            var cross = Cross(edge.From, edge.To, point);
            // P was constructed on support's line. Evaluate collinear source
            // edges at exact zero, avoiding interpolation-roundoff side flips.
            if (Cross(support.From, support.To, edge.From) == 0
                && Cross(support.From, support.To, edge.To) == 0) cross = 0;
            var perturbation = Finite(Finite(edge.To.X - edge.From.X) * direction.Y
                - Finite(edge.To.Y - edge.From.Y) * direction.X);
            var side = cross != 0 ? Math.Sign(cross) : Math.Sign(perturbation);
            if (fromY >= 0 && toY < 0 && side > 0) winding++;
            else if (fromY < 0 && toY >= 0 && side < 0) winding--;
        }
        return evenOdd ? (winding & 1) != 0 : winding != 0;
    }
    private static int CompareNear(double value, double perturbation, double boundary)
        => value != boundary ? value.CompareTo(boundary) : Math.Sign(perturbation);

    private void SortBoundaryHits()
    {
        var count = boundaryHits!.Count;
        for (var root = count / 2 - 1; root >= 0; root--) SiftBoundary(root, count);
        for (var end = count - 1; end > 0; end--)
        {
            budget.Work(3); var last = boundaryHits[end]; boundaryHits[end] = boundaryHits[0]; boundaryHits[0] = last;
            SiftBoundary(0, end);
        }
    }
    private void SiftBoundary(int root, int count)
    {
        while (root < count / 2)
        {
            budget.Work(8); var child = root * 2 + 1;
            if (child + 1 < count && boundaryHits![child].Pixel < boundaryHits[child + 1].Pixel) child++;
            if (boundaryHits![root].Pixel >= boundaryHits[child].Pixel) return;
            var item = boundaryHits[root]; boundaryHits[root] = boundaryHits[child]; boundaryHits[child] = item;
            root = child;
        }
    }
}
