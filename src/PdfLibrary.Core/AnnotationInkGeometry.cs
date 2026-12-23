using System.Numerics;

namespace PdfLibrary;

internal sealed class AnnotationInkGeometryPlan(PdfPageBox rectangle,
    IReadOnlyList<PdfAnnotationPoint>[] owned, PdfAnnotationBorder border, long pointCount)
{
    internal readonly PdfPageBox Rectangle = rectangle;
    internal readonly IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> Strokes = Array.AsReadOnly(owned);
    internal readonly PdfAnnotationBorder Border = border;
    internal readonly long PointCount = pointCount;
}

internal static class AnnotationInkGeometry
{
    internal const long BoundsScratchStorage = 8192;

    internal static AnnotationInkGeometryPlan CaptureAuthoring(PdfPageBox rectangle,
        IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> strokes, PdfAnnotationBorder border,
        Action<long> reserve, Action<long> release, Action<long> work, Action<long> points)
    {
        ArgumentNullException.ThrowIfNull(rectangle); ArgumentNullException.ThrowIfNull(strokes);
        ArgumentNullException.ThrowIfNull(border);
        if (!Coordinate(rectangle.Left) || !Coordinate(rectangle.Bottom) || !Coordinate(rectangle.Right) ||
            !Coordinate(rectangle.Top) || rectangle.Left >= rectangle.Right || rectangle.Bottom >= rectangle.Top)
            throw Bad();
        if (border.Style is not (PdfAnnotationBorderStyle.Solid or PdfAnnotationBorderStyle.Dashed))
            throw new ArgumentException("Ink authoring requires a solid or dashed border.", "annotation");
        int count = strokes.Count;
        if (count <= 0 || count > Array.MaxLength) throw Bad();
        reserve(checked(256L + 8L * count)); work(count);
        var captured = new IReadOnlyList<PdfAnnotationPoint>[count];
        var ownedBorder = CopyBorder(border, reserve, work);
        double halfWidth = (double)ownedBorder.Width / 2; long total = 0;
        reserve(BoundsScratchStorage);
        try
        {
            for (int i = 0; i < count; i++)
            {
                work(1); var stroke = strokes[i]; if (stroke is null) throw Bad();
                int length = stroke.Count; if (length < 2 || length > Array.MaxLength) throw Bad();
                points(length); total = checked(total + length);
                reserve(checked(64L + 40L * length)); work(length);
                var copy = new PdfAnnotationPoint[length];
                for (int j = 0; j < length; j++)
                {
                    work(1); var point = stroke[j];
                    if (point is null || !Coordinate(point.X) || !Coordinate(point.Y)) throw Bad();
                    // A polyline with round caps/joins stays within the union of
                    // these endpoint disks and their connecting swept disks.
                    Fits(point.X, rectangle.Left, rectangle.Right);
                    Fits(point.Y, rectangle.Bottom, rectangle.Top);
                    copy[j] = new(point.X, point.Y);
                }
                captured[i] = Array.AsReadOnly(copy);
            }
        }
        finally { release(BoundsScratchStorage); }
        reserve(128); return new(rectangle, captured, ownedBorder, total);

        void Fits(double value, double lower, double upper)
        {
            // Certify clear interior cases using an outward-rounded subtraction
            // bound. Only a boundary case needs exact finite-dyadic comparison.
            work(4); double left = value - lower, right = upper - value;
            if (Math.BitDecrement(left) >= halfWidth && Math.BitDecrement(right) >= halfWidth) return;
            var exact = Exact(value); var radius = Exact(halfWidth);
            work(128); if (exact - Exact(lower) < radius) throw Bad();
            work(128); if (Exact(upper) - exact < radius) throw Bad();
        }

        BigInteger Exact(double value)
        {
            work(128); ulong bits = BitConverter.DoubleToUInt64Bits(value), fraction = bits & 0x000f_ffff_ffff_ffffUL;
            int exponent = (int)((bits >> 52) & 2047);
            BigInteger result = exponent == 0 ? new BigInteger(fraction) : new BigInteger(fraction | (1UL << 52)) << (exponent - 1);
            return (bits >> 63) == 0 ? result : -result;
        }
    }

    internal static IReadOnlyList<PdfAnnotationPoint>[] CaptureNative(IReadOnlyList<double[]> strokes,
        Action<long> reserve, Action<long> work, Action<long> points,
        Func<Exception> malformed, Func<Exception> unsupported)
    {
        int count = strokes.Count;
        if (count == 0) throw unsupported();
        if (count < 0 || count > Array.MaxLength) throw malformed();
        reserve(checked(64L + 8L * count)); work(count);
        var captured = new IReadOnlyList<PdfAnnotationPoint>[count];
        for (int i = 0; i < count; i++)
        {
            work(1); var raw = strokes[i];
            if (raw is null || raw.Length % 2 != 0) throw malformed();
            int length = raw.Length / 2;
            if (length < 2) throw unsupported();
            points(length); reserve(checked(64L + 40L * length)); work(length);
            var copy = new PdfAnnotationPoint[length];
            for (int j = 0; j < length; j++)
            {
                work(1); double x = raw[2 * j], y = raw[2 * j + 1];
                if (!double.IsFinite(x) || !double.IsFinite(y)) throw malformed();
                copy[j] = new(x, y);
            }
            captured[i] = Array.AsReadOnly(copy);
        }
        return captured;
    }

    private static PdfAnnotationBorder CopyBorder(PdfAnnotationBorder border, Action<long> reserve, Action<long> work)
    {
        var dash = border.DashPattern; decimal[]? copy = null;
        reserve(128);
        if(border.Style!=PdfAnnotationBorderStyle.Dashed&&dash is not null)throw Bad();
        if(border.Style==PdfAnnotationBorderStyle.Dashed&&dash is null)
        {reserve(80);work(1);copy=[3];}
        if (dash is not null)
        {
            int count = dash.Count;if(count<=0||count>Array.MaxLength)throw Bad();
            reserve(checked(64L + 16L * count)); work(count); copy = new decimal[count];bool positive=false;
            for (int i = 0; i < count; i++)
            {
                work(1); decimal value = dash[i];
                if (value is < 0 or > 1000) throw Bad();
                copy[i] = value;positive|=value>0;
            }
            if(!positive)throw Bad();
        }
        return new(border.Width, border.Style, copy);
    }

    private static bool Coordinate(double value) => double.IsFinite(value) && value is >= -1_000_000 and <= 1_000_000;
    private static ArgumentException Bad() => new("Ink strokes and their full painted width must fit the annotation rectangle.", "annotation");
}
