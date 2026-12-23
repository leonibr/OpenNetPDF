using System.Globalization;

namespace PdfLibrary;

internal static class FormChoiceListAppearance
{
    // Synchronous, bounded fragments go to the owner's count/emit sink. The
    // callback emits this row's actual Shaped glyphs/placements through its staged
    // CID/font resources, inheriting the explicitly selected fill color. It may
    // not substitute labels, encode glyph IDs independently or publish resources.
    // Padding, MK/native inverse and /Tx wrapping belong to that outer owner.
    internal static void Write(FormChoiceListLayoutResult plan, decimal width, decimal height,
        decimal red, decimal green, decimal blue, FormTextLayoutBudget budget, Action<string> emit,
        Action<FormChoiceRowPlacement> emitRowGlyphs)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(emit); ArgumentNullException.ThrowIfNull(emitRowGlyphs);
        if (width <= 0 || height <= 0 || width > 1_000_000 || height > 1_000_000) throw new ArgumentOutOfRangeException(nameof(width));
        if (red is < 0 or > 1 || green is < 0 or > 1 || blue is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(red));
        budget.Check(); const int scratch = 2048; budget.Reserve(scratch);
        try
        {
            Send("q\n0 0 " + F(width) + " " + F(height) + " re W n\n");
            foreach (var row in plan.Rows)
            {
                budget.Work(1);
                if (row.Top > height || row.Top <= 0 || row.Bottom >= row.Top || !row.Partial && row.Bottom < 0)
                    throw new InvalidOperationException("Choice row geometry differs from its clipping plan.");
                Send("q\n");
                if (row.Selected)
                {
                    decimal bottom = Math.Max(0, row.Bottom);
                    Send("0 0 0.5 rg\n0 " + F(bottom) + " " + F(width) + " " + F(row.Top - bottom) + " re f\n1 1 1 rg\n");
                }
                else Send(F(red) + " " + F(green) + " " + F(blue) + " rg\n");
                Send("BT 0 Tr 0 Tc 0 Tw 100 Tz 0 Ts ET\n");
                budget.Check(); emitRowGlyphs(row); budget.Check();
                Send("Q\n");
            }
            Send("Q\n"); budget.Check();
        }
        finally { budget.Release(scratch); }

        void Send(string text) { budget.Work(text.Length); emit(text); budget.Check(); }
        string F(decimal value) { budget.Work(64); return value.ToString("0.######", CultureInfo.InvariantCulture); }
    }
}
