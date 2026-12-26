using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private string CopyFormFillText(FormAppearanceCandidate c, string value)
    {
        ArgumentNullException.ThrowIfNull(value, "updates"); c.Text(checked(2L * value.Length));
        c.Reserve(128L + 2L * value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            c.Work(); char ch = value[i];
            if (char.IsHighSurrogate(ch)) { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid Unicode form text.", "updates"); }
            else if (char.IsLowSurrogate(ch)) throw new ArgumentException("Invalid Unicode form text.", "updates");
        }
        return string.Create(value.Length, (value, c), static (buffer, state) =>
        { for (int i = 0; i < buffer.Length; i += 1024) { int n = Math.Min(1024, buffer.Length - i); state.c.Work(n); state.value.AsSpan(i, n).CopyTo(buffer.Slice(i, n)); } });
    }

    private PdfFormAppearanceStyle[] SnapshotFormAppearanceStyles(FormAppearanceCandidate c, IReadOnlyList<PdfFormAppearanceStyle> source)
    {
        ArgumentNullException.ThrowIfNull(source, "options");
        RequireCapacity(options.MaxFormNodes, source.Count, "MaxFormNodes", c.Operation.Name);
        var result = c.Array<PdfFormAppearanceStyle>(source.Count, IntPtr.Size);
        for (int i = 0; i < result.Length; i++)
        {
            c.Node(); var style = source[i] ?? throw new ArgumentException("Null appearance style.", "options");
            string name = CopyFormFillText(c, style.FullName);
            foreach (var earlier in result.AsSpan(0, i)) { c.Work(earlier.FullName.Length + name.Length + 1L); if (earlier.FullName == name && earlier.WidgetIndex == style.WidgetIndex) throw new ArgumentException("Duplicate appearance style.", "options"); }
            if (!Enum.IsDefined(style.BaseDirection) || !Enum.IsDefined(style.Profile)) throw new ArgumentOutOfRangeException("options");
            var fallback = style.FallbackFonts ?? throw new ArgumentException("Null fallback fonts.", "options");
            var fontsCopy = c.Array<PdfFont>(fallback.Count, IntPtr.Size);
            for (int f = 0; f < fontsCopy.Length; f++) { c.Node(); fontsCopy[f] = RequireFont(fallback[f]); }
            if (style.TextStyle is { } text)
            {
                RequireFont(text.Font);
                if (text.FontSize is < 0 or > 1000 || text.Red is < 0 or > 1 || text.Green is < 0 or > 1 || text.Blue is < 0 or > 1)
                    throw new ArgumentOutOfRangeException("options");
            }
            if (style.BoldFont is { } bold) RequireFont(bold);
            if (style.ItalicFont is { } italic) RequireFont(italic);
            if (style.BoldItalicFont is { } both) RequireFont(both);
            var spans = style.FontSpans;
            PdfParagraphFontSpan[]? spanCopy = null;
            if (spans is not null)
            {
                RequireCapacity(256, spans.Count, "MaxFontSpans", c.Operation.Name);
                spanCopy = c.Array<PdfParagraphFontSpan>(spans.Count, IntPtr.Size);
                for (int s = 0; s < spans.Count; s++)
                {
                    c.Node(); var span = spans[s] ?? throw new ArgumentException("Null font span.", "options"); RequireFont(span.Font);
                    var fallbacks = span.FallbackFonts ?? throw new ArgumentException("Null fallback fonts.", "options");
                    if (!Enum.IsDefined(span.Profile) || fallbacks.Count > 7) throw new ArgumentOutOfRangeException("options");
                    var nested = c.Array<PdfFont>(fallbacks.Count, IntPtr.Size);
                    for (int f = 0; f < nested.Length; f++) { c.Node(); nested[f] = RequireFont(fallbacks[f]); }
                    c.Reserve(256); spanCopy[s] = new() { Utf16Start = span.Utf16Start, Utf16Length = span.Utf16Length,
                        Font = span.Font, Profile = span.Profile, FallbackFonts = nested };
                }
            }
            if (fontsCopy.Length > 7) throw new ArgumentOutOfRangeException("options");
            string? family = style.RichTextFontFamily is null ? null : CopyFormFillText(c, style.RichTextFontFamily);
            c.Reserve(256); result[i] = new(name) { WidgetIndex = style.WidgetIndex, TextStyle = style.TextStyle,
                BaseDirection = style.BaseDirection, Profile = style.Profile, FallbackFonts = fontsCopy, FontSpans = spanCopy,
                BoldFont = style.BoldFont, ItalicFont = style.ItalicFont, BoldItalicFont = style.BoldItalicFont, RichTextFontFamily = family };
        }
        return result;

        PdfFont RequireFont(PdfFont? font)
        {
            bool found = false;
            foreach (var registered in fonts) { c.Work(); if (ReferenceEquals(registered, font)) { found = true; break; } }
            if (font is null || !found || !ReferenceEquals(font.Owner, this)) throw new ArgumentException("A live font from this builder is required.", "options");
            _ = font.Program; return font;
        }
    }

    private PdfFormTextStyle? InferFormFillStyle(FormAppearanceCandidate c, OwnedFormPart part, PdfTextFieldInfo field)
    {
        // Only DA authored by this builder with its live font proxy is inferred.
        // Imported native font dictionaries never trigger host lookup/rebinding.
        if (field.DefaultAppearance.Count == 0) return null;
        c.Reserve(512L + 4L * field.DefaultAppearance.Count);
        var bytes = c.Array<byte>(field.DefaultAppearance.Count, 1);
        for (int i = 0; i < bytes.Length; i++) { c.Work(); bytes[i] = field.DefaultAppearance[i]; if (bytes[i] > 127) return null; }
        string text = System.Text.Encoding.ASCII.GetString(bytes);
        string[] values = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != 7 || values[3] != "rg" || values[4].Length < 2 || values[4][0] != '/' || values[6] != "Tf") return null;
        if (!decimal.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal r)
            || !decimal.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal g)
            || !decimal.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal b)
            || !decimal.TryParse(values[5], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal size)) return null;
        var dr = FormEntry(part.Batch.FormRoot!.Target!.Value, "DR"); if (dr is null) return null;
        var map = FormEntry(FormAppearanceResolve(c, dr), "Font"); if (map is null) return null;
        var reference = FormEntry(FormAppearanceResolve(c, map), values[4][1..]);
        if (reference?.Target?.FormFont is not { } font) return null;
        c.Reserve(128); return new(font, size, r, g, b);
    }

    private CopiedPdfValue ReplaceFormEntry(FormAppearanceCandidate c, CopiedPdfValue dictionary, string key, CopiedPdfValue? value)
    {
        dictionary = FormAppearanceResolve(c, dictionary); int count = value is null ? 0 : 1;
        foreach (var entry in dictionary.Entries) { c.Node(); if (!Same(entry.Name)) count++; }
        var entries = c.Array<CopiedPdfEntry>(count, 24); int at = 0;
        foreach (var entry in dictionary.Entries) { c.Work(); if (!Same(entry.Name)) entries[at++] = entry; }
        if (value is not null) entries[at] = c.Entry(key, value);
        return c.Dictionary(entries);
        bool Same(byte[] name) { c.Work(name.Length + 1L); if (name.Length != key.Length) return false; for (int i = 0; i < name.Length; i++) if (name[i] != key[i]) return false; return true; }
    }

    private CopiedPdfValue BuildFormTextWidgetAppearances(FormAppearanceCandidate c, OwnedFormWidget binding, PdfFormTextStyle style,
        PdfFormQuadding quadding, string text, FontUse font, CopiedPdfValue fontReference, bool replace,
        Action<CopiedPdfObject> add, CancellationToken token, ref long textUnits,
        FormTypographyContext? typography = null, FormTypographyPlan? typographyPlan = null,
        PdfFormFieldFlags flags = PdfFormFieldFlags.None, int? maximumLength = null,
        Func<CopiedPdfObject?, FormPlainTextAppearancePlan>? generateOverride = null)
    {
        var original = FormEntry(binding.Native.Value, "AP");
        if (original is not null) original = FormAppearanceResolve(c, original);
        if (original?.Kind == CopiedPdfKind.Null) original = null;
        if (!replace && FormEntry(binding.Native.Value, "MK") is { } mk)
        {
            mk = FormAppearanceResolve(c, mk);
            foreach (string icon in new[] { "I", "RI", "IX" })
            {
                c.Node(); var entry = FormEntry(mk, icon);
                if (entry is not null && FormAppearanceResolve(c, entry).Kind != CopiedPdfKind.Null) throw c.Unsupported();
            }
        }
        var entries = c.Array<CopiedPdfEntry>(replace ? 1 : original?.Entries.Length ?? 1, 24);
        int at = 0; bool normal = false; long units = 0;
        c.Reserve(64);
        var generated = new List<(CopiedPdfObject Native, CopiedPdfValue Replacement)>();
        if (!replace && original is not null)
        {
            if (original.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
            foreach (var entry in original.Entries)
            {
                c.Node(); bool n = entry.Name.AsSpan().SequenceEqual("N"u8);
                if (!n && !entry.Name.AsSpan().SequenceEqual("R"u8) && !entry.Name.AsSpan().SequenceEqual("D"u8)) throw c.Malformed();
                if (n) normal = true;
                var state = FormAppearanceResolve(c, entry.Value);
                entries[at++] = new(entry.Name, state.Kind == CopiedPdfKind.Null ? n ? Generate(null) : entry.Value : Regenerate(entry.Value));
            }
        }
        if (!normal)
        {
            if (at == entries.Length)
            {
                var expanded = c.Array<CopiedPdfEntry>(checked(at + 1), 24);
                for (int i = 0; i < at; i++) { c.Work(); expanded[i] = entries[i]; } entries = expanded;
            }
            entries[at++] = c.Entry("N", Generate(null));
        }
        textUnits = checked(textUnits + units);
        if (at != entries.Length) throw new InvalidOperationException("Appearance state count differs.");
        return c.Dictionary(entries);

        CopiedPdfValue Regenerate(CopiedPdfValue value)
        {
            c.Node();
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { Stream: not null } stream) return Generate(stream);
            value = FormAppearanceResolve(c, value);
            if (value.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
            var states = c.Array<CopiedPdfEntry>(value.Entries.Length, 24);
            if (states.Length == 0) throw c.Unsupported();
            for (int i = 0; i < states.Length; i++)
            {
                c.Node(); var item = value.Entries[i];
                if (item.Value.Kind != CopiedPdfKind.Reference || item.Value.Target is not { Stream: not null } target) throw c.Malformed();
                states[i] = new(item.Name, Generate(target));
            }
            return c.Dictionary(states);
        }
        CopiedPdfValue Generate(CopiedPdfObject? native)
        {
            // N/R/D may share one source program. Within this widget the value,
            // style and geometry are identical, so keep that sharing in its
            // replacement rather than duplicating streams, fonts and groups.
            if (native is not null)
                foreach (var item in generated)
                { c.Work(); if (ReferenceEquals(item.Native, native)) return item.Replacement; }
            FormPlainTextAppearancePlan plan;
            try
            {
                plan = generateOverride is not null ? generateOverride(native) : typographyPlan is null
                    ? PlanFormPlainTextAppearance(c, binding.Page, binding.Info, style, quadding, text, font, fontReference, native, replace, token)
                    : PlanFormTypographyAppearance(c, typography!, typographyPlan, binding.Page, binding.Info, quadding, text, flags, maximumLength, native, replace, token);
            }
            catch (PdfException error) when (error.FeatureId == "PDF-024" && error.Code is "MalformedInput" or "UnsupportedFeature")
            { throw new PdfException(error.Code, c.Operation.Name, error.LimitName, "PDF-041"); }
            plan.Appearance.FormAppearanceCurrent = true; add(plan.Appearance); units = checked(units + plan.TextUnits);
            c.Node(); c.Reserve(128); var replacement = new CopiedPdfValue(CopiedPdfKind.Reference, target: plan.Appearance);
            if (native is not null)
            {
                if (generated.Count == generated.Capacity)
                {
                    int capacity = checked(Math.Max(4, generated.Capacity * 2));
                    c.Reserve(ImportArrayStorage(capacity, 16)); generated.Capacity = capacity;
                }
                c.Work(); generated.Add((native, replacement));
            }
            return replacement;
        }
    }

    private static bool FormWidgetKnownCurrent(FormAppearanceCandidate c, CopiedPdfObject widget, Func<CopiedPdfObject, CopiedPdfValue> value)
    {
        var ap = FormEntry(value(widget), "AP"); if (ap is null) return false;
        ap = FormAppearanceResolve(c, ap); bool normal = false;
        foreach (var entry in ap.Entries)
        {
            c.Node();
            if (entry.Name.AsSpan().SequenceEqual("N"u8)) normal = true;
            if (FormAppearanceResolve(c, entry.Value).Kind == CopiedPdfKind.Null)
            { if (entry.Name.AsSpan().SequenceEqual("N"u8)) return false; continue; }
            if (entry.Value.Target is { Stream: not null } stream) { if (!Known(stream)) return false; }
            else
            {
                var states = FormAppearanceResolve(c, entry.Value); if (states.Kind != CopiedPdfKind.Dictionary || states.Entries.Length == 0) return false;
                foreach (var state in states.Entries) { c.Node(); if (state.Value.Target is not { Stream: not null } appearance || !Known(appearance)) return false; }
            }
        }
        return normal;
        bool Known(CopiedPdfObject appearance) => appearance.FormAppearanceCurrent || c.CurrentAppearances.Any(item => { c.Work(); return ReferenceEquals(item, appearance); });
    }

    private CopiedPdfValue CanonicalFormWidgetDecoration(FormAppearanceCandidate c, CopiedPdfValue value, int rotation)
    {
        var white = c.Array<CopiedPdfValue>(3, IntPtr.Size); var black = c.Array<CopiedPdfValue>(3, IntPtr.Size);
        for (int i = 0; i < 3; i++) { white[i] = c.Number(1); black[i] = c.Number(0); }
        c.Reserve(256); var background = new CopiedPdfValue(CopiedPdfKind.Array, items: white); var border = new CopiedPdfValue(CopiedPdfKind.Array, items: black);
        var mk = c.Array<CopiedPdfEntry>(3, 24); mk[0] = c.Entry("R", c.Number(rotation)); mk[1] = c.Entry("BG", background); mk[2] = c.Entry("BC", border);
        value = ReplaceFormEntry(c, value, "MK", c.Dictionary(mk));
        var bs = c.Array<CopiedPdfEntry>(2, 24); bs[0] = c.Entry("W", c.Number(1)); bs[1] = c.Entry("S", c.Name("S"));
        value = ReplaceFormEntry(c, value, "BS", c.Dictionary(bs));
        value = ReplaceFormEntry(c, value, "Border", null); return ReplaceFormEntry(c, value, "AS", null);
    }
}
