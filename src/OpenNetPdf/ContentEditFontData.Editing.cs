namespace OpenNetPdf;

internal sealed partial class ContentEditFontData
{
    private CopiedPdfValue? editingFont;
    private Action<int>? requireEditingGlyph;
    private CopiedPdfValue[]? simpleEditingWidths;
    private WidthRange[]? cidEditingWidths;
    private int[]? replacementCodes;
    private int firstEditingCode, lastEditingCode;
    private double defaultEditingWidth;
    private bool editingWidthsReady;

    private readonly record struct WidthRange(int First, int Last, double Constant, CopiedPdfValue[]? Values);

    private void BindEditing(CopiedPdfValue font) => editingFont = font;

    // Coverage is deliberately supplied by the builder's actual font admission.
    // A ToUnicode declaration is never evidence that a retained glyph exists.
    internal void UnbindGlyphCoverage() => requireEditingGlyph = null;

    internal void BindGlyphCoverage(Action<int> requireGlyph)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(requireGlyph);
        if (requireEditingGlyph is not null) throw new InvalidOperationException();
        requireEditingGlyph = requireGlyph;
    }

    internal void RequireGlyph(int code)
    {
        ObjectDisposedException.ThrowIf(disposed, this); Charge(1);
        if (code < 0 || code >= (CodeBytes == 1 ? 256 : 65536)) throw Unsupported();
        if (requireEditingGlyph is null) throw Unsupported();
        requireEditingGlyph(code);
    }

    internal byte[] EncodeReplacement(string text)
    {
        ObjectDisposedException.ThrowIf(disposed, this); checkpoint();
        if (text.Length > maxTextCodeUnits)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxTextCodeUnitsPerRun", "PDF-080");
        if (text.Length == 0) return [];
        PrepareReplacementCodes();
        for (int i = 0; i < text.Length; i++)
        {
            Charge(1); char value = text[i];
            if (value is < ' ' or > '~') throw Unsupported();
            int code = replacementCodes![value - 32];
            if (code < 0) throw Unsupported();
            RequireGlyph(code); Width(code);
        }
        long count = (long)text.Length * CodeBytes;
        if (count > Array.MaxLength)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxContentEditReplacementBytes", "PDF-080");
        long bytes = ArrayStorage((int)count);
        checkpoint(); signedStorage(bytes);
        byte[]? result = null;
        try
        {
            Charge(count); result = new byte[(int)count];
            for (int i = 0, at = 0; i < text.Length; i++)
            {
                Charge(CodeBytes); int code = replacementCodes![text[i] - 32];
                if (CodeBytes == 2) result[at++] = (byte)(code >> 8);
                result[at++] = (byte)code;
            }
            checkpoint(); return result; // The caller owns this separately charged result.
        }
        catch (Exception primary)
        {
            result = null;
            try { signedStorage(-bytes); }
            catch { primary.Data["PdfLibrary.CleanupFailed"] = true; }
            throw;
        }
    }

    private void PrepareReplacementCodes()
    {
        if (replacementCodes is not null) return;
        long bytes = checked((64L + 95L * sizeof(int) + 7L) & ~7L);
        Reserve(bytes); Charge(95);
        var codes = new int[95];
        for (int i = 0; i < codes.Length; i++) { Charge(1); codes[i] = -1; }
        // SortedDictionary's enumerator owns a bounded traversal stack. Keep its
        // scratch charged until enumeration has actually left scope.
        const long traversalStorage = 1024;
        Reserve(traversalStorage);
        Exception? primary = null;
        try
        {
            FillReplacementCodes(codes);
            checkpoint(); replacementCodes = codes;
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            storage -= traversalStorage;
            try { signedStorage(-traversalStorage); }
            catch when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private void FillReplacementCodes(int[] codes)
    {
        foreach (var mapping in map)
        {
            Charge(1); var value = mapping.Value;
            if (value.Length != 2 || value[0] != 0 || value[1] is < 32 or > 126) continue;
            int slot = value[1] - 32;
            codes[slot] = codes[slot] == -1 ? mapping.Key : -2;
        }
    }

    internal double Width(int code)
    {
        ObjectDisposedException.ThrowIf(disposed, this); Charge(1);
        if (code < 0 || code >= (CodeBytes == 1 ? 256 : 65536)) throw Unsupported();
        PrepareEditingWidths();
        if (CodeBytes == 1)
            return code >= firstEditingCode && code <= lastEditingCode
                ? EditingNumber(simpleEditingWidths![code - firstEditingCode]) : defaultEditingWidth;
        for (int i = cidEditingWidths!.Length - 1; i >= 0; i--)
        {
            Charge(1); var range = cidEditingWidths[i];
            if (code >= range.First && code <= range.Last)
                return range.Values is { } values ? EditingNumber(values[code - range.First]) : range.Constant;
        }
        return defaultEditingWidth;
    }

    private void PrepareEditingWidths()
    {
        if (editingWidthsReady) return;
        var font = Dictionary(editingFont ?? throw Unsupported());
        if (CodeBytes == 1)
        {
            long first = EditingInteger(Required(font, "FirstChar"));
            long last = EditingInteger(Required(font, "LastChar"));
            if (first is < 0 or > 255 || last < first || last > 255) throw Malformed();
            var widths = EditingArray(Required(font, "Widths"));
            if (widths.Length != last - first + 1) throw Malformed();
            foreach (var width in widths) { Charge(1); EditingNumber(width); }
            var descriptor = Dictionary(Required(font, "FontDescriptor"));
            double fallback = EditingTryGet(descriptor, "MissingWidth", out var missing) ? EditingNumber(missing) : 0;
            firstEditingCode = (int)first; lastEditingCode = (int)last;
            simpleEditingWidths = widths; defaultEditingWidth = fallback;
        }
        else
        {
            var descendants = EditingArray(Required(font, "DescendantFonts"));
            if (descendants.Length != 1) throw Malformed();
            var descendant = Dictionary(descendants[0]);
            double fallback = EditingTryGet(descendant, "DW", out var dw) ? EditingNumber(dw) : 1000;
            var widths = EditingTryGet(descendant, "W", out var w) ? EditingArray(w) : [];
            int ranges = 0;
            for (int at = 0; at < widths.Length;)
            {
                ReadWidthRange(widths, ref at, validateValues: false); ranges++;
            }
            long bytes = checked((64L + ranges * (long)System.Runtime.CompilerServices.Unsafe.SizeOf<WidthRange>() + 7L) & ~7L);
            Reserve(bytes); Charge(ranges);
            var records = new WidthRange[ranges];
            for (int at = 0, index = 0; at < widths.Length;)
            { Charge(1); records[index++] = ReadWidthRange(widths, ref at, validateValues: true); }
            cidEditingWidths = records; defaultEditingWidth = fallback;
        }
        editingWidthsReady = true;
    }

    private WidthRange ReadWidthRange(CopiedPdfValue[] widths, ref int at, bool validateValues)
    {
        Charge(1); long first = EditingInteger(widths[at++]);
        if (first is < 0 or > 65535 || at == widths.Length) throw Malformed();
        var next = Resolve(widths[at++]);
        if (next.Kind == CopiedPdfKind.Array)
        {
            if (next.Items.Length == 0 || next.Items.Length > 65536 - first) throw Malformed();
            if (validateValues) foreach (var value in next.Items) { Charge(1); EditingNumber(value); }
            return new((int)first, (int)first + next.Items.Length - 1, 0, next.Items);
        }
        long last = EditingInteger(next);
        if (last < first || last > 65535 || at == widths.Length) throw Malformed();
        return new((int)first, (int)last, EditingNumber(widths[at++]), null);
    }

    private CopiedPdfValue[] EditingArray(CopiedPdfValue value)
    { value = Resolve(value); return value.Kind == CopiedPdfKind.Array ? value.Items : throw Malformed(); }
    private long EditingInteger(CopiedPdfValue value)
    {
        value = Resolve(value); Charge(1);
        return value.Kind == CopiedPdfKind.Number && value.Integer is { } integer ? integer : throw Malformed();
    }
    private double EditingNumber(CopiedPdfValue value)
    {
        value = Resolve(value); Charge(1);
        return value.Kind == CopiedPdfKind.Number && double.IsFinite(value.Real) ? value.Real : throw Malformed();
    }
    private bool EditingTryGet(CopiedPdfValue dictionary, string name, out CopiedPdfValue result)
    {
        foreach (var entry in dictionary.Entries)
        { Charge(1); if (Equal(entry.Name, name)) { result = entry.Value; return true; } }
        result = null!; return false;
    }

    private void ReleaseEditing()
    {
        editingFont = null; requireEditingGlyph = null; simpleEditingWidths = null;
        cidEditingWidths = null; replacementCodes = null;
    }
}
