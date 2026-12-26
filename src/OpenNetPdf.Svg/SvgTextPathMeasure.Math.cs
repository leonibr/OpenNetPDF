namespace OpenNetPdf;

internal sealed partial class SvgTextPathMeasure
{
    // Outward intervals include decimal->binary conversion, affine products,
    // de Casteljau rounding and chord/control-polygon length arithmetic.
    private readonly record struct Bound(double Low, double High)
    {
        internal double Center => Low / 2 + High / 2;
        internal static Bound Exact(double x) => new(x, x);
    }
    private readonly record struct Point(Bound X, Bound Y, long Identity)
    {
        internal double CenterX => X.Center;
        internal double CenterY => Y.Center;
    }
    private readonly record struct Cubic(Point A, Point B, Point C, Point D);
    private readonly record struct Matrix(Bound A, Bound B, Bound C, Bound D, Bound E, Bound F)
    {
        internal static Matrix Identity => new(Bound.Exact(1), Bound.Exact(0), Bound.Exact(0), Bound.Exact(1), Bound.Exact(0), Bound.Exact(0));
    }
    private readonly record struct MatrixState(Matrix Matrix, long Identity);
    private readonly record struct Origin(decimal X, decimal Y, long Matrix);
    private readonly record struct LengthRange(double Low, double High);
    private readonly record struct Piece(Cubic Curve, double StartLow, double StartHigh, double EndLow, double EndHigh, bool Line)
    {
        internal double End => EndLow / 2 + EndHigh / 2;
    }
    private readonly record struct Gap(double Low, double High);
    private readonly record struct Frame(Cubic Curve, int Depth, double Allowance, bool Line);

