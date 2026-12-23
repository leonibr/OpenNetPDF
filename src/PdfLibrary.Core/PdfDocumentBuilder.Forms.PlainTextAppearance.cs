using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Shared by every widget/state in one unpublished fill candidate. The caller
    // supplies totals for the form that remains retained while staging overlaps.
    private sealed class FormAppearanceCandidate(PdfDocumentBuilder owner, PatternOperation operation,
        long appearanceBytes = 0, long textBytes = 0, long nodes = 0)
    {
        internal readonly PatternOperation Operation = operation;
        internal long Storage, AppearanceBytes = appearanceBytes, TextBytes = textBytes, Nodes = nodes;
        internal readonly List<(PdfFont Font, FormTextGlyphBounds[] Bounds)> CffInk = [];
        internal long CffInkStorage;
        internal readonly List<CopiedPdfObject> CurrentAppearances = [];
        internal void MarkCurrent(CopiedPdfObject appearance)
        {
            if (appearance.FormAppearanceCurrent) return;
            foreach (var previous in CurrentAppearances) { Work(); if (ReferenceEquals(previous, appearance)) return; }
            if (CurrentAppearances.Count == CurrentAppearances.Capacity)
            { int capacity = checked(Math.Max(4, CurrentAppearances.Capacity * 2)); Reserve(ImportArrayStorage(capacity, IntPtr.Size)); CurrentAppearances.Capacity = capacity; }
            Work(); CurrentAppearances.Add(appearance);
        }
        internal void Work(long amount = 1) => Operation.Charge(amount);
        internal void Reserve(long amount) { Operation.Reserve(amount); Storage = checked(Storage + amount); }
        internal void Release(long amount) { Storage -= amount; Operation.Release(amount); }
        internal void Node(long amount = 1)
        { Work(amount); RequireCapacity(owner.options.MaxFormNodes, checked(Nodes + amount), "MaxFormNodes", Operation.Name); Nodes += amount; }
        internal void Text(long amount)
        { Work(amount); RequireCapacity(owner.options.MaxFormTextBytes, checked(TextBytes + amount), "MaxFormTextBytes", Operation.Name); TextBytes += amount; }
        internal void Appearance(long amount)
        { Work(amount); RequireCapacity(owner.options.MaxFormAppearanceBytes, checked(AppearanceBytes + amount), "MaxFormAppearanceBytes", Operation.Name); AppearanceBytes += amount; }
        internal T[] Array<T>(int count, int size = 16)
        { if (count < 0 || count > System.Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Operation.Name); Reserve(ImportArrayStorage(count, size)); Work(count); var result=new T[count];if((object)result is byte[] bytes)Operation.OwnPlaintext(bytes);return result; }
        internal CopiedPdfValue Number(double value) { Node(); Reserve(128); return new(CopiedPdfKind.Number, real: value); }
        internal CopiedPdfValue Name(string value) { Node(); Reserve(128); return new(CopiedPdfKind.Name, bytes: Ascii(value)); }
        internal byte[] Ascii(string value)
        {
            Text(value.Length); var bytes = Array<byte>(value.Length, 1);
            for (int i = 0; i < bytes.Length; i++) { Work(); if (value[i] > 127) throw new InvalidOperationException("PDF syntax must be ASCII."); bytes[i] = (byte)value[i]; }
            return bytes;
        }
        internal CopiedPdfEntry Entry(string key, CopiedPdfValue value) { Node(); return new(Ascii(key), value); }
        internal CopiedPdfValue Dictionary(CopiedPdfEntry[] entries) { Node(entries.Length + 1L); Reserve(128); return new(CopiedPdfKind.Dictionary, entries: entries); }
        internal int ReferenceDepthLimit => owner.options.MaxFormDepth;
        internal PdfException Unsupported() => new("UnsupportedFeature", Operation.Name, featureId: "PDF-041");
        internal PdfException Malformed() => new("MalformedInput", Operation.Name, featureId: "PDF-041");
        internal void DropCffInk()
        { CffInk.Clear(); CffInk.Capacity = 0; Release(CffInkStorage); CffInkStorage = 0; }
    }

    private sealed record FormPlainTextAppearancePlan(CopiedPdfObject Appearance,
        FontUse Font, int TextUnits);

    // Font membership/proxy allocation is staged by the outer form transaction;
    // this method never publishes FontUse, CID, widget, field or batch state.
    private FormPlainTextAppearancePlan PlanFormPlainTextAppearance(FormAppearanceCandidate c,
        Page page, PdfFormWidgetInfo widget, PdfFormTextStyle style, PdfFormQuadding quadding,
        string text, FontUse use, CopiedPdfValue fontReference, CopiedPdfObject? nativeAppearance,
        bool replaceNative, CancellationToken token)
    {
        c.Work(); ArgumentNullException.ThrowIfNull(style); ArgumentNullException.ThrowIfNull(text);
        var font = style.Font ?? throw new ArgumentException("A font is required.", nameof(style));
        if (!ReferenceEquals(font.Owner, this) || !ReferenceEquals(use.Font, font))
            throw new ArgumentException("A live font from this builder is required.", nameof(style));
        _ = font.Program;
        var metrics = font.Metrics ?? throw c.Unsupported();
        if (font.Unicode is not null || use.Shaped || font.Options.EmbeddingMode != PdfFontEmbeddingMode.Full)
            throw c.Unsupported(); // I43-01 uses the settled Full/basic DA profile.
        if (style.FontSize is <= 0 or > 1000) throw c.Unsupported(); // Auto-size belongs to I43-02.
        if (style.Red is < 0 or > 1 || style.Green is < 0 or > 1 || style.Blue is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(style));
        if (quadding is < PdfFormQuadding.Left or > PdfFormQuadding.Right)
            throw new ArgumentOutOfRangeException(nameof(quadding));
        if (metrics.Glyphs.Length != 95 || metrics.Widths.Length != 95) throw c.Unsupported();
        RequireCapacity(options.MaxTextCodeUnitsPerRun, text.Length, "MaxTextCodeUnitsPerRun", c.Operation.Name);
        RequireCapacity(options.MaxLifetimeTextCodeUnits - lifetimeTextUnits, text.Length, "MaxLifetimeTextCodeUnits", c.Operation.Name);
        c.Text(text.Length);
        decimal size = SerializedMetric(style.FontSize), advance = 0;
        if (size <= 0) throw c.Unsupported();
        var codes = c.Array<ushort>(text.Length, sizeof(ushort));
        for (int i = 0; i < text.Length; i++)
        {
            c.Work(); char code = text[i];
            if (code is < ' ' or > '~' || metrics.Glyphs[code - 32] == 0) throw c.Unsupported();
            codes[i] = code;
            advance = checked(advance + SerializedMetric(metrics.Widths[code - 32]) * size / 1000m);
        }
        decimal width = FormAppearanceDimension(widget.Rectangle.Right - widget.Rectangle.Left, c);
        decimal height = FormAppearanceDimension(widget.Rectangle.Top - widget.Rectangle.Bottom, c);
        if (widget.Rotation is not (0 or 90 or 180 or 270)) throw c.Malformed();
        decimal logicalWidth = widget.Rotation is 90 or 270 ? height : width;
        decimal logicalHeight = widget.Rotation is 90 or 270 ? width : height;
        decimal innerWidth = logicalWidth - 6, innerHeight = logicalHeight - 6;
        decimal ascent = SerializedMetric(metrics.Ascent) * size / 1000m;
        decimal descent = SerializedMetric(metrics.Descent) * size / 1000m;
        if (innerWidth <= 0 || innerHeight <= 0 || advance > innerWidth || ascent - descent > innerHeight)
            throw c.Unsupported();
        decimal x = 3 + (quadding == PdfFormQuadding.Center ? (innerWidth - advance) / 2
            : quadding == PdfFormQuadding.Right ? innerWidth - advance : 0);
        decimal y = 3 + (innerHeight - (ascent - descent)) / 2 - descent;
        c.Reserve(512);

        CopiedPdfValue? nativeResources = null;
        FormAppearanceMapping? nativeMapping = null;
        if (nativeAppearance is not null && !replaceNative)
        {
            nativeMapping = FormNativeAppearanceMapping(c, nativeAppearance.Value, width, height);
            nativeResources = FormAppearanceEntry(c, nativeAppearance.Value, "Resources");
        }
        RequireFormGlyphInkFit(c, font, codes, size, SerializedMetric(x), SerializedMetric(y), widget.Rotation, width, height, nativeMapping, token);
        string? inverseOperator = nativeMapping is { } mapping ? FormAppearanceInverseOperator(c, mapping) : null;
        string key = FormAppearanceFontKey(c, nativeResources, fontReference);
        CopiedPdfValue resources = MergeFormAppearanceFont(c, nativeResources, key, fontReference);
        const int recordingStorage = 256 + 8192 + 512;
        c.Reserve(recordingStorage);
        TextRun? run = new TextRun(use, codes, size, key);
        CommandChunk? chunk = new CommandChunk();
        chunk.Commands[0] = new(VectorOperator.Text, SerializedMetric(x), SerializedMetric(y), default, 0, 0, 0, 0, run);
        chunk.Count = 1;
        PageContent? content = new PageContent { First = chunk, Last = chunk, Count = 1 };
        byte[] program;
        try
        {
            if (nativeAppearance is not null && !replaceNative)
            {
                byte[] variable = FormAppearanceProgram(c, () => Variable(), accountAppearance: false);
                try { program = RewriteFormNativeTextAppearance(c, page, nativeAppearance, variable, token); }
                finally { long held = ImportArrayStorage(variable.Length, 1); variable = []; c.Release(held); }
            }
            else program = FormAppearanceProgram(c, () => Canonical());
        }
        finally { content = null; chunk = null; run = null; c.Release(recordingStorage); }

        var dictionary = FormPlainAppearanceDictionary(c, nativeAppearance is not null && !replaceNative ? nativeAppearance.Value : null,
            resources, width, height, program.Length);
        c.Reserve(256); c.Node();
        var result = new CopiedPdfObject(-1, CopiedPdfStreamKind.Appearance) { Value = dictionary, Stream = program,
            FormAppearanceStorage = checked(256 + ImportArrayStorage(program.Length, 1)),
            FormAppearanceCanonical = nativeAppearance is null || replaceNative || nativeAppearance.FormAppearanceCanonical };
        c.Reserve(128); c.Operation.Check();
        c.Release(ImportArrayStorage(codes.Length, sizeof(ushort)));
        return new(result, use, text.Length);

        IEnumerable<string> Variable()
        {
            yield return "/Tx BMC\nq\n";
            if (inverseOperator is not null) yield return inverseOperator;
            if (widget.Rotation == 90) yield return "0 1 -1 0 " + F(width) + " 0 cm\n";
            else if (widget.Rotation == 180) yield return "-1 0 0 -1 " + F(width) + " " + F(height) + " cm\n";
            else if (widget.Rotation == 270) yield return "0 -1 1 0 0 " + F(height) + " cm\n";
            yield return "3 3 " + F(innerWidth) + " " + F(innerHeight) + " re W n\n";
            yield return F(style.Red) + " " + F(style.Green) + " " + F(style.Blue) + " rg\n";
            yield return "BT 0 Tr 0 Tc 0 Tw 100 Tz 0 Ts ET\n";
            foreach (var fragment in PatternScopeAuthoredFragments(content, c.Work)) yield return fragment;
            yield return "Q\nEMC\n";
        }
        IEnumerable<string> Canonical()
        {
            yield return "q\n1 1 1 rg\n0 0 " + F(width) + " " + F(height) + " re f\n";
            yield return "0 0 0 RG\n1 w\n0.5 0.5 " + F(width - 1) + " " + F(height - 1) + " re S\n";
            foreach (var fragment in Variable()) yield return fragment;
            yield return "Q\n";
        }
        string F(decimal value)
        { c.Work(64); return SerializedMetric(value).ToString("0.######", CultureInfo.InvariantCulture); }
    }

    private static decimal FormAppearanceDimension(double value, FormAppearanceCandidate c)
    {
        c.Work(); if (!double.IsFinite(value) || value <= 0 || value > 1_000_000) throw c.Unsupported();
        return SerializedMetric((decimal)value);
    }

    private byte[] FormAppearanceProgram(FormAppearanceCandidate c, Func<IEnumerable<string>> fragments, bool accountAppearance = true)
    {
        // Fragment strings/iterator frames are short-lived, with fixed reserved
        // overlap; retained output is separately reserved before its allocation.
        const int scratch = 8192; c.Reserve(scratch);
        try
        {
            long length = 0;
            foreach (string fragment in fragments()) { c.Work(fragment.Length); length = checked(length + fragment.Length); }
            RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", c.Operation.Name);
            if (accountAppearance) c.Appearance(length);
            if (length > Array.MaxLength) throw ContentLimit("MaxFormAppearanceBytes", c.Operation.Name);
            var result = c.Array<byte>((int)length, 1); int at = 0;
            foreach (string fragment in fragments())
                for (int i = 0; i < fragment.Length; i++)
                { c.Work(); if (fragment[i] > 127 || at >= result.Length) throw new InvalidOperationException("Appearance count and emission differ."); result[at++] = (byte)fragment[i]; }
            if (at != result.Length) throw new InvalidOperationException("Appearance count and emission differ.");
            return result;
        }
        finally { c.Release(scratch); }
    }

    private static CopiedPdfValue FormAppearanceResolve(FormAppearanceCandidate c, CopiedPdfValue value)
    {
        int depth = 0;
        while (value.Kind == CopiedPdfKind.Reference)
        {
            c.Node(); if (++depth > c.ReferenceDepthLimit) throw ContentLimit("MaxFormDepth", c.Operation.Name);
            value = value.Target?.Value ?? throw c.Malformed();
        }
        return value;
    }
    private static CopiedPdfValue? FormAppearanceEntry(FormAppearanceCandidate c, CopiedPdfValue dictionary, string name)
    {
        dictionary = FormAppearanceResolve(c, dictionary);
        if (dictionary.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
        foreach (var entry in dictionary.Entries)
        {
            c.Work(entry.Name.Length + name.Length + 1L); if (entry.Name.Length != name.Length) continue;
            bool same = true; for (int i = 0; i < name.Length; i++) if (entry.Name[i] != name[i]) { same = false; break; }
            if (same) return entry.Value;
        }
        return null;
    }
    private string FormAppearanceFontKey(FormAppearanceCandidate c, CopiedPdfValue? resources, CopiedPdfValue fontReference)
    {
        CopiedPdfValue? fonts = resources is null ? null : FormAppearanceEntry(c, resources, "Font");
        if (fonts is not null) fonts = FormAppearanceResolve(c, fonts);
        if (fonts is not null && fontReference.Target?.FormFont is { } font)
            foreach (var entry in fonts.Entries)
            {
                c.Node(); if (!ReferenceEquals(entry.Value.Target?.FormFont, font)
                    || entry.Value.Target!.FormFontShaped != fontReference.Target!.FormFontShaped) continue;
                c.Reserve(128L + 2L * entry.Name.Length);
                return System.Text.Encoding.ASCII.GetString(entry.Name);
            }
        for (int index = 1; ; index++)
        {
            c.Node(); c.Reserve(128); string key = "AMFT" + index.ToString(CultureInfo.InvariantCulture);
            bool used = false;
            if (fonts is not null)
            {
                if (fonts.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
                foreach (var entry in fonts.Entries)
                {
                    c.Work(entry.Name.Length + key.Length + 1L);
                    if (entry.Name.Length != key.Length) continue;
                    bool equal = true; for (int i = 0; i < key.Length; i++) if (entry.Name[i] != key[i]) { equal = false; break; }
                    if (equal) { used = true; break; }
                }
            }
            if (!used) return key;
        }
    }
    private CopiedPdfValue MergeFormAppearanceFont(FormAppearanceCandidate c, CopiedPdfValue? original,
        string key, CopiedPdfValue font)
    {
        CopiedPdfValue? source = original is null ? null : FormAppearanceResolve(c, original);
        CopiedPdfValue? oldFonts = source is null ? null : FormAppearanceEntry(c, source, "Font");
        if (oldFonts is not null) oldFonts = FormAppearanceResolve(c, oldFonts);
        if (oldFonts is not null && oldFonts.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
        if (oldFonts is not null && FormAppearanceEntry(c, oldFonts, key) is not null) return source!;
        var fonts = c.Array<CopiedPdfEntry>((oldFonts?.Entries.Length ?? 0) + 1, 24);
        for (int i = 0; i < fonts.Length - 1; i++) { c.Node(); fonts[i] = oldFonts!.Entries[i]; }
        fonts[^1] = c.Entry(key, font);
        int count = 1; if (source is not null) foreach (var entry in source.Entries) { c.Work(); if (!entry.Name.AsSpan().SequenceEqual("Font"u8)) count++; }
        var resources = c.Array<CopiedPdfEntry>(count, 24); int at = 0;
        if (source is not null) foreach (var entry in source.Entries) { c.Node(); if (!entry.Name.AsSpan().SequenceEqual("Font"u8)) resources[at++] = entry; }
        resources[at] = c.Entry("Font", c.Dictionary(fonts));
        return c.Dictionary(resources);
    }
    private CopiedPdfValue FormPlainAppearanceDictionary(FormAppearanceCandidate c, CopiedPdfValue? native,
        CopiedPdfValue resources, decimal width, decimal height, int length)
    {
        if (native is not null)
        {
            native = FormAppearanceResolve(c, native); int count = 2;
            foreach (var entry in native.Entries) { c.Work(); if (!Replace(entry.Name)) count++; }
            var entries = c.Array<CopiedPdfEntry>(count, 24); int at = 0;
            foreach (var entry in native.Entries) { c.Node(); if (!Replace(entry.Name)) entries[at++] = entry; }
            entries[at++] = c.Entry("Resources", resources); entries[at] = c.Entry("Length", c.Number(length));
            return c.Dictionary(entries);
        }
        var canonical = c.Array<CopiedPdfEntry>(6, 24);
        canonical[0] = c.Entry("Type", c.Name("XObject")); canonical[1] = c.Entry("Subtype", c.Name("Form"));
        var box = c.Array<CopiedPdfValue>(4, IntPtr.Size);
        box[0] = c.Number(0); box[1] = c.Number(0); box[2] = c.Number((double)width); box[3] = c.Number((double)height);
        c.Reserve(128); canonical[2] = c.Entry("BBox", new(CopiedPdfKind.Array, items: box));
        canonical[3] = c.Entry("Resources", resources); canonical[4] = c.Entry("Length", c.Number(length));
        var matrix = c.Array<CopiedPdfValue>(6, IntPtr.Size);
        for (int i = 0; i < matrix.Length; i++) matrix[i] = c.Number(i is 0 or 3 ? 1 : 0);
        c.Reserve(128); canonical[5] = c.Entry("Matrix", new(CopiedPdfKind.Array, items: matrix));
        return c.Dictionary(canonical);

        static bool Replace(byte[] name) => name.AsSpan().SequenceEqual("Resources"u8) || name.AsSpan().SequenceEqual("Length"u8)
            || name.AsSpan().SequenceEqual("Filter"u8) || name.AsSpan().SequenceEqual("DecodeParms"u8) || name.AsSpan().SequenceEqual("DL"u8);
    }
}
