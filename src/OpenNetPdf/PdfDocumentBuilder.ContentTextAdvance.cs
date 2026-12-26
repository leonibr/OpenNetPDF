namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private double RequireTextCompensation(ContentInventoryContext context, ContentEditFontData? font,
        CopiedPdfValue original, string op, EditTextState state, byte[] replacement,
        Func<int, double> width, int codeBytes)
    {
        var target = AdvanceEditText(context, font, original, op, state, width, codeBytes);
        var changed = AdvanceEditCodes(context, font, replacement, state.Matrix, state, width, codeBytes);
        if (changed.E == target.E && changed.F == target.F) return 0;
        if (state.Size == 0 || state.Scale == 0) throw context.Unsupported();
        double displacement;
        if (Math.Abs(changed.A) >= Math.Abs(changed.B) && changed.A != 0)
            displacement = (target.E - changed.E) / changed.A;
        else if (changed.B != 0) displacement = (target.F - changed.F) / changed.B;
        else throw context.Unsupported();
        double adjustment = -displacement * 1000 / state.Size / state.Scale;
        if (!double.IsFinite(adjustment)) throw context.Unsupported();
        // One scalar must reproduce both coordinates using the same operations as
        // the reader. Adjacent representable scalars handle inverse-rounding ties.
        double lower = adjustment, upper = adjustment;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            context.Work();
            double candidate;
            if (attempt == 0) candidate = adjustment;
            else if ((attempt & 1) != 0) candidate = lower = double.BitDecrement(lower);
            else candidate = upper = double.BitIncrement(upper);
            if (!double.IsFinite(candidate)) continue;
            var restored = TranslateEditText(context, changed, -candidate * state.Size / 1000 * state.Scale);
            if (restored.E == target.E && restored.F == target.F) return candidate;
        }
        throw context.Unsupported();
    }

    private EditTextMatrix AdvanceEditText(ContentInventoryContext context, ContentEditFontData? font,
        CopiedPdfValue original, string op, EditTextState state, Func<int, double> width, int codeBytes)
    {
        if (codeBytes is not (1 or 2)) throw context.Malformed();
        var matrix = state.Matrix;
        if (op == "TJ")
        {
            if (original.Kind != CopiedPdfKind.Array) throw context.Malformed();
            foreach (var item in original.Items)
            {
                context.Work();
                if (item.Kind == CopiedPdfKind.String)
                    matrix = AdvanceEditCodes(context, font, item.Bytes, matrix, state, width, codeBytes);
                else if (item.Kind == CopiedPdfKind.Number && double.IsFinite(item.Real))
                    matrix = TranslateEditText(context, matrix, -item.Real * state.Size / 1000 * state.Scale);
                else throw context.Malformed();
            }
        }
        else
        {
            if (op is not ("Tj" or "'" or "\"") || original.Kind != CopiedPdfKind.String)
                throw context.Malformed();
            matrix = AdvanceEditCodes(context, font, original.Bytes, matrix, state, width, codeBytes);
        }
        return matrix;
    }

    private EditTextMatrix AdvanceEditCodes(ContentInventoryContext context, ContentEditFontData? font,
        ReadOnlySpan<byte> codes, EditTextMatrix matrix, EditTextState state,
        Func<int, double> width, int codeBytes)
    {
        if (codeBytes is not (1 or 2) || codes.Length % codeBytes != 0) throw context.Malformed();
        for (int at = 0; at < codes.Length; at += codeBytes)
        {
            context.Work();
            int code = codeBytes == 1 ? codes[at] : (codes[at] << 8) | codes[at + 1];
            font?.RequireGlyph(code);
            double step = (width(code) * state.Size / 1000 + state.Character +
                (codeBytes == 1 && code == 32 ? state.Word : 0)) * state.Scale;
            matrix = TranslateEditText(context, matrix, step);
        }
        return matrix;
    }

    private static EditTextMatrix TranslateEditText(ContentInventoryContext context, EditTextMatrix matrix, double step)
    {
        context.Work();
        if (!double.IsFinite(step)) throw context.Unsupported();
        matrix = matrix.Translate(step, 0);
        if (!double.IsFinite(matrix.E) || !double.IsFinite(matrix.F)) throw context.Unsupported();
        return matrix;
    }
}
