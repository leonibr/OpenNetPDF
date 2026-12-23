using System.Globalization;

namespace PdfLibrary;

internal static class SvgGradientGeometry
{
    internal static SvgGradientPlan Build(SvgGradientInput input, SvgRect objectBounds,
        SvgRect paintBounds, double viewportWidth, double viewportHeight, SvgImportBudget budget)
    {
        budget.Work(16); budget.Reserve(1024);
        try
        {
            var attributes = input.Attributes;
            bool bbox = Choice(attributes, "gradientUnits", "objectBoundingBox", budget) switch
            {
                "objectBoundingBox" => true, "userSpaceOnUse" => false,
                _ => throw budget.Malformed("SvgGradientUnits")
            };
            var spread = Choice(attributes, "spreadMethod", "pad", budget) switch
            {
                "pad" => SvgGradientSpread.Pad, "repeat" => SvgGradientSpread.Repeat,
                "reflect" => SvgGradientSpread.Reflect, _ => throw budget.Malformed("SvgGradientSpread")
            };
            bool linearRgb = Choice(attributes, "color-interpolation", "sRGB", budget) switch
            {
                "sRGB" or "auto" => false, "linearRGB" => true,
                _ => throw budget.Malformed("SvgGradientInterpolation")
            };
            var stops = Stops(input.Stops, budget);
            double width = bbox ? 1 : viewportWidth, height = bbox ? 1 : viewportHeight;
            if (!double.IsFinite(width) || !double.IsFinite(height) || width < 0 || height < 0)
                throw budget.Malformed("SvgGradientViewport");
            double x1, y1, x2, y2, radius = 0;
            if (input.Radial)
            {
                x2 = Length(attributes, "cx", .5 * width, width, budget);
                y2 = Length(attributes, "cy", .5 * height, height, budget);
                double diagonal = Hypot(width, height, budget) / Math.Sqrt(2);
                radius = Length(attributes, "r", .5 * diagonal, diagonal, budget);
                if (radius < 0) throw budget.Malformed("SvgNegativeGradientRadius");
                x1 = Length(attributes, "fx", x2, width, budget);
                y1 = Length(attributes, "fy", y2, height, budget);
                double dx = x1 - x2, dy = y1 - y2, distance = Hypot(dx, dy, budget);
                if (distance > radius && radius > 0)
                {
                    budget.Work(8); x1 = x2 + dx / distance * radius; y1 = y2 + dy / distance * radius;
                }
            }
            else
            {
                x1 = Length(attributes, "x1", 0, width, budget);
                y1 = Length(attributes, "y1", 0, height, budget);
                x2 = Length(attributes, "x2", width, width, budget);
                y2 = Length(attributes, "y2", 0, height, budget);
            }
            SvgPaintTransform transform = Transform(attributes, budget);
            bool emptyBox = bbox && (objectBounds.Empty || objectBounds.Right == objectBounds.Left || objectBounds.Top == objectBounds.Bottom);
            if (bbox && !emptyBox)
                transform = new SvgPaintTransform(objectBounds.Right - objectBounds.Left, 0, 0,
                    objectBounds.Top - objectBounds.Bottom, objectBounds.Left, objectBounds.Bottom).Concat(transform);
            budget.Reserve(128);
            if (stops.Length == 0 || paintBounds.Empty || emptyBox)
                return new(input.Radial, [], [], 1, spread, linearRgb, stops, paintBounds, Empty: true);
            if (stops.Length == 1 || (input.Radial ? radius == 0 : x1 == x2 && y1 == y2))
                return new(input.Radial, [], [], 1, spread, linearRgb, stops, paintBounds, Solid: stops[^1]);

            budget.Reserve(input.Radial ? 160 : 128);
            decimal[] coordinates = input.Radial
                ? [budget.Number(x1), budget.Number(y1), 0, budget.Number(x2), budget.Number(y2), budget.Number(radius)]
                : [budget.Number(x1), budget.Number(y1), budget.Number(x2), budget.Number(y2)];
            decimal[] matrix = transform.Numbers(budget);
            // Coverage is computed from the actual emitted numbers, not from
            // a higher precision transform which the native consumer never sees.
            transform = new((double)matrix[0], (double)matrix[1], (double)matrix[2],
                (double)matrix[3], (double)matrix[4], (double)matrix[5]);
            transform.Inverse(budget);
            decimal start = 0, domain = 1; bool analyticRadial = false;
            if (spread != SvgGradientSpread.Pad)
            {
                if (input.Radial)
                {
                    (domain, analyticRadial) = RadialDomain(coordinates, transform, paintBounds, budget);
                    if (!analyticRadial)
                    {
                        double end = (double)domain;
                        coordinates[3] = budget.Number((double)coordinates[0] + ((double)coordinates[3] - (double)coordinates[0]) * end);
                        coordinates[4] = budget.Number((double)coordinates[1] + ((double)coordinates[4] - (double)coordinates[1]) * end);
                        coordinates[5] = budget.Number((double)coordinates[5] * end);
                    }
                }
                else (start, domain) = LinearDomain(coordinates, transform, paintBounds, budget);
            }
            return new(input.Radial, coordinates, matrix, domain, spread, linearRgb, stops, paintBounds,
                DomainStart: start, RequiresAnalyticRadial: analyticRadial);
        }
        finally { budget.Release(1024); }
    }

