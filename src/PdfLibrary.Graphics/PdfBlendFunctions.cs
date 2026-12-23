namespace PdfLibrary;

// Only B(Cb,Cs): the caller owns alpha, shape, masks and group/backdrop removal.
internal static class PdfBlendFunctions
{
    internal static void Blend(PdfBlendMode mode, ReadOnlySpan<double> backdrop,
        ReadOnlySpan<double> source, Span<double> result, bool subtractive,
        IPdfRenderBudget budget, PdfRenderSource context)
    {
        budget.Work(8);
        int count = backdrop.Length;
        if (source.Length != count || result.Length != count || count is not (1 or 3 or 4)
            || subtractive != (count == 4) || (uint)mode > (uint)PdfBlendMode.Luminosity)
            throw budget.Unsupported("BlendComponentProfile", context);

        if (mode <= PdfBlendMode.Exclusion) {
            // Stage before copying, including when output overlaps either input.
            budget.Reserve(32);
            Span<double> values = stackalloc double[4];
            try {
                for (int i = 0; i < count; i++) {
                    // Conservative bound for input/output checks and the longest
                    // separable branch, including SoftLight's polynomial.
                    budget.Work(48);
                    double b = Unit(backdrop[i], budget, context), s = Unit(source[i], budget, context);
                    if (subtractive) { b = 1 - b; s = 1 - s; }
                    double value = Separable(mode, b, s);
                    values[i] = Unit(subtractive ? 1 - value : value, budget, context);
                }
                values[..count].CopyTo(result);
            }
            finally { values.Clear(); budget.Release(32); }
            return;
        }

        if (count == 1) {
            budget.Work(8);
            double b = Unit(backdrop[0], budget, context), s = Unit(source[0], budget, context);
            result[0] = mode == PdfBlendMode.Luminosity ? s : b;
            return;
        }

        budget.Reserve(48);
        Span<double> cb = stackalloc double[3], cs = stackalloc double[3];
        try {
            // The fixed three-channel sort, two luminosity passes and both
            // ClipColor branches contain fewer than this many scalar units.
            budget.Work(256);
            double black = 0;
            if (subtractive) {
                double backdropBlack = Unit(backdrop[3], budget, context);
                double sourceBlack = Unit(source[3], budget, context);
                black = mode == PdfBlendMode.Luminosity ? sourceBlack : backdropBlack;
            }
            for (int i = 0; i < 3; i++) {
                cb[i] = Unit(backdrop[i], budget, context); cs[i] = Unit(source[i], budget, context);
                if (subtractive) { cb[i] = 1 - cb[i]; cs[i] = 1 - cs[i]; }
            }
            double backdropLuminosity = Lum(cb), sourceLuminosity = Lum(cs);
            switch (mode) {
                case PdfBlendMode.Hue:
                    SetSat(cs, Sat(cb)); SetLum(cs, backdropLuminosity, budget, context); break;
                case PdfBlendMode.Saturation:
                    SetSat(cb, Sat(cs)); SetLum(cb, backdropLuminosity, budget, context); break;
                case PdfBlendMode.Color:
                    SetLum(cs, backdropLuminosity, budget, context); break;
                case PdfBlendMode.Luminosity:
                    SetLum(cb, sourceLuminosity, budget, context); break;
            }
            ReadOnlySpan<double> chosen = mode is PdfBlendMode.Hue or PdfBlendMode.Color ? cs : cb;
            // Snapshot all native inputs before publishing any aliased output.
            for (int i = 0; i < 3; i++) result[i] = Unit(subtractive ? 1 - chosen[i] : chosen[i], budget, context);
            if (subtractive) result[3] = black;
        }
        finally { cb.Clear(); cs.Clear(); budget.Release(48); }
    }

    private static double Separable(PdfBlendMode mode, double b, double s) => mode switch {
        PdfBlendMode.Normal => s,
        PdfBlendMode.Multiply => b * s,
        PdfBlendMode.Screen => b + s - b * s,
        PdfBlendMode.Overlay => HardLight(s, b),
        PdfBlendMode.Darken => Math.Min(b, s),
        PdfBlendMode.Lighten => Math.Max(b, s),
        // Preserve the pinned PDF terminal cases. Compare before division to
        // avoid overflowing a ratio whose subsequent min would be exactly1.
        PdfBlendMode.ColorDodge => s == 1 ? 1 : b >= 1 - s ? 1 : b / (1 - s),
        PdfBlendMode.ColorBurn => s == 0 ? 0 : 1 - b >= s ? 0 : 1 - (1 - b) / s,
        PdfBlendMode.HardLight => HardLight(b, s),
        PdfBlendMode.SoftLight => s <= .5 ? b - (1 - 2 * s) * b * (1 - b)
            : b + (2 * s - 1) * ((b <= .25 ? ((16 * b - 12) * b + 4) * b : Math.Sqrt(b)) - b),
        PdfBlendMode.Difference => Math.Abs(b - s),
        PdfBlendMode.Exclusion => b + s - 2 * b * s,
        _ => throw new InvalidOperationException("Blend mode admission must precede evaluation.")
    };
    private static double HardLight(double b, double s) => s <= .5 ? 2 * b * s : 1 - 2 * (1 - b) * (1 - s);
    private static double Lum(ReadOnlySpan<double> color) => .30 * color[0] + .59 * color[1] + .11 * color[2];
    private static double Sat(ReadOnlySpan<double> color) => Math.Max(color[0], Math.Max(color[1], color[2]))
        - Math.Min(color[0], Math.Min(color[1], color[2]));
    private static void SetSat(Span<double> color, double saturation)
    {
        int low = 0, middle = 1, high = 2;
        // Stable adjacent sorting keeps original-index order for equal channels.
        if (color[low] > color[middle]) (low, middle) = (middle, low);
        if (color[middle] > color[high]) (middle, high) = (high, middle);
        if (color[low] > color[middle]) (low, middle) = (middle, low);
        double minimum = color[low], maximum = color[high];
        double mid = maximum > minimum ? ((color[middle] - minimum) / (maximum - minimum)) * saturation : 0;
        color[middle] = mid; color[high] = maximum > minimum ? saturation : 0; color[low] = 0;
    }
    private static void SetLum(Span<double> color, double luminosity, IPdfRenderBudget budget, PdfRenderSource context)
    {
        double delta = luminosity - Lum(color);
        for (int i = 0; i < 3; i++) color[i] += delta;
        // These extrema and luminosity are those at entry to ClipColor; the
        // second correction uses its entry maximum and the then-current color.
        double entryLum = Lum(color), minimum = Math.Min(color[0], Math.Min(color[1], color[2])),
            maximum = Math.Max(color[0], Math.Max(color[1], color[2]));
        if (minimum < 0) {
            double denominator = entryLum - minimum;
            if (!(denominator > 0) || !double.IsFinite(denominator)) throw budget.Unsupported("BlendArithmetic", context);
            for (int i = 0; i < 3; i++) color[i] = entryLum + (color[i] - entryLum) * entryLum / denominator;
        }
        if (maximum > 1) {
            double denominator = maximum - entryLum;
            if (!(denominator > 0) || !double.IsFinite(denominator)) throw budget.Unsupported("BlendArithmetic", context);
            for (int i = 0; i < 3; i++) color[i] = entryLum + (color[i] - entryLum) * (1 - entryLum) / denominator;
        }
    }
    private static double Unit(double value, IPdfRenderBudget budget, PdfRenderSource context) =>
        double.IsFinite(value) ? Math.Clamp(value, 0, 1) : throw budget.Unsupported("BlendArithmetic", context);
}
