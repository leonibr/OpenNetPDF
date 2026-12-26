using System.Numerics;

namespace OpenNetPdf;

internal sealed class AnnotationLinkGeometryPlan(AnnotationShapeGeometryPlan shape,
    PdfAnnotationBorder border, PdfAnnotationPoint[] outer, PdfAnnotationPoint[] inner)
{
    internal readonly AnnotationShapeGeometryPlan Shape = shape;
    internal readonly PdfAnnotationBorder Border = border;
    internal readonly IReadOnlyList<PdfAnnotationPoint> Outer = Array.AsReadOnly(outer);
    internal readonly IReadOnlyList<PdfAnnotationPoint> Inner = Array.AsReadOnly(inner);
}

internal static class AnnotationLinkGeometry
{
    internal static AnnotationLinkGeometryPlan CaptureAuthoring(PdfPageBox rectangle,
        PdfAnnotationBorder border, Action<long> reserve, Action<long> release,
        Action<long> work, Action<long> points)
    {
        if (border is null || !Enum.IsDefined(border.Style)) throw Bad();
        if (border.Style != PdfAnnotationBorderStyle.Dashed && border.DashPattern is not null) throw Bad();
        bool simple = border.Style is PdfAnnotationBorderStyle.Solid or PdfAnnotationBorderStyle.Dashed;
        // Reuse the real rectangle/stroke proof and funded dash capture. Non-line
        // styles still need this minimum safe half-width inset before their own geometry.
        var shapeBorder = border;
        if (!simple) { reserve(128); shapeBorder = new(border.Width); }
        var shape = AnnotationShapeGeometry.CaptureAuthoring(rectangle, shapeBorder, false,
            reserve, release, work, points);
        reserve(256);
        var captured = simple ? shape.Border : new PdfAnnotationBorder(shape.Border.Width, border.Style);
        if (border.Width == 0 || border.Style is not(PdfAnnotationBorderStyle.Beveled or PdfAnnotationBorderStyle.Inset))
            return new(shape, captured, [], []);

        points(8); reserve(768);
        reserve(AnnotationShapeGeometry.BoundsScratchStorage);
        try
        {
            double width = (double)captured.Width;
            var rect = shape.Rectangle;
            double left = Inset(rect.Left, true), right = Inset(rect.Right, false);
            double bottom = Inset(rect.Bottom, true), top = Inset(rect.Top, false);
            if (left >= right || bottom >= top) throw Bad();
            PdfAnnotationPoint[] outer = [new(rect.Left, rect.Bottom), new(rect.Right, rect.Bottom),
                new(rect.Right, rect.Top), new(rect.Left, rect.Top)];
            PdfAnnotationPoint[] inner = [new(left, bottom), new(right, bottom), new(right, top), new(left, top)];
            return new(shape, captured, outer, inner);

            double Inset(double edge, bool lower)
            {
                work(8); double value = lower ? edge + width : edge - width;
                var ideal = lower ? Exact(edge) + Exact(width) : Exact(edge) - Exact(width);
                var actual = Exact(value);
                if (lower ? actual < ideal : actual > ideal)
                    value = lower ? Math.BitIncrement(value) : Math.BitDecrement(value);
                if (!double.IsFinite(value) || value is < -1_000_000 or > 1_000_000) throw Bad();
                return value;
            }

            BigInteger Exact(double value)
            {
                work(128);
                ulong bits = BitConverter.DoubleToUInt64Bits(value);
                ulong fraction = bits & 0x000f_ffff_ffff_ffffUL;
                int exponent = (int)((bits >> 52) & 2047);
                BigInteger result = exponent == 0 ? new BigInteger(fraction)
                    : new BigInteger(fraction | (1UL << 52)) << (exponent - 1);
                return (bits >> 63) == 0 ? result : -result;
            }
        }
        finally { release(AnnotationShapeGeometry.BoundsScratchStorage); }
    }

    private static ArgumentException Bad() => new("A valid link border must fit completely inside its rectangle.", "annotation");
}