    private static SvgColorStop[] Stops(SvgColorStop[] source, SvgImportBudget budget)
    {
        if (source.Length > budget.Options.MaxGradientStops) throw budget.Limit("MaxGradientStops");
        if (source.Length == 0) return [];
        budget.Reserve(64L + 80L * source.Length);
        var result = new SvgColorStop[source.Length]; decimal previous = 0;
        for (int i = 0; i < source.Length; i++)
        {
            budget.Work(8); var stop = source[i];
            decimal offset = Math.Max(previous, Math.Clamp(stop.Offset, 0, 1));
            result[i] = new(offset, Math.Clamp(stop.R, 0, 1), Math.Clamp(stop.G, 0, 1),
                Math.Clamp(stop.B, 0, 1), Math.Clamp(stop.Alpha, 0, 1));
            previous = offset;
        }
        return result;
    }

    private static string Choice(Dictionary<string, string> attributes, string key, string fallback, SvgImportBudget budget)
    {
        budget.Work(1);
        if (!attributes.TryGetValue(key, out string? value)) return fallback;
        budget.Work(value.Length);
        if (value.Length != value.AsSpan().Trim().Length) budget.Reserve(64L + 2L * value.Length);
        return value.Trim();
    }

    private static double Length(Dictionary<string, string> attributes, string key, double fallback,
        double percentBasis, SvgImportBudget budget)
    {
        budget.Work(1); if (!attributes.TryGetValue(key, out string? text)) return fallback;
        budget.Work(text.Length + 16L);
        if (text.Length > budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
        ReadOnlySpan<char> value = text.AsSpan().Trim(); double multiplier = 1;
        if (value.EndsWith("%", StringComparison.Ordinal)) { value = value[..^1]; multiplier = percentBasis / 100; }
        else if (value.Length >= 2 && char.IsLetter(value[^1]))
        {
            var unit = value[^2..]; value = value[..^2];
            multiplier = unit switch
            {
                "px" => 1, "pt" => 96d / 72, "pc" => 16, "in" => 96,
                "cm" => 96d / 2.54, "mm" => 96d / 25.4,
                _ => throw budget.Unsupported("SvgLengthUnits")
            };
        }
        foreach (char character in value)
        {
            budget.Work(1);
            if (char.IsWhiteSpace(character)) throw budget.Malformed("SvgGradientLength");
        }
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            || !double.IsFinite(number)) throw budget.Malformed("SvgGradientLength");
        double result = number * multiplier;
        if (!double.IsFinite(result)) throw budget.Unsupported("SvgCoordinateRange");
        return result;
    }

    private static SvgPaintTransform Transform(Dictionary<string, string> attributes, SvgImportBudget budget)
    {
        if (!attributes.TryGetValue("gradientTransform", out string? text)) return SvgPaintTransform.Identity;
        budget.Reserve(64); var commands = new List<SvgNativeCommand>();
        try
        {
            SvgGeometry.Transform(text, budget, commands);
            var transform = SvgPaintTransform.Identity;
            foreach (var command in commands) { budget.Work(32); transform = transform.Concat(command); }
            return transform;
        }
        finally
        {
            commands.Clear();
            if (commands.Capacity != 0) budget.Release(64L + SvgImportBudget.CommandBytes * commands.Capacity);
            budget.Release(64);
        }
    }

