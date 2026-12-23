namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void BeginActualText(TextProgram state, Value?[] operands, int count, int formDepth, long offset)
    {
        if (count != 2 || operands[0] is not Name tag) throw budget.Malformed(offset);
        if (!Matches(tag.Bytes, "Span") || operands[1] is Name) throw UnsupportedText(offset);
        if (operands[1] is not Dictionary properties) throw budget.Malformed(offset);
        if (state.ActualText is not null) throw UnsupportedText(offset);
        bool associatedMcid = sourceStructure is not null && properties.Items.Count == 2 && TryGet(properties, "MCID", out _);
        if (properties.Items.Count != 1 && !associatedMcid || !TryGet(properties, "ActualText", out var value)) throw UnsupportedText(offset);
        if (value is not Text replacement) throw budget.Malformed(offset);
        var bytes = replacement.Bytes;
        if (bytes.Length < 2 || (bytes.Length & 1) != 0 || bytes[0] != 0xfe || bytes[1] != 0xff)
            throw budget.Malformed(offset);
        var units = (bytes.Length - 2) / 2;
        if (units > extractionLimits.MaxTextCodeUnits || extractCurrentPage && maskTextDepth == 0 && units > extractionLimits.MaxTextCodeUnits - characterCount)
            throw budget.Limit("MaxTextCodeUnits", offset);
        for (var at = 2; at < bytes.Length; at += 2)
        {
            budget.Work(1, offset); var c = (char)((bytes[at] << 8) | bytes[at + 1]);
            if (char.IsHighSurrogate(c))
            {
                at += 2;
                if (at >= bytes.Length || !char.IsLowSurrogate((char)((bytes[at] << 8) | bytes[at + 1])))
                    throw budget.Malformed(offset);
            }
            else if (char.IsLowSurrogate(c)) throw budget.Malformed(offset);
        }
        RequireEdition(5, offset);
        state.ActualText = bytes; state.ActualTextFormDepth = formDepth;
        state.ActualTextVisible = state.ActualTextHidden = false;
    }

    private void EndActualText(TextProgram state, int count, int formDepth, long offset)
    {
        if (count != 0 || state.ActualText is not { } bytes || state.ActualTextFormDepth != formDepth)
            throw budget.Malformed(offset);
        if (extractCurrentPage && maskTextDepth == 0 &&
            (extractionLimits.OptionalContentMode == PdfOptionalContentMode.AllContent ||
             state.ActualTextVisible || !state.ActualTextHidden && SourceTextVisible(state, offset)))
        {
            var units = (bytes.Length - 2) / 2;
            if (units > extractionLimits.MaxTextCodeUnits - characterCount) throw budget.Limit("MaxTextCodeUnits", offset);
            if (units > textCharacters.Length - characterCount)
            {
                var capacity = (int)Math.Min(extractionLimits.MaxTextCodeUnits,
                    Math.Max(characterCount + (long)units, Math.Max(16L, 2L * textCharacters.Length)));
                budget.Storage((64L + 2L * capacity + 7) & ~7L, offset);
                var next = new char[capacity];
                for (var i = 0; i < characterCount; i++) { budget.Work(1, offset); next[i] = textCharacters[i]; }
                textCharacters = next;
            }
            for (var at = 2; at < bytes.Length; at += 2)
            { budget.Work(1, offset); textCharacters[characterCount++] = (char)((bytes[at] << 8) | bytes[at + 1]); }
        }
        state.ActualText = null;
    }
}
