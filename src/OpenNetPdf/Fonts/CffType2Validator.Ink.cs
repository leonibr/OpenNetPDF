namespace OpenNetPdf;

internal sealed partial class CffType2Validator
{
    private bool collectInk, inkDrawn, inkPointSeen;
    private double inkLeft, inkBottom, inkRight, inkTop;

    // Reuses the admitted I27 binary64 interpreter, including actual hint/mask
    // parsing, caller-sensitive subroutines, flex and translated endchar parts.
    // Only immutable scalar boxes escape; the input/source remains borrowed.
    internal static FormTextGlyphBounds[] ReadInk(CffType2Input input, ushort[] glyphs, CffType2Budget budget)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(glyphs); ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget.MaxStepsPerGlyph);
        budget.CancellationToken.ThrowIfCancellationRequested(); budget.Boundary();
        long resultStorage = 96L + 72L * glyphs.Length;
        const long scratch = 8192;
        budget.Reserve(resultStorage);
        bool returned = false, reservedScratch = false;
        try
        {
            budget.Reserve(scratch); reservedScratch = true;
            var interpreter = new CffType2Validator(input, budget) { collectInk = true };
            interpreter.ValidateInputs();
            var result = new FormTextGlyphBounds[glyphs.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                budget.CancellationToken.ThrowIfCancellationRequested(); budget.Boundary(); budget.Charge(1);
                int glyph = glyphs[i];
                if (glyph >= input.Glyphs.Length) throw interpreter.Malformed();
                interpreter.steps = 0; interpreter.inkDrawn = interpreter.inkPointSeen = false;
                var components = interpreter.Execute(glyph, 0, 0, false);
                if (components.Base >= 0)
                {
                    interpreter.Tick(); interpreter.Execute(components.Base, 0, 0, true);
                    interpreter.Tick(); interpreter.Execute(components.Accent, components.X, components.Y, true);
                }
                interpreter.Tick(8);
                // Outward integral rounding avoids inward binary64-to-decimal
                // conversion. The admitted CFF matrix and units are 1000/em.
                result[i] = interpreter.inkDrawn
                    ? new(false, new((decimal)Math.Floor(interpreter.inkLeft), (decimal)Math.Floor(interpreter.inkBottom),
                        (decimal)Math.Ceiling(interpreter.inkRight), (decimal)Math.Ceiling(interpreter.inkTop)))
                    : new(true, default);
            }
            budget.CancellationToken.ThrowIfCancellationRequested(); budget.Boundary(); returned = true; return result;
        }
        finally
        { if (reservedScratch) budget.Release(scratch); if (!returned) budget.Release(resultStorage); }
    }

    private void InkPoint(double translatedX, double translatedY)
    {
        if (!collectInk) return;
        Tick(8);
        if (!inkPointSeen)
        { inkLeft = inkRight = translatedX; inkBottom = inkTop = translatedY; inkPointSeen = true; }
        else
        {
            inkLeft = Math.Min(inkLeft, translatedX); inkBottom = Math.Min(inkBottom, translatedY);
            inkRight = Math.Max(inkRight, translatedX); inkTop = Math.Max(inkTop, translatedY);
        }
    }
    private void InkDraw()
    { if (collectInk) { Tick(); inkDrawn = true; } }
}
