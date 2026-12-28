using System.Numerics;

namespace OpenNetPdf;

internal readonly record struct AnnotationUnderlineSegment(double X1, double Y1, double X2, double Y2);
internal sealed class AnnotationUnderlineGeometryPlan(AnnotationQuadGeometryPlan quads,
    double strokeWidth, AnnotationUnderlineSegment[] owned)
{
    internal readonly AnnotationQuadGeometryPlan Geometry = quads;
    internal readonly double StrokeWidth = strokeWidth;
    internal readonly IReadOnlyList<AnnotationUnderlineSegment> Segments = Array.AsReadOnly(owned);
}

internal static class AnnotationUnderlineGeometry
{
    internal const long StrokeBoundsScratchStorage = 65_536;

    internal static AnnotationUnderlineGeometryPlan CaptureAuthoring(PdfPageBox rectangle,
        IReadOnlyList<PdfAnnotationQuad> quads, decimal strokeWidth, Action<long> reserve,
        Action<long> release, Action<long> work, Action<long> points)
    {
        if (strokeWidth is <= 0 or > 1000) throw new ArgumentOutOfRangeException("annotation", "Underline width must be positive and at most 1000.");
        var geometry = AnnotationMarkupQuadGeometry.CaptureAuthoring(rectangle, quads, reserve, release, work, points);
        double stroke = (double)strokeWidth;
        reserve(checked(256L + 32L * geometry.Quads.Count)); work(geometry.Quads.Count);
        var lines = new AnnotationUnderlineSegment[geometry.Quads.Count];
        reserve(StrokeBoundsScratchStorage);
        try
        {
            for (int i = 0; i < lines.Length; i++)
            {
                work(8); var q = geometry.Quads[i];
                var line = new AnnotationUnderlineSegment(q.P1.X - geometry.OriginX, q.P1.Y - geometry.OriginY,
                    q.P2.X - geometry.OriginX, q.P2.Y - geometry.OriginY);
                Fits(line); lines[i] = line;
            }
        }
        finally { release(StrokeBoundsScratchStorage); }
        reserve(128); return new(geometry, stroke, lines);

        // Exact dyadic comparisons over the finite binary64 operands that the
        // AP emits. Butt caps add only the perpendicular half-width at endpoints.
        // Squaring avoids normal-vector/sqrt underflow and epsilon admission.
        void Fits(AnnotationUnderlineSegment line)
        {
            var x1 = Exact(line.X1); var y1 = Exact(line.Y1); var x2 = Exact(line.X2); var y2 = Exact(line.Y2);
            work(1024); var dx = x2 - x1; work(1024); var dy = y2 - y1;
            work(1024); var dx2 = dx * dx; work(1024); var dy2 = dy * dy;
            work(1024); var length2 = dx2 + dy2;
            if (length2.IsZero) throw Bad();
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
                work(1024); var square = gap * gap;
                work(1024); var available = square * length2;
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

    private static ArgumentException Bad() => new("The complete butt-stroked underline must fit its annotation rectangle.", "annotation");
}
