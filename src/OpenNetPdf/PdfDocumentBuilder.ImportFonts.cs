using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The source reader admits widths/ToUnicode for every resource, including unused fonts.
    // This additional boundary admits rendering semantics and the independently owned program.
    private ImportedFontGlyphInfo ValidateImportedFont(CopiedPdfValue font, PdfImportOptions limits,
        CancellationToken token, long started, TimeSpan deadline, ref long work,
        Action<long> charge, string operation = "ImportPages", bool legacyExplicitProfile = false)
    {
        const long temporary = 8192; // Admission object, callbacks, names and bounded stack scratch.
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline)
            throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
        if (temporary > options.MaxAccountedStorageBytes - liveStorage)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
        importOperation?.PreflightStorage(temporary);
        importOperation?.ChangeStorage(temporary);
        liveStorage += temporary;
        ImportedFontAdmission? admission = null;
        try
        {
            // Work is owned by the ref counter, not both that counter and the supplied callback.
            admission = new(this, token, started, deadline, work, operation);
            admission.Validate(font, legacyExplicitProfile);
            return admission.GlyphInfo;
        }
        finally
        {
            if (admission is not null) work = admission.Work;
            var scratch = (admission?.Program?.Storage ?? 0) + (admission?.AdditionalStorage ?? 0);
            admission = null;
            liveStorage -= scratch + temporary;
            importOperation?.ChangeStorage(-scratch - temporary);
        }
    }

    private readonly record struct ImportedFontGlyphInfo(bool Identity, int GlyphCount, byte[]? CidToGid = null,
        bool LegacySubset = false, ulong AllowedLow = 0, ulong AllowedHigh = 0)
    {
        internal void ValidateCode(int code, string operation = "ImportPages")
        {
            if (code is < 0 or > 65535 || (Identity && code >= GlyphCount))
                throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            if (LegacySubset && !LegacyReaderCodeAllowed(code, AllowedLow, AllowedHigh))
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013");
            if (CidToGid is { } map)
            {
                if (code >= map.Length / 2) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
                var glyph = (map[2 * code] << 8) | map[2 * code + 1];
                if (glyph >= GlyphCount) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
                if (glyph == 0) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013");
            }
        }
    }

    private sealed partial class ImportedFontAdmission(PdfDocumentBuilder owner, CancellationToken token,
        long started, TimeSpan deadline, long work, string operation)
    {
        internal FontValidation? Program;
        internal long Work = work;
        internal ImportedFontGlyphInfo GlyphInfo;
        internal long AdditionalStorage;
        internal Action<long>? ExternalCharge;

        internal void Validate(CopiedPdfValue root, bool legacyExplicitProfile)
        {
            var font = Dictionary(root);
            RequireName(font, "Type", "Font");
            var subtype = Required(font, "Subtype");
            var composite = IsName(subtype, "Type0");
            var cff = IsName(subtype, "Type1");
            if (!composite && !cff && !IsName(subtype, "TrueType")) throw Unsupported();
            Keys(font, composite
                ? "Type Subtype BaseFont Encoding DescendantFonts ToUnicode"
                : "Type Subtype BaseFont FirstChar LastChar Widths FontDescriptor Encoding ToUnicode Name");
            var baseName = Name(Required(font, "BaseFont"));
            var programName = baseName;
            byte[]? fullName = null;
            if (TryGet(font, "Name", out var resourceName)) Name(resourceName);
            RequireStream(Required(font, "ToUnicode"), CopiedPdfStreamKind.UnicodeMap);
            CopiedPdfValue descendant = font;
            if (composite)
            {
                RequireName(font, "Encoding", "Identity-H");
                var descendants = Array(Required(font, "DescendantFonts"));
                if (descendants.Items.Length != 1) throw Malformed();
                descendant = Dictionary(descendants.Items[0]);
                Keys(descendant, "Type Subtype BaseFont CIDSystemInfo FontDescriptor DW W CIDToGIDMap");
                RequireName(descendant, "Type", "Font");
                RequireName(descendant, "Subtype", "CIDFontType2");
                programName = Name(Required(descendant, "BaseFont"));
                ValidateName(programName);
                if (!SameName(baseName, programName))
                {
                    // MuPDF can use the full name on Type0 and the PostScript name on its descendant.
                    if (TryGet(descendant, "CIDToGIDMap", out var aliasMap) && !IsName(aliasMap, "Identity")) throw Malformed();
                    ValidateName(baseName, allowSpace: true);
                    Tick(baseName.Length + (long)programName.Length);
                    if (baseName.AsSpan().Contains((byte)'+') || programName.AsSpan().Contains((byte)'+')) throw Malformed();
                    fullName = baseName;
                }
                var info = Dictionary(Required(descendant, "CIDSystemInfo"));
                Keys(info, "Registry Ordering Supplement");
                String(Required(info, "Registry")); String(Required(info, "Ordering"));
                if (Integer(Required(info, "Supplement")) < 0) throw Malformed();
                if (TryGet(descendant, "DW", out var dw)) Number(dw);
                if (TryGet(descendant, "W", out var widths)) CidWidths(widths);
            }
            else
            {
                ValidateName(baseName);
                SimpleWidths(font);
            }

            var descriptor = Dictionary(Required(descendant, "FontDescriptor"));
            Keys(descriptor, "Type FontName Flags FontBBox ItalicAngle Ascent Descent Leading CapHeight XHeight StemV StemH AvgWidth MaxWidth MissingWidth FontFile FontFile2 FontFile3 CharSet");
            RequireName(descriptor, "Type", "FontDescriptor");
            if (!SameName(baseName, Name(Required(descriptor, "FontName")))) throw Malformed();
            var flags = Integer(Required(descriptor, "Flags"));
            // Exactly one of symbolic/nonsymbolic must be selected; reserved bits are invalid.
            if (flags < 0 || (flags & ~0x7006fL) != 0 || ((flags & 4) != 0) == ((flags & 32) != 0))
                throw Malformed();
            var box = Array(Required(descriptor, "FontBBox"));
            if (box.Items.Length != 4) throw Malformed();
            var left = Number(box.Items[0]); var bottom = Number(box.Items[1]);
            if (left > Number(box.Items[2]) || bottom > Number(box.Items[3])) throw Malformed();
            Number(Required(descriptor, "ItalicAngle"));
            var ascent = Number(Required(descriptor, "Ascent"));
            var descent = Number(Required(descriptor, "Descent"));
            if (ascent < descent) throw Malformed();
            if (TryGet(descriptor, "CapHeight", out var capHeight))
            {
                if (Number(capHeight) < 0) throw Malformed();
            }
            // This embedded Identity-H profile keeps its outlines, widths and glyph mapping.
            else if (fullName is null) throw Malformed();
            if (Number(Required(descriptor, "StemV")) < 0) throw Malformed();
            foreach (var entry in descriptor.Entries)
            {
                Tick();
                if (Equal(entry.Name, "Leading") || Equal(entry.Name, "XHeight") || Equal(entry.Name, "StemH")
                    || Equal(entry.Name, "AvgWidth") || Equal(entry.Name, "MaxWidth") || Equal(entry.Name, "MissingWidth"))
                    Number(entry.Value);
            }
            if (TryGet(descriptor, "CharSet", out var charset)) String(charset);
            if (TryGet(descriptor, "FontFile", out _) || TryGet(descriptor, cff ? "FontFile2" : "FontFile3", out _)) throw Unsupported();
            if (!TryGet(descriptor, cff ? "FontFile3" : "FontFile2", out var file)) throw Unsupported();
            var stream = RequireStream(file, CopiedPdfStreamKind.FontProgram);
            Keys(Dictionary(stream.Value), cff ? "Length Length1 Subtype Filter DecodeParms" : "Length Length1 Filter DecodeParms");
            if (cff) RequireName(stream.Value, "Subtype", "OpenType");
            if (Integer(Required(stream.Value, "Length")) != stream.Stream!.Length) throw Malformed();
            var programBytes = stream.DecodedValidation ?? stream.Stream!;
            if (TryGet(stream.Value, "Length1", out var length1) && length1.Kind != CopiedPdfKind.Null && Integer(length1) != programBytes.Length)
                throw Malformed();
            if (composite && TryGet(descendant, "CIDToGIDMap", out var explicitMap)
                && !IsName(explicitMap, "Identity") && !DereferenceNameKind(explicitMap))
            {
                ValidateExplicitComposite(font, descendant, descriptor, baseName, programBytes,
                    explicitMap, legacyExplicitProfile);
                return;
            }
            var fontLimits = new PdfFontOptions();
            if (programBytes.Length > fontLimits.MaxInputBytes) throw Limit("MaxInputBytes");
            Program = new FontValidation(owner, programBytes, programBytes.Length, fontLimits,
                token, started, Work, operation, Boundary) { OpenType = cff, ExternalWork = ExternalCharge };
            try
            {
                Program.Directory();
                if (cff != Program.IsCff) throw Unsupported();
                Program.ValidateImportedIdentity(programName);
                if (fullName is not null && !Program.MatchesImportedFullName(fullName)) throw Unsupported();
                if (composite) ValidateCidMap(descendant);
                else if (cff) ValidateCffEncoding(font, descriptor);
                else ValidateSimpleEncoding(font, flags);
            }
            finally { Work = Program.Work; }
        }

        private void ValidateCffEncoding(CopiedPdfValue font, CopiedPdfValue descriptor)
        {
            if (Integer(Required(font, "FirstChar")) != 32 || Integer(Required(font, "LastChar")) != 126) throw Unsupported();
            var encoding = Dictionary(Required(font, "Encoding"));
            Keys(encoding, "Type BaseEncoding Differences");
            if (TryGet(encoding, "Type", out var type) && !IsName(type, "Encoding")) throw Malformed();
            RequireName(encoding, "BaseEncoding", "WinAnsiEncoding");
            var differences = Array(Required(encoding, "Differences"));
            Span<bool> found = stackalloc bool[95]; found.Clear(); var code = -1;
            var metrics = Program!.CffMetrics();
            foreach (var item in differences.Items)
            {
                var value = Dereference(item); Tick();
                if (value.Kind == CopiedPdfKind.Number) { var selected = Integer(value); if (selected is < 32 or > 126) throw Unsupported(); code = (int)selected; continue; }
                if (code is < 32 or > 126 || found[code - 32] || !SameName(Name(value), metrics.CffNames![code - 32])) throw Unsupported();
                found[code++ - 32] = true;
            }
            var widths = Array(Required(font, "Widths"));
            for (var i = 0; i < 95; i++)
            { Tick(); if (!found[i] || Number(widths.Items[i]) != (double)metrics.Widths[i]) throw Unsupported(); }
            var fields = new[] { "Flags", "ItalicAngle", "Ascent", "Descent", "CapHeight", "StemV" };
            var expected = new[] { (decimal)metrics.Flags, metrics.ItalicAngle, metrics.Ascent, metrics.Descent, metrics.CapHeight, (decimal)metrics.StemV };
            for (var i = 0; i < fields.Length; i++) if (Number(Required(descriptor, fields[i])) != (double)expected[i]) throw Unsupported();
            var box = Array(Required(descriptor, "FontBBox"));
            if (Number(box.Items[0]) != (double)metrics.XMin || Number(box.Items[1]) != (double)metrics.YMin ||
                Number(box.Items[2]) != (double)metrics.XMax || Number(box.Items[3]) != (double)metrics.YMax) throw Unsupported();
        }

        private void ValidateCidMap(CopiedPdfValue descendant)
        {
            if (!TryGet(descendant, "CIDToGIDMap", out var map) || IsName(map, "Identity"))
            {
                GlyphInfo = new(true, Program!.ImportGlyphCount); return;
            }
            if (DereferenceNameKind(map)) throw Unsupported();
            var stream = RequireStream(map, CopiedPdfStreamKind.GlyphMap);
            Keys(Dictionary(stream.Value), "Length Filter DecodeParms");
            var data = stream.DecodedValidation ?? stream.Stream!;
            if (Integer(Required(stream.Value, "Length")) != stream.Stream!.Length) throw Malformed();
            if ((data.Length & 1) != 0) throw Malformed();
            if (data.Length > 131072) throw Unsupported();
            for (var at = 0; at < data.Length; at += 2)
            {
                Program!.ImportWork(2);
                var gid = (data[at] << 8) | data[at + 1];
                if (gid >= Program.ImportGlyphCount) throw Malformed();
            }
        }

        private void ValidateSimpleEncoding(CopiedPdfValue font, long flags)
        {
            // Symbol/default-font mapping is a separate remaining profile; ToUnicode is never
            // used to guess rendering glyphs. No platform or host-font fallback is performed.
            if ((flags & 4) != 0 || !TryGet(font, "Encoding", out var encoding)) throw Unsupported();
            encoding = Dereference(encoding);
            CopiedPdfValue? differences = null;
            byte[] basis;
            if (encoding.Kind == CopiedPdfKind.Name) basis = encoding.Bytes;
            else
            {
                encoding = Dictionary(encoding);
                Keys(encoding, "Type BaseEncoding Differences");
                if (TryGet(encoding, "Type", out var type) && !IsName(type, "Encoding")) throw Malformed();
                if (!TryGet(encoding, "BaseEncoding", out var baseEncoding)) throw Unsupported();
                basis = Name(baseEncoding);
                if (TryGet(encoding, "Differences", out var differencesValue)) differences = Array(differencesValue);
            }
            var encodingKind = Equal(basis, "WinAnsiEncoding") ? 0 : Equal(basis, "MacRomanEncoding") ? 1 : throw Unsupported();
            Span<int> glyphs = stackalloc int[256];
            for (var code = 0; code < 256; code++)
            {
                Program!.ImportWork(1);
                var scalar = ImportedEncodingScalar(encodingKind, code);
                glyphs[code] = scalar < 0 ? 0 : Program.ImportUnicodeGlyph(scalar);
            }
            if (differences is null) return;
            var current = -1;
            foreach (var item in differences.Items)
            {
                Program!.ImportWork(1);
                var value = Dereference(item);
                if (value.Kind == CopiedPdfKind.Number)
                {
                    var restart = Integer(value);
                    if (restart is < 0 or > 255) throw Malformed();
                    current = (int)restart;
                }
                else
                {
                    if (current is < 0 or > 255) throw Malformed();
                    glyphs[current++] = Program.ImportNamedGlyph(Name(value));
                }
            }
        }

        private void SimpleWidths(CopiedPdfValue font)
        {
            var first = Integer(Required(font, "FirstChar")); var last = Integer(Required(font, "LastChar"));
            if (first < 0 || last > 255 || first > last) throw Malformed();
            var widths = Array(Required(font, "Widths"));
            if (widths.Items.Length != last - first + 1) throw Malformed();
            foreach (var width in widths.Items) Number(width);
        }

        private void CidWidths(CopiedPdfValue value)
        {
            var widths = Array(value).Items;
            for (var at = 0; at < widths.Length;)
            {
                var first = Integer(widths[at++]);
                if (first is < 0 or > 65535 || at == widths.Length) throw Malformed();
                var next = Dereference(widths[at++]);
                if (next.Kind == CopiedPdfKind.Array)
                {
                    if (next.Items.Length == 0 || next.Items.Length > 65536 - first) throw Malformed();
                    foreach (var width in next.Items) Number(width);
                }
                else
                {
                    var last = Integer(next);
                    if (last < first || last > 65535 || at == widths.Length) throw Malformed();
                    Number(widths[at++]);
                }
            }
        }

        private CopiedPdfObject RequireStream(CopiedPdfValue value, CopiedPdfStreamKind kind)
        {
            Tick();
            if (value.Kind != CopiedPdfKind.Reference || value.Target is not { Stream: not null } target) throw Malformed();
            if (target.StreamKind != kind) throw Unsupported();
            return target;
        }

        private CopiedPdfValue Dereference(CopiedPdfValue value)
        {
            // The copied graph has already rejected cycles/depth overflow. Preserve that bound
            // here rather than traversing a caller-controlled chain recursively.
            while (value.Kind == CopiedPdfKind.Reference)
            {
                Tick();
                if (value.Target is not { Stream: null } target) throw Malformed();
                value = target.Value;
            }
            return value;
        }
        private CopiedPdfValue Dictionary(CopiedPdfValue value)
        { value = Dereference(value); if (value.Kind != CopiedPdfKind.Dictionary) throw Malformed(); return value; }
        private CopiedPdfValue Array(CopiedPdfValue value)
        { value = Dereference(value); if (value.Kind != CopiedPdfKind.Array) throw Malformed(); return value; }
        private byte[] Name(CopiedPdfValue value)
        { value = Dereference(value); if (value.Kind != CopiedPdfKind.Name) throw Malformed(); return value.Bytes; }
        private void String(CopiedPdfValue value)
        { value = Dereference(value); if (value.Kind != CopiedPdfKind.String) throw Malformed(); Tick(value.Bytes.Length); }
        private long Integer(CopiedPdfValue value)
        { value = Dereference(value); Tick(); if (value.Kind != CopiedPdfKind.Number || value.Integer is not { } number) throw Malformed(); return number; }
        private double Number(CopiedPdfValue value)
        { value = Dereference(value); Tick(); if (value.Kind != CopiedPdfKind.Number || !double.IsFinite(value.Real)) throw Malformed(); return value.Real; }
        private bool IsName(CopiedPdfValue value, string name)
        {
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { Stream: not null }) return false;
            value = Dereference(value); return value.Kind == CopiedPdfKind.Name && Equal(value.Bytes, name);
        }
        private bool DereferenceNameKind(CopiedPdfValue value)
        {
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { Stream: not null }) return false;
            return Dereference(value).Kind == CopiedPdfKind.Name;
        }
        private void RequireName(CopiedPdfValue value, string key, string name)
        { if (!IsName(Required(value, key), name)) throw Malformed(); }
        private CopiedPdfValue Required(CopiedPdfValue value, string key)
            => TryGet(value, key, out var result) ? result : throw Malformed();
        private bool TryGet(CopiedPdfValue value, string key, out CopiedPdfValue result)
        {
            foreach (var entry in value.Entries)
                if (Equal(entry.Name, key)) { result = entry.Value; return true; }
            result = null!; return false;
        }
        private void Keys(CopiedPdfValue value, string allowed)
        {
            foreach (var entry in value.Entries)
            {
                var found = false;
                for (var at = 0; at < allowed.Length;)
                {
                    var end = allowed.IndexOf(' ', at); if (end < 0) end = allowed.Length;
                    if (Equal(entry.Name, allowed.AsSpan(at, end - at))) { found = true; break; }
                    at = end + 1;
                }
                if (!found) throw Unsupported();
            }
        }
        private bool SameName(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            for (var i = 0; i < left.Length; i++) { Tick(); if (left[i] != right[i]) return false; }
            return true;
        }
        private bool Equal(byte[] left, ReadOnlySpan<char> right)
        {
            if (left.Length != right.Length) { Tick(); return false; }
            for (var i = 0; i < left.Length; i++) { Tick(); if (left[i] != right[i]) return false; }
            return true;
        }
        private void ValidateName(byte[] name, bool allowSpace = false)
        {
            if (name.Length is < 1 or > 127) throw Unsupported();
            foreach (var character in name)
            {
                Tick();
                if (character < (allowSpace ? 32 : 33) || character > 126 || character is 91 or 93 or 40 or 41 or 123 or 125 or 60 or 62 or 47 or 37)
                    throw Malformed();
            }
        }
        private void Boundary()
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline");
        }
        private void Tick(long amount = 1)
        {
            Boundary();
            if (Program is not null) { Program.ImportWork(amount); return; }
            if (ExternalCharge is not null)
            {
                for (long at = 0; at < amount; at += 1024)
                {
                    Boundary(); var step = Math.Min(1024, amount - at);
                    ExternalCharge(step); Work = checked(Work + step);
                }
                return;
            }
            for (long at = 0; at < amount; at += 1024)
            {
                Boundary(); owner.ChargeFontWork(Math.Min(1024, amount - at), ref Work, token, started, operation);
            }
        }
        private PdfException Malformed() => new("MalformedInput", operation, featureId: "PDF-001");
        private PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-012");
        private PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    }

    private sealed partial class FontValidation
    {
        internal int ImportGlyphCount => glyphCount;
        internal void ImportWork(long bytes)
        {
            for (long at = 0; at < bytes; at += 1024)
            {
                importBoundary?.Invoke();
                ChargeValidation(Math.Min(1024, bytes - at));
            }
        }
        internal int ImportUnicodeGlyph(int scalar) => IsCff
            ? scalar is >= 32 and <= 126 ? cffMapped[scalar - 32] : 0 : MappedGlyph(unicodeMap, scalar);

        internal bool MatchesImportedFullName(ReadOnlySpan<byte> pdfName)
        {
            // Directory() already validated name record offsets and lengths.
            var begin = Table(tableCount, 0x6e616d65).Begin;
            var records = UInt16(begin + 2);
            var strings = begin + UInt16(begin + 4);
            for (var i = 0; i < records; i++)
            {
                ImportWork(1);
                var entry = begin + 6 + 12 * i;
                var platform = UInt16(entry);
                var encoding = UInt16(entry + 2);
                if (UInt16(entry + 6) != 4 || (platform != 0 && !(platform == 3 && (encoding is 1 or 10)))
                    || UInt16(entry + 8) != 2 * pdfName.Length) continue;
                var start = strings + UInt16(entry + 10);
                ImportWork(pdfName.Length);
                var index = 0;
                while (index < pdfName.Length && UInt16(start + index * 2) == pdfName[index]) index++;
                if (index == pdfName.Length) return true;
            }
            return false;
        }

        internal void ValidateImportedIdentity(byte[] pdfName)
        {
            if (IsCff)
            {
                var selectedName = PostScriptName();
                if (pdfName.Length != selectedName.Length) throw CffUnsupported(0);
                for (var i = 0; i < pdfName.Length; i++) { ChargeCff(1); if (pdfName[i] != selectedName[i]) throw CffUnsupported(0); }
                return;
            }
            var tagged = pdfName.Length > 7 && pdfName[6] == '+';
            if (tagged)
            {
                for (var i = 0; i < 6; i++) if (pdfName[i] is < (byte)'A' or > (byte)'Z') throw Malformed(0);
                if (pdfName.AsSpan(7).IndexOf((byte)'+') >= 0) throw Unsupported(0);
            }
            else if (pdfName.AsSpan().IndexOf((byte)'+') >= 0) throw Unsupported(0);
            var internalName = PostScriptName();
            ImportWork(internalName.Length + pdfName.Length);
            var internalTagged = internalName.Length > 7 && internalName[6] == '+';
            if (internalTagged)
            {
                for (var i = 0; i < 6; i++) if (internalName[i] is < 'A' or > 'Z') throw Malformed(0);
                if (internalName.AsSpan(7).IndexOf('+') >= 0) throw Unsupported(0);
            }
            else if (internalName.AsSpan().IndexOf('+') >= 0) throw Unsupported(0);
            var same = Same(pdfName, internalName);
            if (!same && tagged)
                same = Same(pdfName.AsSpan(7), internalTagged ? internalName.AsSpan(7) : internalName.AsSpan());
            if (!same) throw Unsupported(0);
            var os2 = Table(tableCount, 0x4f532f32).Begin;
            if (tagged && UInt16(os2) >= 2 && (UInt16(os2 + 8) & 0x0100) != 0) throw Unsupported(os2 + 8);
            static bool Same(ReadOnlySpan<byte> bytes, ReadOnlySpan<char> text)
            {
                if (bytes.Length != text.Length) return false;
                for (var i = 0; i < bytes.Length; i++) if (bytes[i] != text[i]) return false;
                return true;
            }
        }

        internal int ImportNamedGlyph(byte[] name)
        {
            if (IsCff)
            {
                for (var gid = 0; gid < glyphCount; gid++) { ChargeCff(name.Length + 1); if (name.AsSpan().SequenceEqual(cffGlyphNames[gid])) return gid; }
                throw CffUnsupported(0);
            }
            if (name.AsSpan().SequenceEqual(".notdef"u8)) return 0;
            var (post, _) = Table(tableCount, 0x706f7374);
            if (UInt32(post) == 0x00020000)
            {
                var cursor = post + 34 + 2 * glyphCount;
                var customIndex = 258;
                // post version2 custom names are Pascal strings; Directory validated extents.
                var highest = 257;
                for (var gid = 0; gid < glyphCount; gid++) highest = Math.Max(highest, UInt16(post + 34 + 2 * gid));
                for (; customIndex <= highest; customIndex++)
                {
                    var size = data[cursor++]; Visit(cursor, size);
                    if (name.Length == size && data.AsSpan(cursor, size).SequenceEqual(name))
                        for (var gid = 0; gid < glyphCount; gid++)
                            if (UInt16(post + 34 + 2 * gid) == customIndex) return gid;
                    cursor += size;
                }
            }
            var scalar = ImportedGlyphScalar(name, this);
            if (scalar < 0) throw Unsupported(post);
            return ImportUnicodeGlyph(scalar);
        }
    }

    // ISO32000-1 AnnexD.2 PDF encodings, not operating-system code pages.
    // Glyph-name scalars derive from the repository's pinned Adobe Standard Latin
    // data. Copyright 2002-2019 Adobe (http://www.adobe.com/). BSD-3-Clause;
    // full notice is retained in ADOBE-STANDARD-LATIN-LICENSE.txt and packed with Core.
    internal static int ImportedEncodingScalar(int encoding, int code)
    {
        if (code < 32) return -1;
        if (code <= 126) return code;
        if (encoding == 0)
        {
            if (code == 127) return 0x2022;
            if (code == 160) return 0x20;
            if (code == 173) return 0x2d;
            ReadOnlySpan<int> extended = [0x20ac, 0x2022, 0x201a, 0x0192, 0x201e, 0x2026, 0x2020, 0x2021, 0x02c6, 0x2030, 0x0160, 0x2039, 0x0152, 0x2022, 0x017d, 0x2022, 0x2022, 0x2018, 0x2019, 0x201c, 0x201d, 0x2022, 0x2013, 0x2014, 0x02dc, 0x2122, 0x0161, 0x203a, 0x0153, 0x2022, 0x017e, 0x0178];
            return code < 160 ? extended[code - 128] : code;
        }
        if (code == 127) return -1;
        ReadOnlySpan<int> mac = [0x00c4, 0x00c5, 0x00c7, 0x00c9, 0x00d1, 0x00d6, 0x00dc, 0x00e1, 0x00e0, 0x00e2, 0x00e4, 0x00e3, 0x00e5, 0x00e7, 0x00e9, 0x00e8, 0x00ea, 0x00eb, 0x00ed, 0x00ec, 0x00ee, 0x00ef, 0x00f1, 0x00f3, 0x00f2, 0x00f4, 0x00f6, 0x00f5, 0x00fa, 0x00f9, 0x00fb, 0x00fc, 0x2020, 0x00b0, 0x00a2, 0x00a3, 0x00a7, 0x2022, 0x00b6, 0x00df, 0x00ae, 0x00a9, 0x2122, 0x00b4, 0x00a8, -1, 0x00c6, 0x00d8, -1, 0x00b1, -1, -1, 0x00a5, 0x00b5, -1, -1, -1, -1, -1, 0x00aa, 0x00ba, -1, 0x00e6, 0x00f8, 0x00bf, 0x00a1, 0x00ac, -1, 0x0192, -1, -1, 0x00ab, 0x00bb, 0x2026, 0x0020, 0x00c0, 0x00c3, 0x00d5, 0x0152, 0x0153, 0x2013, 0x2014, 0x201c, 0x201d, 0x2018, 0x2019, 0x00f7, -1, 0x00ff, 0x0178, 0x2044, 0x00a4, 0x2039, 0x203a, 0xfb01, 0xfb02, 0x2021, 0x00b7, 0x201a, 0x201e, 0x2030, 0x00c2, 0x00ca, 0x00c1, 0x00cb, 0x00c8, 0x00cd, 0x00ce, 0x00cf, 0x00cc, 0x00d3, 0x00d4, -1, 0x00d2, 0x00da, 0x00db, 0x00d9, 0x0131, 0x02c6, 0x02dc, 0x00af, 0x02d8, 0x02d9, 0x02da, 0x00b8, 0x02dd, 0x02db, 0x02c7];
        return mac[code - 128];
    }

    private static int ImportedGlyphScalar(byte[] name, FontValidation validation)
        =>ImportedGlyphScalar(name,validation.ImportWork);

    internal static int ImportedGlyphScalar(byte[] name,Action<long> work)
    {
        ReadOnlySpan<byte> names = "A AE Aacute Acircumflex Adieresis Agrave Aring Atilde B C Ccedilla D E Eacute Ecircumflex Edieresis Egrave Eth Euro F G H I Iacute Icircumflex Idieresis Igrave J K L Lslash M N Ntilde O OE Oacute Ocircumflex Odieresis Ograve Oslash Otilde P Q R S Scaron T Thorn U Uacute Ucircumflex Udieresis Ugrave V W X Y Yacute Ydieresis Z Zcaron a aacute acircumflex acute adieresis ae agrave ampersand aring asciicircum asciitilde asterisk at atilde b backslash bar braceleft braceright bracketleft bracketright breve brokenbar bullet c caron ccedilla cedilla cent circumflex colon comma copyright currency d dagger daggerdbl degree dieresis divide dollar dotaccent dotlessi e eacute ecircumflex edieresis egrave eight ellipsis emdash endash equal eth exclam exclamdown f fi five fl florin four fraction g germandbls grave greater guillemotleft guillemotright guilsinglleft guilsinglright h hungarumlaut hyphen i iacute icircumflex idieresis igrave j k l less logicalnot lslash m macron minus mu multiply n nine ntilde numbersign o oacute ocircumflex odieresis oe ogonek ograve one onehalf onequarter onesuperior ordfeminine ordmasculine oslash otilde p paragraph parenleft parenright percent period periodcentered perthousand plus plusminus q question questiondown quotedbl quotedblbase quotedblleft quotedblright quoteleft quoteright quotesinglbase quotesingle r registered ring s scaron section semicolon seven six slash space sterling t thorn three threequarters threesuperior tilde trademark two twosuperior u uacute ucircumflex udieresis ugrave underscore v w x y yacute ydieresis yen z zcaron zero"u8;
        ReadOnlySpan<ushort> scalars = [0x0041, 0x00c6, 0x00c1, 0x00c2, 0x00c4, 0x00c0, 0x00c5, 0x00c3, 0x0042, 0x0043, 0x00c7, 0x0044, 0x0045, 0x00c9, 0x00ca, 0x00cb, 0x00c8, 0x00d0, 0x20ac, 0x0046, 0x0047, 0x0048, 0x0049, 0x00cd, 0x00ce, 0x00cf, 0x00cc, 0x004a, 0x004b, 0x004c, 0x0141, 0x004d, 0x004e, 0x00d1, 0x004f, 0x0152, 0x00d3, 0x00d4, 0x00d6, 0x00d2, 0x00d8, 0x00d5, 0x0050, 0x0051, 0x0052, 0x0053, 0x0160, 0x0054, 0x00de, 0x0055, 0x00da, 0x00db, 0x00dc, 0x00d9, 0x0056, 0x0057, 0x0058, 0x0059, 0x00dd, 0x0178, 0x005a, 0x017d, 0x0061, 0x00e1, 0x00e2, 0x00b4, 0x00e4, 0x00e6, 0x00e0, 0x0026, 0x00e5, 0x005e, 0x007e, 0x002a, 0x0040, 0x00e3, 0x0062, 0x005c, 0x007c, 0x007b, 0x007d, 0x005b, 0x005d, 0x02d8, 0x00a6, 0x2022, 0x0063, 0x02c7, 0x00e7, 0x00b8, 0x00a2, 0x02c6, 0x003a, 0x002c, 0x00a9, 0x00a4, 0x0064, 0x2020, 0x2021, 0x00b0, 0x00a8, 0x00f7, 0x0024, 0x02d9, 0x0131, 0x0065, 0x00e9, 0x00ea, 0x00eb, 0x00e8, 0x0038, 0x2026, 0x2014, 0x2013, 0x003d, 0x00f0, 0x0021, 0x00a1, 0x0066, 0xfb01, 0x0035, 0xfb02, 0x0192, 0x0034, 0x2044, 0x0067, 0x00df, 0x0060, 0x003e, 0x00ab, 0x00bb, 0x2039, 0x203a, 0x0068, 0x02dd, 0x002d, 0x0069, 0x00ed, 0x00ee, 0x00ef, 0x00ec, 0x006a, 0x006b, 0x006c, 0x003c, 0x00ac, 0x0142, 0x006d, 0x00af, 0x2212, 0x00b5, 0x00d7, 0x006e, 0x0039, 0x00f1, 0x0023, 0x006f, 0x00f3, 0x00f4, 0x00f6, 0x0153, 0x02db, 0x00f2, 0x0031, 0x00bd, 0x00bc, 0x00b9, 0x00aa, 0x00ba, 0x00f8, 0x00f5, 0x0070, 0x00b6, 0x0028, 0x0029, 0x0025, 0x002e, 0x00b7, 0x2030, 0x002b, 0x00b1, 0x0071, 0x003f, 0x00bf, 0x0022, 0x201e, 0x201c, 0x201d, 0x2018, 0x2019, 0x201a, 0x0027, 0x0072, 0x00ae, 0x02da, 0x0073, 0x0161, 0x00a7, 0x003b, 0x0037, 0x0036, 0x002f, 0x0020, 0x00a3, 0x0074, 0x00fe, 0x0033, 0x00be, 0x00b3, 0x02dc, 0x2122, 0x0032, 0x00b2, 0x0075, 0x00fa, 0x00fb, 0x00fc, 0x00f9, 0x005f, 0x0076, 0x0077, 0x0078, 0x0079, 0x00fd, 0x00ff, 0x00a5, 0x007a, 0x017e, 0x0030];
        var index = 0;
        for (var at = 0; at < names.Length; index++)
        {
            var end = names[at..].IndexOf((byte)' ');
            if (end < 0) end = names.Length - at;
            work(end + 1);
            if (name.Length == end && names.Slice(at, end).SequenceEqual(name)) return scalars[index];
            at += end + 1;
        }
        return -1;
    }
}
