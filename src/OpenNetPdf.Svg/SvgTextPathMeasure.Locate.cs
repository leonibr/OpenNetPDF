namespace OpenNetPdf;

internal sealed partial class SvgTextPathMeasure
{
    internal partial SvgTextPathLocation Locate(double distance, SvgImportBudget budget)
    {
        budget.Work(8);
        if (!double.IsFinite(distance)) throw budget.Malformed("SvgTextPathDistance");
        if (pieces.Count == 0 || distance < 0 || distance > totalLength) return new(0, 0, 0, false);

        // Never interpolate a connector across a Move. Near a discontinuity,
        // uncertain cumulative length cannot prove which source subpath owns d.
        int low = 0, high = gaps.Count;
        while (low < high)
        {
            budget.Work(2); int middle = low + (high - low) / 2;
            if (gaps[middle].High < distance) low = middle + 1; else high = middle;
        }
        if (low < gaps.Count)
        {
            Gap gap = gaps[low];
            if (gap.Low != gap.High && distance >= gap.Low && distance <= gap.High)
                throw budget.Limit("MaxTextPathPrecision");
        }

        low = 0; high = pieces.Count;
        // Strictly greater chooses the following segment at shared cumulative
        // distances. The final endpoint belongs to the final segment.
        while (low < high)
        {
            budget.Work(2); int middle = low + (high - low) / 2;
            if (pieces[middle].End <= distance) low = middle + 1; else high = middle;
        }
        int index = Math.Min(low, pieces.Count - 1); Piece piece = pieces[index];
        if (distance == 0) return Endpoint(pieces[0], false, budget);
        if (distance == totalLength) return Endpoint(pieces[^1], true, budget);
        if (distance == piece.StartLow && piece.StartLow == piece.StartHigh) return Endpoint(piece, false, budget);

        Cubic curve = piece.Curve;
        long identity = long.MinValue;
        double prefixLow = piece.StartLow, prefixHigh = piece.StartHigh;
        for (int depth = 0; depth < 32; depth++)
        {
            budget.Work(16);
            Split(curve, ref identity, budget, out Cubic left, out Cubic right);
            LengthRange leftLength = Length(left, piece.Line, budget);
            double cutLow = SumDown(prefixLow, leftLength.Low, budget), cutHigh = SumUp(prefixHigh, leftLength.High, budget);
            double arcError = Up(Math.Max(Math.Abs(distance - cutLow), Math.Abs(distance - cutHigh)), budget);
            double positionError = Up(arcError + PositionError(left.D, budget), budget);
            if (positionError <= tolerance)
                return Location(left.D, Tangent(curve, left, right, piece.Line, budget), budget);
            if (distance < cutLow) curve = left;
            else if (distance > cutHigh) { curve = right; prefixLow = cutLow; prefixHigh = cutHigh; }
            else throw budget.Limit("MaxTextPathPrecision");
        }
        throw budget.Limit("MaxTextPathSubdivisionDepth");
    }

    private SvgTextPathLocation Endpoint(Piece piece, bool end, SvgImportBudget budget)
    {
        Point point = end ? piece.Curve.D : piece.Curve.A;
        if (PositionError(point, budget) > tolerance) throw budget.Limit("MaxTextPathPrecision");
        budget.Work(32);
        double x = 0, y = 0;
        if (end)
        {
            Difference(piece.Curve.D, piece.Curve.C);
            if (x == 0 && y == 0) Difference(piece.Curve.D, piece.Curve.B);
            if (x == 0 && y == 0) Difference(piece.Curve.D, piece.Curve.A);
        }
        else
        {
            Difference(piece.Curve.B, piece.Curve.A);
            if (x == 0 && y == 0) Difference(piece.Curve.C, piece.Curve.A);
            if (x == 0 && y == 0) Difference(piece.Curve.D, piece.Curve.A);
        }
        return Location(point, Angle(x, y, budget), budget);
        void Difference(Point a, Point z) { x = a.CenterX - z.CenterX; y = a.CenterY - z.CenterY; }
    }

    private static double Tangent(Cubic curve, Cubic left, Cubic right, bool line, SvgImportBudget budget)
    {
        budget.Work(64);
        double x = line ? curve.D.CenterX - curve.A.CenterX : right.B.CenterX - left.C.CenterX;
        double y = line ? curve.D.CenterY - curve.A.CenterY : right.B.CenterY - left.C.CenterY;
        if (x == 0 && y == 0)
        {
            // First nonzero forward Taylor derivative at the actual midpoint.
            // At final endpoints Endpoint instead takes the incoming limit.
            x = curve.A.CenterX - curve.B.CenterX - curve.C.CenterX + curve.D.CenterX;
            y = curve.A.CenterY - curve.B.CenterY - curve.C.CenterY + curve.D.CenterY;
            if (x == 0 && y == 0)
            {
                x = curve.D.CenterX - 3 * curve.C.CenterX + 3 * curve.B.CenterX - curve.A.CenterX;
                y = curve.D.CenterY - 3 * curve.C.CenterY + 3 * curve.B.CenterY - curve.A.CenterY;
            }
        }
        return Angle(x, y, budget);
    }
    private static double Angle(double x, double y, SvgImportBudget budget)
    {
        budget.Work(8);
        if (!double.IsFinite(x) || !double.IsFinite(y) || x == 0 && y == 0)
            throw budget.Limit("MaxTextPathPrecision");
        double angle = Math.Atan2(y, x) * (180 / Math.PI); budget.Check();
        if (!double.IsFinite(angle)) throw budget.Limit("MaxTextPathPrecision");
        return angle;
    }
    private static SvgTextPathLocation Location(Point point, double angle, SvgImportBudget budget)
    {
        budget.Work(4);
        return new(point.CenterX, point.CenterY, angle, true);
    }
}
