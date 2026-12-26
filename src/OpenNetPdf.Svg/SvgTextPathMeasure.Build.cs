namespace OpenNetPdf;

internal sealed partial class SvgTextPathMeasure
{
    private readonly List<Piece> pieces;
    private readonly List<Gap> gaps;
    private readonly double totalLength, tolerance;
    private SvgTextPathMeasure(List<Piece> pieces, List<Gap> gaps, double totalLength, double tolerance)
    { this.pieces = pieces; this.gaps = gaps; this.totalLength = totalLength; this.tolerance = tolerance; }
    internal partial double TotalLength { get => totalLength; }

    internal static partial SvgTextPathMeasure Build(IReadOnlyList<SvgNativeCommand> geometry,
        SvgImportBudget budget, double scaleBound)
    {
        budget.Work(16);
        if (!double.IsFinite(scaleBound) || scaleBound < 1) throw budget.Unsupported("SvgGeometryScaleBound");
        double tolerance = PositionTolerance / scaleBound;
        double allowance = Math.Max(0, Down(tolerance / (64 * Math.Max(1L, geometry.Count)), budget));
        if (allowance <= 0) throw budget.Limit("MaxTextPathPrecision");
        long requestedCapacity = (long)budget.Options.MaxDepth + budget.Options.MaxReferenceDepth + 8;
        if (requestedCapacity > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
        int capacity = checked((int)requestedCapacity);
        long matrixStorage = 64L + 112L * capacity;
        budget.Reserve(8192); bool matrixReserved = false, headersReserved = false, delivered = false;
        List<Piece>? result = null; List<Gap>? gaps = null;
        try
        {
            budget.Reserve(matrixStorage); matrixReserved = true; budget.Work(2L * capacity);
            var matrices = new MatrixState[capacity]; int matrixDepth = 0; Matrix matrix = Matrix.Identity;
            long identity = 0, matrixIdentity = 0, nextMatrixIdentity = 0;
            budget.Reserve(128); headersReserved = true; result = new List<Piece>(); gaps = new List<Gap>();
            budget.Work(66); var stack = new Frame[33];
            Point current = default, start = default, previousEnd = default;
            Origin currentOrigin = default, startOrigin = default;
            bool hasCurrent = false, newSubpath = false, hasPrevious = false;
            double lower = 0, upper = 0;
            foreach (var command in geometry)
            {
                budget.Work(16);
                switch (command.Verb)
                {
                    case SvgNativeVerb.Save:
                        if (matrixDepth == capacity) throw budget.Limit("MaxDepth");
                        matrices[matrixDepth++] = new(matrix, matrixIdentity); break;
                    case SvgNativeVerb.Restore:
                        if (matrixDepth == 0) throw budget.Malformed("SvgTextPathState");
                        var restored = matrices[--matrixDepth]; matrix = restored.Matrix; matrixIdentity = restored.Identity;
                        matrices[matrixDepth] = default; break;
                    case SvgNativeVerb.Transform: matrix = Concat(matrix, command, budget); matrixIdentity = ++nextMatrixIdentity; break;
                    case SvgNativeVerb.Move:
                        current = start = Map(command.X, command.Y);
                        currentOrigin = startOrigin = new(command.X, command.Y, matrixIdentity);
                        hasCurrent = true; newSubpath = true; break;
                    case SvgNativeVerb.Line:
                        if (!hasCurrent) throw budget.Malformed("SvgTextPathCurrentPoint");
                        Point end = Map(command.X, command.Y);
                        AddCurve(new(current, current, end, end), true); current = end; currentOrigin = new(command.X, command.Y, matrixIdentity); break;
                    case SvgNativeVerb.Cubic:
                        if (!hasCurrent) throw budget.Malformed("SvgTextPathCurrentPoint");
                        Point first = Map(command.X, command.Y);
                        Point second = Map(command.X2, command.Y2);
                        Point last = Map(command.X3, command.Y3);
                        AddCurve(new(current, first, second, last), false); current = last; currentOrigin = new(command.X3, command.Y3, matrixIdentity); break;
                    case SvgNativeVerb.Close:
                        if (!hasCurrent) throw budget.Malformed("SvgTextPathCurrentPoint");
                        AddCurve(new(current, current, start, start), true); current = start; currentOrigin = startOrigin; break;
                    default: throw budget.Malformed("SvgTextPathGeometry");
                }
            }
            if (matrixDepth != 0) throw budget.Malformed("SvgTextPathState");
            budget.Work(1);
            if (upper - lower > tolerance / 16) throw budget.Limit("MaxTextPathPrecision");
            double total = lower / 2 + upper / 2;
            budget.Reserve(128);
            SvgTextPathMeasure measure;
            try { measure = new(result!, gaps!, total, tolerance); }
            catch { budget.Release(128); throw; }
            delivered = true; return measure;

            Point Map(decimal x, decimal y)
            {
                if (hasCurrent && currentOrigin == new Origin(x, y, matrixIdentity)) return current;
                return Transform(matrix, x, y, ++identity, budget);
            }

            void AddCurve(Cubic curve, bool line)
            {
                if (Same(curve.A, curve.B) && Same(curve.A, curve.C) && Same(curve.A, curve.D)) return;
                if (newSubpath && hasPrevious)
                {
                    Grow(gaps!, 32, budget); gaps!.Add(new(lower, upper));
                }
                newSubpath = false;
                // A private fixed DFS stack permits depth32 without recursion.
                // The source curve's error allowance is divided among its leaves.
                int count = 0; stack[count++] = new(curve, 0, allowance, line);
                while (count != 0)
                {
                    budget.Work(8); Frame frame = stack[--count]; stack[count] = default;
                    LengthRange length = Length(frame.Curve, frame.Line, budget);
                    if (length.High - length.Low <= frame.Allowance)
                    {
                        if (length.High == 0) continue;
                        double nextLow = SumDown(lower, length.Low, budget), nextHigh = SumUp(upper, length.High, budget);
                        if (nextHigh - nextLow > tolerance / 16) throw budget.Limit("MaxTextPathPrecision");
                        Grow(result!, 224, budget);
                        result!.Add(new(frame.Curve, lower, upper, nextLow, nextHigh, frame.Line));
                        lower = nextLow; upper = nextHigh;
                    }
                    else
                    {
                        if (frame.Depth == 32) throw budget.Limit("MaxTextPathSubdivisionDepth");
                        Split(frame.Curve, ref identity, budget, out Cubic left, out Cubic right);
                        double half = Math.Max(0, Down(frame.Allowance / 2, budget));
                        if (half == 0) throw budget.Limit("MaxTextPathPrecision");
                        stack[count++] = new(right, frame.Depth + 1, half, frame.Line);
                        stack[count++] = new(left, frame.Depth + 1, half, frame.Line);
                    }
                }
                previousEnd = curve.D; hasPrevious = true;
            }
        }
        finally
        {
            if (!delivered)
            {
                result?.Clear(); gaps?.Clear();
                if (result is not null && result.Capacity != 0) budget.Release(64L + 224L * result.Capacity);
                if (gaps is not null && gaps.Capacity != 0) budget.Release(64L + 32L * gaps.Capacity);
                if (headersReserved) budget.Release(128);
            }
            if (matrixReserved) budget.Release(matrixStorage);
            budget.Release(8192);
        }
    }

    private static void Grow<T>(List<T> list, int itemStorage, SvgImportBudget budget)
    {
        budget.Work(1);
        if (list.Count >= budget.Options.MaxPathSegments) throw budget.Limit("MaxPathSegments");
        if (list.Count < list.Capacity) return;
        int next = (int)Math.Min(budget.Options.MaxPathSegments, Math.Max(4L, 2L * list.Capacity));
        long storage = 64L + (long)itemStorage * next, prior = list.Capacity == 0 ? 0 : 64L + (long)itemStorage * list.Capacity;
        budget.Reserve(storage);
        try { budget.Work(list.Count + (long)next); list.Capacity = next; }
        catch { budget.Release(storage); throw; }
        if (prior != 0) budget.Release(prior);
    }
}
