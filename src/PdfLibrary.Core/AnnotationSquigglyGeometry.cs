using System.Numerics;

namespace PdfLibrary;

internal readonly record struct AnnotationSquigglyPoint(double X, double Y);
internal sealed class AnnotationSquigglyPath(AnnotationSquigglyPoint[] owned)
{ internal readonly IReadOnlyList<AnnotationSquigglyPoint> Points = Array.AsReadOnly(owned); }
internal sealed class AnnotationSquigglyGeometryPlan(AnnotationQuadGeometryPlan geometry,
    double strokeWidth, AnnotationSquigglyPath[] owned, long emittedPoints)
{
    internal readonly AnnotationQuadGeometryPlan Geometry = geometry;
    internal readonly double StrokeWidth = strokeWidth;
    internal readonly IReadOnlyList<AnnotationSquigglyPath> Paths = Array.AsReadOnly(owned);
    internal readonly long EmittedPoints = emittedPoints;
}

internal static class AnnotationSquigglyGeometry
{
    internal const long StrokeBoundsScratchStorage = 65_536;
    private readonly record struct Baseline(double Length, double UnitX, double UnitY, int Segments);

    // Points includes both the shared quad metadata and expanded AP vertices.
    // The owner must not charge those expanded vertices a second time.
    internal static AnnotationSquigglyGeometryPlan CaptureAuthoring(PdfPageBox rectangle,
        IReadOnlyList<PdfAnnotationQuad> quads, decimal strokeWidth, decimal amplitude, decimal wavelength,
        Action<long> reserve, Action<long> release, Action<long> work, Action<long> points, Func<string, Exception> limit)
    {
        if (strokeWidth is <= 0 or > 1000 || amplitude <= 0 || wavelength <= 0)
            throw new ArgumentOutOfRangeException("annotation", "Squiggly parameters must be positive; stroke width must not exceed 1000.");
        var geometry = AnnotationMarkupQuadGeometry.CaptureAuthoring(rectangle, quads, reserve, release, work, points);
        double stroke = (double)strokeWidth, height = (double)amplitude, halfWave = (double)wavelength / 2;
        long baselineStorage = checked(96L + 32L * geometry.Quads.Count);
        reserve(baselineStorage); work(2L * geometry.Quads.Count); var baselines = new Baseline[geometry.Quads.Count];
        try
        {
            long total = 0;
            for (int i = 0; i < baselines.Length; i++)
            {
                work(32); var q = geometry.Quads[i]; double dx = q.P2.X - q.P1.X, dy = q.P2.Y - q.P1.Y;
                double scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (!double.IsFinite(scale) || scale <= 0) throw Bad();
                double x = dx / scale, y = dy / scale, length = scale * Math.Sqrt(x * x + y * y);
                if (!double.IsFinite(length) || length <= 0) throw Bad();
                double expansion = Math.Max(1, Math.Ceiling(length / halfWave));
                // Every configured point ceiling is an Int32 and the quad's
                // metadata already consumes points, so this exceeds any ceiling.
                if (!double.IsFinite(expansion) || expansion > int.MaxValue - 2) throw limit("MaxAnnotationPoints");
                int count = (int)expansion;
                if (count * halfWave < length) count = checked(count + 1);
                if (count > 1 && (count - 1) * halfWave >= length) count--;
                total = checked(total + count + 1L);
                baselines[i] = new(length, dx / length, dy / length, count);
            }
            points(total); // Entire expansion admitted before any vertex array.
            reserve(checked(256L + 8L * baselines.Length)); work(baselines.Length);
            var paths = new AnnotationSquigglyPath[baselines.Length];
            reserve(StrokeBoundsScratchStorage);
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    work(1); var q = geometry.Quads[i]; var baseline = baselines[i]; int count = checked(baseline.Segments + 1);
                    if (count > Array.MaxLength) throw limit("MaxAccountedStorageBytes");
                    reserve(checked(96L + 16L * count)); work(count); var vertices = new AnnotationSquigglyPoint[count];
                    vertices[0] = new(q.P1.X, q.P1.Y);
                    for (int at = 1; at < count; at++)
                    {
                        work(32); bool final = at == count - 1;
                        double phase = final ? (baseline.Length - (at - 1) * halfWave) / halfWave : 1;
                        if (!double.IsFinite(phase) || phase < 0 || phase > 1) throw Bad();
                        double offset = height * ((at & 1) == 1 ? phase : 1 - phase);
                        double fraction = final ? 1 : at * halfWave / baseline.Length;
                        double baseX = final ? q.P2.X : q.P1.X + (q.P2.X - q.P1.X) * fraction;
                        double baseY = final ? q.P2.Y : q.P1.Y + (q.P2.Y - q.P1.Y) * fraction;
                        // Positive RIGHT-normal displacement stays under P1->P2.
                        var vertex = new AnnotationSquigglyPoint(baseX + baseline.UnitY * offset, baseY - baseline.UnitX * offset);
                        if (!Coordinate(vertex.X) || !Coordinate(vertex.Y)) throw Bad();
                        Fits(vertices[at - 1], vertex); vertices[at] = vertex;
                    }
                    reserve(128); paths[i] = new(vertices);
                }
            }
            finally { release(StrokeBoundsScratchStorage); }
            reserve(128); return new(geometry, stroke, paths, total);
        }
        finally { Array.Clear(baselines); release(baselineStorage); }

        // Exact dyadic fit of each emitted butt-stroked segment. A bevel join
        // lies in the convex hull of its adjacent segment offsets and vertex;
        // all of that hull stays in the convex rectangular BBox. No miter spike.
        void Fits(AnnotationSquigglyPoint first, AnnotationSquigglyPoint second)
        {
            var x1 = Exact(first.X); var y1 = Exact(first.Y); var x2 = Exact(second.X); var y2 = Exact(second.Y);
            work(1024); var dx = x2 - x1; work(1024); var dy = y2 - y1;
            work(1024); var dx2 = dx * dx; work(1024); var dy2 = dy * dy;
            work(1024); var length2 = dx2 + dy2; if (length2.IsZero) throw Bad();
            var w = Exact(stroke); work(1024); var w2 = w * w;
            work(1024); var needX = w2 * dy2; work(1024); var needY = w2 * dx2;
            var minX = Exact(geometry.LocalLeft); var minY = Exact(geometry.LocalBottom);
            var maxX = Exact(geometry.LocalRight); var maxY = Exact(geometry.LocalTop);
            work(1024); var left1 = x1 - minX; Margin(left1, needX);
            work(1024); var left2 = x2 - minX; Margin(left2, needX);
            work(1024); var right1 = maxX - x1; Margin(right1, needX);
            work(1024); var right2 = maxX - x2; Margin(right2, needX);
            work(1024); var bottom1 = y1 - minY; Margin(bottom1, needY);
            work(1024); var bottom2 = y2 - minY; Margin(bottom2, needY);
            work(1024); var top1 = maxY - y1; Margin(top1, needY);
            work(1024); var top2 = maxY - y2; Margin(top2, needY);
            void Margin(BigInteger gap, BigInteger required)
            {
                if (gap.Sign < 0) throw Bad();
                work(1024); var square = gap * gap; work(1024); var available = square * length2;
                work(1024); if ((available << 2) < required) throw Bad();
            }
        }
        BigInteger Exact(double value)
        {
            work(128); ulong bits = BitConverter.DoubleToUInt64Bits(value), fraction = bits & 0x000f_ffff_ffff_ffffUL;
            int exponent = (int)((bits >> 52) & 2047);
            BigInteger result = exponent == 0 ? new BigInteger(fraction) : new BigInteger(fraction | (1UL << 52)) << (exponent - 1);
            return (bits >> 63) == 0 ? result : -result;
        }
    }
    private static bool Coordinate(double value) => double.IsFinite(value) && value is >= -1_000_000 and <= 1_000_000;
    private static ArgumentException Bad() => new("The finite squiggly path and its complete stroke must fit the annotation rectangle.", "annotation");
}
