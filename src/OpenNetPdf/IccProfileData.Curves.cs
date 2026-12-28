namespace OpenNetPdf;

internal static partial class IccProfileData
{
    private sealed partial class Reader
    {
        private bool ParametricCurve(Tag tag, int function, ReadOnlySpan<int> p)
        {
            const long unit = 65536;
            budget.Work(48);
            var gamma = p[0];
            if (function == 0)
            {
                if (gamma < 0) throw budget.Unsupported(tag.Offset);
                return gamma > 0;
            }

            long minimum, maximum;
            var a = (long)p[1]; var b = (long)p[2];
            var powerActive = true;
            var powerOnly = false;
            if (function is 1 or 2)
            {
                if (a == 0) throw budget.Unsupported(tag.Offset + 16);
                // Compare -b/a with 0 and 1 without rounding a rational split.
                var denominator = Math.Abs(a);
                var threshold = a > 0 ? -b : b;
                powerActive = threshold <= denominator;
                powerOnly = threshold <= 0;
                var start = powerOnly ? b : 0;
                minimum = Math.Min(start, a + b);
                maximum = Math.Max(start, a + b);
            }
            else
            {
                var split = (long)p[4];
                powerActive = split <= unit;
                powerOnly = split <= 0;
                // Fixed-point endpoints are exact, including the inclusive split.
                var start = a * Math.Max(0, split) + b * unit;
                var end = (a + b) * unit;
                minimum = Math.Min(start, end); maximum = Math.Max(start, end);
            }
            if (powerActive && gamma != 0)
            {
                if (minimum < 0 && gamma % unit != 0
                    || gamma < 0 && minimum <= 0 && maximum >= 0)
                    throw budget.Unsupported(tag.Offset);
            }

            // For non-unit exponents an exact join/clipping proof may require
            // more arithmetic than this selected native admission model supplies.
            // Keep the valid forward descriptor; never guess inverse eligibility.
            if (!powerActive) return function is 3 or 4 && p[3] != 0
                && LinearRange(p[3] / (decimal)unit, function == 4 ? p[6] / (decimal)unit : 0, 0, 1);
            if (gamma != unit) return false;
            var slope = a / (decimal)unit;
            var offset = b / (decimal)unit + (function == 2 ? p[3] / (decimal)unit
                : function == 4 ? p[5] / (decimal)unit : 0);
            if (powerOnly) return LinearRange(slope, offset, 0, 1);
            // Types 1/2 have a constant interval below the threshold.
            if (function is 1 or 2) return false;
            var d = p[4] / (decimal)unit;
            var lowerSlope = p[3] / (decimal)unit;
            var lowerOffset = function == 4 ? p[6] / (decimal)unit : 0;
            if (d == 1)
                return LinearRange(lowerSlope, lowerOffset, 0, 1)
                    && decimal.Clamp(slope + offset, 0, 1) == decimal.Clamp(lowerSlope + lowerOffset, 0, 1);
            return slope != 0 && lowerSlope != 0 && Math.Sign(slope) == Math.Sign(lowerSlope)
                && LinearRange(lowerSlope, lowerOffset, 0, d)
                && LinearRange(slope, offset, d, 1)
                && lowerSlope * d + lowerOffset == slope * d + offset;
        }

        // A nonconstant affine branch has no positive-length clipping plateau
        // exactly when both endpoint values lie in the closed unit interval.
        private static bool LinearRange(decimal slope, decimal offset, decimal start, decimal end)
        {
            var first = slope * start + offset; var last = slope * end + offset;
            return slope != 0 && first is >= 0 and <= 1 && last is >= 0 and <= 1;
        }
    }
}