    private static double Hypot(double x, double y, SvgImportBudget budget)
    {
        budget.Work(8); x = Math.Abs(x); y = Math.Abs(y);
        double largest = Math.Max(x, y), smallest = Math.Min(x, y);
        if (!double.IsFinite(largest)) throw budget.Unsupported("SvgCoordinateRange");
        return largest == 0 ? 0 : largest * Math.Sqrt(1 + (smallest / largest) * (smallest / largest));
    }

    private static (decimal End, bool Analytic) RadialDomain(decimal[] coordinates, SvgPaintTransform transform,
        SvgRect bounds, SvgImportBudget budget)
    {
        double fx = (double)coordinates[0], fy = (double)coordinates[1];
        double cx = (double)coordinates[3], cy = (double)coordinates[4], r = (double)coordinates[5];
        double dx = cx - fx, dy = cy - fy;
        double distance = Hypot(dx, dy, budget), gap = r - distance;
        if (r <= 0 || gap < 0) throw budget.Unsupported("SvgGradientCoordinateCollapse");
        double a = gap * (r + distance);
        var inverse = transform.Inverse(budget); double largestParameter = 1;
        for (int i = 0; i < 4; i++)
        {
            budget.Work(16); var point = inverse.Point((i & 1) == 0 ? bounds.Left : bounds.Right,
                (i & 2) == 0 ? bounds.Bottom : bounds.Top);
            double qx = point.X - fx, qy = point.Y - fy;
            if (qx != 0 || qy != 0)
            {
                budget.Work(32);
                double dot = qx * dx + qy * dy, square = qx * qx + qy * qy, t;
                // Tangent nested circles cover only their open half-plane
                // (plus F). Their finite parameter is |P-F|²/(2(P-F).(C-F)).
                if (gap == 0)
                {
                    if (!(dot > 0)) return (1, true);
                    t = square / (2 * dot);
                }
                else
                {
                    double root = Math.Sqrt(dot * dot + a * square);
                    t = dot >= 0 ? square / (root + dot) : (root - dot) / a;
                }
                if (!double.IsFinite(t)) throw budget.Unsupported("SvgCoordinateRange");
                largestParameter = Math.Max(largestParameter, t);
            }
        }
        // The nested end-circle is convex. Covering all four vertices covers
        // the entire inverse-transformed rectangle, without interior sampling.
        double end = Math.Max(1, Math.Ceiling(largestParameter) + 1);
        return (budget.Number(end), false);
    }

    private static (decimal Start, decimal End) LinearDomain(decimal[] coordinates,
        SvgPaintTransform transform, SvgRect bounds, SvgImportBudget budget)
    {
        double x = (double)coordinates[0], y = (double)coordinates[1];
        double dx = (double)coordinates[2] - x, dy = (double)coordinates[3] - y;
        double length = Hypot(dx, dy, budget);
        if (length == 0) throw budget.Unsupported("SvgGradientCoordinateCollapse");
        double ux = dx / length, uy = dy / length, low = 0, high = 1;
        var inverse = transform.Inverse(budget);
        for (int i = 0; i < 4; i++)
        {
            budget.Work(20); var point = inverse.Point((i & 1) == 0 ? bounds.Left : bounds.Right,
                (i & 2) == 0 ? bounds.Bottom : bounds.Top);
            double t = ((point.X - x) * ux + (point.Y - y) * uy) / length;
            if (!double.IsFinite(t)) throw budget.Unsupported("SvgCoordinateRange");
            low = Math.Min(low, Math.Floor(t)); high = Math.Max(high, Math.Ceiling(t));
        }
        decimal start = budget.Number(low), end = budget.Number(high);
        coordinates[0] = budget.Number(x + dx * low); coordinates[1] = budget.Number(y + dy * low);
        coordinates[2] = budget.Number(x + dx * high); coordinates[3] = budget.Number(y + dy * high);
        return (start, end);
    }
}
