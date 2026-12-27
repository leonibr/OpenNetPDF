namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas
{
    private void ApplyClip()
    {
        BuildFillEdges(path!.Span);
        ClipPlane? candidate = new(checked(width * height), budget);
        try
        {
            Rasterize(default, pendingEvenOdd, candidate);
            var retired = clip; clip = candidate; candidate = null; retired?.Dispose();
        }
        finally { candidate?.Dispose(); }
    }
    private void Rasterize(NativePaint color, bool evenOdd, ClipPlane? clipCandidate,
        bool unionClip=false,bool ignoreCurrentClip=false)
    {
        if(clipCandidate is null&&color.Tiling is not null)
        {RasterizeTiling(color,evenOdd);return;}
        CollectBoundaryCoverage(evenOdd);
        if (edges!.Count == 0 && boundaryHits!.Count == 0) return;
        if(clipCandidate is null&&color.Mesh is not null)budget.ResourceInvocation(0);
        var minimum = (double)height; var maximum = 0d;
        foreach (var edge in edges.Span)
        {
            budget.Work(4); minimum = Math.Min(minimum, Math.Min(edge.From.Y, edge.To.Y));
            maximum = Math.Max(maximum, Math.Max(edge.From.Y, edge.To.Y));
        }
        if (boundaryHits!.Count != 0)
        {
            minimum = Math.Min(minimum, boundaryHits[0].Pixel / width);
            maximum = Math.Max(maximum, boundaryHits[boundaryHits.Count - 1].Pixel / width + 1);
        }
        var firstRow = (int)Math.Clamp(Math.Floor(minimum), 0, height);
        var endRow = (int)Math.Clamp(Math.Ceiling(maximum), 0, height);
        var hit = 0;
        for (var y = firstRow; y < endRow; y++)
        {
            budget.Check(); ClearRow();
            for (var sampleY = 0; sampleY < 4; sampleY++)
            {
                var scan = y + (sampleY + .5) / 4;
                crossings!.Clear();
                foreach (var edge in edges.Span)
                {
                    budget.Work(16);
                    var low = Math.Min(edge.From.Y, edge.To.Y); var high = Math.Max(edge.From.Y, edge.To.Y);
                    if (scan < low || scan >= high) continue;
                    var denominator = Finite(edge.To.Y - edge.From.Y);
                    var factor = Finite((scan - edge.From.Y) / denominator);
                    var x = Finite(edge.From.X * (1 - factor) + edge.To.X * factor);
                    crossings.Add(new(x, edge.To.Y > edge.From.Y ? 1 : -1));
                }
                SortCrossings(); var winding = 0; var left = 0d;
                for (var i = 0; i < crossings.Count;)
                {
                    budget.Work(2); var x = crossings[i].X;
                    if (evenOdd ? (winding & 1) != 0 : winding != 0) CoverSpan(left, x, sampleY);
                    do { budget.Work(1); winding += crossings[i++].Delta; }
                    while (i < crossings.Count && crossings[i].X == x);
                    left = x;
                }
            }
            var row = y * width;
            while (hit < boundaryHits.Count && boundaryHits[hit].Pixel < row + width)
            {
                budget.Work(2); var pixel = boundaryHits[hit].Pixel; ushort mask = 0; var full = false;
                do
                {
                    budget.Work(2); var boundary = boundaryHits[hit++];
                    mask |= boundary.Samples; full |= boundary.FullPixel;
                }
                while (hit < boundaryHits.Count && boundaryHits[hit].Pixel == pixel);
                var x = pixel - row;
                if (full) rowMask[x] = ushort.MaxValue;
                else if (rowMask[x] == 0) rowMask[x] = mask;
            }
            for (var x = 0; x < width; x++)
            {
                budget.Work(2); var samples = rowMask[x];
                if (!ignoreCurrentClip && clip is not null) samples &= clip.Samples[row + x];
                if (clipCandidate is not null)
                {
                    if(unionClip)clipCandidate.Samples[row+x]|=samples;
                    else clipCandidate.Samples[row+x]=samples;
                    continue;
                }
                if (samples == 0) continue;
                if (samples == ushort.MaxValue)
                {
                    int count = CompositeSolidSpan(row, x, ref color, ignoreCurrentClip);
                    if (count > 0) { x += count - 1; continue; }
                }
                budget.Work(24);
                var coverage = System.Numerics.BitOperations.PopCount((uint)samples) / 16d;
                CompositePaintPixel(row+x,ref color,coverage,paintingStroke,samples);
            }
        }
    }
    private void ClearRow()
    {
        for (var at = 0; at < width;)
        {
            var count = Math.Min(512, width - at); budget.Work(count);
            Array.Clear(rowMask, at, count); at += count;
        }
    }
    private void CoverSpan(double left, double right, int sampleY)
    {
        if (right <= 0 || left >= width || left >= right) return;
        // Samples on a left boundary are inside; right boundaries are outside.
        var first = (int)Math.Clamp(Math.Ceiling(Math.Max(0, left) * 4 - .5), 0, width * 4L);
        var end = (int)Math.Clamp(Math.Ceiling(Math.Min(width, right) * 4 - .5), 0, width * 4L);
        // Combine four adjacent subpixel samples into one row-mask update.
        if (end - first >= 4)
        {
            while ((first & 3) != 0)
            {
                budget.Work(1);
                rowMask[first >> 2] |= (ushort)(1 << (sampleY * 4 + (first & 3)));
                first++;
            }
            ushort mask = (ushort)(15 << (sampleY * 4));
            while (end - first >= 4)
            {
                int count = Math.Min(512, (end - first) >> 2);
                budget.Work(count);
                for (int i = 0; i < count; i++) rowMask[(first >> 2) + i] |= mask;
                first += count * 4;
            }
        }
        for (var sampleX = first; sampleX < end; sampleX++)
        {
            budget.Work(1);
            rowMask[sampleX >> 2] |= (ushort)(1 << (sampleY * 4 + (sampleX & 3)));
        }
    }
    // Heapsort is iterative, comparison-charged and has bounded O(n log n) work.
    private void SortCrossings()
    {
        var count = crossings!.Count;
        for (var root = count / 2 - 1; root >= 0; root--) Sift(root, count);
        for (var end = count - 1; end > 0; end--)
        {
            budget.Work(3); var last = crossings[end]; crossings[end] = crossings[0]; crossings[0] = last;
            Sift(0, end);
        }
    }
    private void Sift(int root, int count)
    {
        while (root < count / 2)
        {
            budget.Work(8); var child = root * 2 + 1;
            if (child + 1 < count && crossings![child].X < crossings[child + 1].X) child++;
            if (crossings![root].X >= crossings[child].X) return;
            var item = crossings[root]; crossings[root] = crossings[child]; crossings[child] = item;
            root = child;
        }
    }
}