    private static double Down(double value, SvgImportBudget b)
    {
        if (!double.IsFinite(value)) throw b.Limit("MaxTextPathPrecision");
        double result = Math.BitDecrement(value);
        if (!double.IsFinite(result)) throw b.Limit("MaxTextPathPrecision");
        return result;
    }
    private static double Up(double value, SvgImportBudget b)
    {
        if (!double.IsFinite(value)) throw b.Limit("MaxTextPathPrecision");
        double result = Math.BitIncrement(value);
        if (!double.IsFinite(result)) throw b.Limit("MaxTextPathPrecision");
        return result;
    }
    private static Bound Add(Bound a, Bound z, SvgImportBudget b)
    {
        if (a == Bound.Exact(0)) return z;
        if (z == Bound.Exact(0)) return a;
        if (a.Low == a.High && z.Low == z.High && a.Low == -z.Low) return Bound.Exact(0);
        return new(Down(a.Low + z.Low, b), Up(a.High + z.High, b));
    }
    private static Bound Subtract(Bound a, Bound z, SvgImportBudget b) => Add(a, new(-z.High, -z.Low), b);
    private static Bound Multiply(Bound a, Bound z, SvgImportBudget b)
    {
        if (a == Bound.Exact(0) || z == Bound.Exact(0)) return Bound.Exact(0);
        if (a == Bound.Exact(1)) return z;
        if (z == Bound.Exact(1)) return a;
        double p = a.Low * z.Low, q = a.Low * z.High, r = a.High * z.Low, s = a.High * z.High;
        return new(Down(Math.Min(Math.Min(p, q), Math.Min(r, s)), b), Up(Math.Max(Math.Max(p, q), Math.Max(r, s)), b));
    }
    private static Bound Number(decimal value, SvgImportBudget b)
    {
        b.Work(8); double x = (double)value;
        if (!double.IsFinite(x) || Math.Abs(x) > 1000000) throw b.Unsupported("SvgCoordinateRange");
        return value == decimal.Truncate(value) ? Bound.Exact(x) : new(Down(x, b), Up(x, b));
    }
    private static Point Transform(Matrix m, decimal x, decimal y, long identity, SvgImportBudget b)
    {
        b.Work(96); Bound px = Number(x, b), py = Number(y, b);
        var result = new Point(Add(Add(Multiply(m.A, px, b), Multiply(m.C, py, b), b), m.E, b),
            Add(Add(Multiply(m.B, px, b), Multiply(m.D, py, b), b), m.F, b), identity);
        if (Math.Abs(result.CenterX) > 1000000 || Math.Abs(result.CenterY) > 1000000)
            throw b.Unsupported("SvgCoordinateRange");
        return result;
    }
    private static Matrix Concat(Matrix m, SvgNativeCommand command, SvgImportBudget b)
    {
        b.Work(256);
        var n = new Matrix(Number(command.X, b), Number(command.Y, b), Number(command.X2, b),
            Number(command.Y2, b), Number(command.X3, b), Number(command.Y3, b));
        return new(Add(Multiply(m.A, n.A, b), Multiply(m.C, n.B, b), b),
            Add(Multiply(m.B, n.A, b), Multiply(m.D, n.B, b), b),
            Add(Multiply(m.A, n.C, b), Multiply(m.C, n.D, b), b),
            Add(Multiply(m.B, n.C, b), Multiply(m.D, n.D, b), b),
            Add(Add(Multiply(m.A, n.E, b), Multiply(m.C, n.F, b), b), m.E, b),
            Add(Add(Multiply(m.B, n.E, b), Multiply(m.D, n.F, b), b), m.F, b));
    }
    private static Point Midpoint(Point a, Point z, ref long identity, SvgImportBudget b)
    {
        if (Same(a, z)) return a;
        var half = Bound.Exact(.5);
        return new(Add(Multiply(a.X, half, b), Multiply(z.X, half, b), b),
            Add(Multiply(a.Y, half, b), Multiply(z.Y, half, b), b), ++identity);
    }
    private static void Split(Cubic c, ref long identity, SvgImportBudget b, out Cubic left, out Cubic right)
    {
        b.Work(768); Point ab = Midpoint(c.A, c.B, ref identity, b), bc = Midpoint(c.B, c.C, ref identity, b), cd = Midpoint(c.C, c.D, ref identity, b);
        Point abc = Midpoint(ab, bc, ref identity, b), bcd = Midpoint(bc, cd, ref identity, b), middle = Midpoint(abc, bcd, ref identity, b);
        left = new(c.A, ab, abc, middle); right = new(middle, bcd, cd, c.D);
    }
    private static Bound Absolute(Bound v)
        => new(v.Low <= 0 && v.High >= 0 ? 0 : Math.Min(Math.Abs(v.Low), Math.Abs(v.High)), Math.Max(Math.Abs(v.Low), Math.Abs(v.High)));
    private static LengthRange Distance(Point a, Point z, SvgImportBudget b)
    {
        b.Work(64);
        if (Same(a, z)) return new(0, 0);
        Bound x = Absolute(Subtract(a.X, z.X, b)), y = Absolute(Subtract(a.Y, z.Y, b));
        Bound square = Add(Multiply(x, x, b), Multiply(y, y, b), b);
        return new(Math.Max(0, Down(Math.Sqrt(Math.Max(0, square.Low)), b)), Up(Math.Sqrt(Math.Max(0, square.High)), b));
    }
    private static bool Same(Point a, Point z) => a.Identity == z.Identity
        || a.X.Low == a.X.High && a.Y.Low == a.Y.High && a.X == z.X && a.Y == z.Y;
    private static LengthRange Length(Cubic c, bool line, SvgImportBudget b)
    {
        // Displacement is no longer than arc length. The derivative is a
        // quadratic Bernstein combination of the three control-edge vectors;
        // integrating its norm bounds length by the control-polygon length.
        var chord = Distance(c.A, c.D, b);
        if (line) return chord;
        double polygon = SumUp(Distance(c.A, c.B, b).High, Distance(c.B, c.C, b).High, b);
        polygon = SumUp(polygon, Distance(c.C, c.D, b).High, b);
        return new(chord.Low, Math.Max(chord.Low, polygon));
    }
    private static double SumDown(double a, double z, SvgImportBudget b) => z == 0 ? a : a == 0 ? z : Math.Max(0, Down(a + z, b));
    private static double SumUp(double a, double z, SvgImportBudget b) => z == 0 ? a : a == 0 ? z : Up(a + z, b);
    private static double PositionError(Point point, SvgImportBudget b)
    {
        b.Work(32); double x = Math.Max(point.CenterX - point.X.Low, point.X.High - point.CenterX);
        double y = Math.Max(point.CenterY - point.Y.Low, point.Y.High - point.CenterY);
        return Up(x + y, b); // L1 encloses Euclidean error.
    }
}
