using System.Buffers.Binary;
using System.Text;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record SubsetPlan(PdfFont Font, byte[] Bytes, string Name, long Storage,
        UnicodeTrueTypeSubsetBounds? Bounds = null, UnicodeTrueTypeSubsetResult? UnicodeResult = null, bool ShapedOnly = false);
    // Save-guard-owned, never a persistent font cache. Cleared before releasing storage.
    private SubsetPlan?[]? saveSubsets;
    private long subsetStorage;

    private static PdfFontOptions SnapshotFontOptions(PdfFontOptions value)
    {
        if (value.EmbeddingMode is not PdfFontEmbeddingMode.Full and not PdfFontEmbeddingMode.Subset)
            throw new ArgumentOutOfRangeException(nameof(value.EmbeddingMode));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxSubsetBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxSubsetDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxSubsetEdges);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxCffIndexEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxCffGlyphNameBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxCffStepsPerGlyph);
        return new PdfFontOptions { LeaveOpen = value.LeaveOpen, MaxInputBytes = value.MaxInputBytes,
            MaxTables = value.MaxTables, MaxGlyphs = value.MaxGlyphs, EmbeddingMode = value.EmbeddingMode,
            MaxSubsetBytes = value.MaxSubsetBytes, MaxSubsetDepth = value.MaxSubsetDepth,
            MaxSubsetEdges = value.MaxSubsetEdges, MaxCffIndexEntries = value.MaxCffIndexEntries,
            MaxCffGlyphNameBytes = value.MaxCffGlyphNameBytes, MaxCffStepsPerGlyph = value.MaxCffStepsPerGlyph };
    }

    private void ValidateSubsetProfile(byte[] source, int length, CancellationToken token, long started,
        ref long work, string operation)
    {
        var n = FontU16(source, 4);
        for (var i = 0; i < n; i++)
        {
            ChargeFontWork(1, ref work, token, started, operation);
            var at = 12 + 16 * i; var tag = FontU32(source, at);
            if (tag is not (0x676c7966 or 0x6c6f6361 or 0x68656164 or 0x6d617870 or 0x686d7478 or
                0x68686561 or 0x636d6170 or 0x6e616d65 or 0x4f532f32 or 0x706f7374 or 0x63767420 or
                0x6670676d or 0x70726570 or 0x67617370 or 0x47444546 or 0x47504f53 or 0x47535542)) Refuse(at);
            var begin = (int)FontU32(source, at + 8); var size = (int)FontU32(source, at + 12);
            if ((tag == 0x68656164 && size != 54) || (tag == 0x6d617870 && (size != 32 || FontU32(source, begin) != 0x10000)) ||
                (tag == 0x68686561 && size != 36) || (tag == 0x4f532f32 && (size != 96 || FontU16(source, begin) != 4))) Refuse(at);
            if (tag == 0x4f532f32 && (FontU16(source, begin + 8) & 0x0300) != 0) Refuse(begin + 8);
            if (tag == 0x636d6170)
            {
                if (FontU16(source, begin) != 0 || FontU16(source, begin + 2) != 2 ||
                    FontU16(source, begin + 4) != 0 || FontU16(source, begin + 6) != 3 ||
                    FontU16(source, begin + 12) != 3 || FontU16(source, begin + 14) != 1 ||
                    FontU32(source, begin + 8) != FontU32(source, begin + 16)) Refuse(begin);
            }
            if (tag == 0x63767420 && (size & 1) != 0) Refuse(begin);
            if (tag == 0x67617370)
            {
                if (size < 4 || FontU16(source, begin) > 1 || size != 4 + 4 * FontU16(source, begin + 2)) Refuse(begin);
                var previous = -1;
                for (var j = 0; j < FontU16(source, begin + 2); j++)
                {
                    ChargeFontWork(1, ref work, token, started, operation);
                    var entry = begin + 4 + 4 * j; var ppem = FontU16(source, entry);
                    if (ppem <= previous || (FontU16(source, entry + 2) & ~15) != 0) Refuse(entry);
                    previous = ppem;
                }
            }
            if (tag == 0x6e616d65)
            {
                if (FontU16(source, begin) != 0) Refuse(begin);
                var count = FontU16(source, begin + 2);
                for (var j = 0; j < count; j++)
                {
                    ChargeFontWork(1, ref work, token, started, operation);
                    var entry = begin + 6 + 12 * j;
                    if (FontU16(source, entry) != 3 || FontU16(source, entry + 2) != 1 || FontU16(source, entry + 4) != 1033 ||
                        (FontU16(source, entry + 8) & 1) != 0) Refuse(entry);
                }
            }
        }
        void Refuse(int offset) => throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-012", sourceOffset: offset);
    }

    private SubsetPlan? FindSubset(PdfFont font, bool shaped = false)
    {
        if (saveSubsets is null) return null;
        foreach (var plan in saveSubsets) if (plan is not null && ReferenceEquals(plan.Font, font) && (font.Unicode is not null || plan.ShapedOnly == shaped)) return plan;
        return null;
    }

    private void PrepareSubsets(CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        PrepareShapedEncodings(token, started, deadline, ref work, operation);
        var count = 0;
        for (var use = usedFonts; use is not null; use = use.Next)
        { ChargeFontWork(1, ref work, token, started, operation); if (use.Id != 0 && use.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Subset) count++; }
        if (count == 0) return;
        var inventoryStorage = ArrayStorage(count, 8);
        Reserve(inventoryStorage); subsetStorage += inventoryStorage;
        saveSubsets = new SubsetPlan?[count];
        var slot = 0;
        for (var use = usedFonts; use is not null; use = use.Next)
        {
            if (use.Id == 0 || use.Font.Options.EmbeddingMode != PdfFontEmbeddingMode.Subset) continue;
            if (FindSubset(use.Font, use.Shaped) is not null) continue;
            if (use.Shaped || use.Font.Unicode is not null)
            {
                saveSubsets[slot++] = PrepareUnicodeSubset(use, slot, token, started, deadline, ref work, operation);
                continue;
            }
            var planner = new SubsetBuilder(this, use.Font, token, started, deadline, operation, work);
            try
            {
                var plan = planner.Build(slot);
                work = planner.Work;
                if (plan is not null) { saveSubsets[slot++] = plan; subsetStorage += plan.Storage; }
            }
            finally { work = planner.Work; planner.Dispose(); }
        }
        void Reserve(long amount)
        {
            CheckBoundary(token, started, deadline, operation);
            if (amount > options.MaxAccountedStorageBytes - liveStorage)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            liveStorage += amount;
        }
    }

    private void ReleaseSubsets()
    {
        ReleaseShapedEncodings();
        if (saveSubsets is not null)
            foreach (var plan in saveSubsets) plan?.UnicodeResult?.Dispose();
        saveSubsets = null;
        liveStorage -= subsetStorage; subsetStorage = 0;
    }
    private static ushort FontU16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(at, 2));
    private static uint FontU32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(at, 4));
    private static void FontW16(Span<byte> bytes, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.Slice(at, 2), checked((ushort)value));
    private static void FontW32(Span<byte> bytes, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.Slice(at, 4), value);

    private sealed class SubsetBuilder(PdfDocumentBuilder owner, PdfFont font, CancellationToken token,
        long started, TimeSpan deadline, string operation, long work) : IDisposable
    {
        internal long Work = work;
        private long storage, edges;
        private byte[]? selected, colors, shown;
        private int[]? locations, newLocations, points, contours, depths, nodes, cursors, limits;
        private byte[]? candidate;
        private readonly record struct Table(uint Tag, int Begin, int Length, int Output, int Size);
        private Table[]? tables;
        private int glyphs, glyf, metrics, hmtx;
        private long retained;
        private string? subsetName;

        private void Charge(long amount)
        { CheckBoundary(token, started, deadline, operation); owner.ChargeFontWork(amount, ref Work, token, started, operation); }
        private void Reserve(long amount)
        {
            Charge(1);
            if (amount > owner.options.MaxAccountedStorageBytes - owner.liveStorage) Limit("MaxAccountedStorageBytes");
            owner.liveStorage += amount; storage += amount;
        }
        private void Limit(string name) => throw new PdfException("ResourceLimitExceeded", operation, name, "PDF-080");
        private void Refuse() => throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-012");
        private int[] Integers(int count)
        { Reserve(ArrayStorage(count, 4)); Charge(count); return new int[count]; }
        private byte[] Bytes(int count)
        { Reserve(ArrayStorage(count)); Charge(count); return new byte[count]; }
        private (int Begin, int Length) SourceTable(uint tag)
        {
            var data = font.Program; var count = FontU16(data, 4);
            for (var i = 0; i < count; i++)
            { Charge(1); var at = 12 + 16 * i; if (FontU32(data, at) == tag) return ((int)FontU32(data, at + 8), (int)FontU32(data, at + 12)); }
            Refuse(); return default;
        }
        internal SubsetPlan? Build(int index)
        {
            // Fixed allowance: planner/plan, names, callbacks and bounded formatting context.
            Reserve(2048);
            shown = Bytes(95);
            for (var page = 0; page < owner.pageCount; page++)
            for (var chunk = owner.pages[page].Content?.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                Charge(1);
                if (chunk.Commands[i].Text is not { } run || run.Use.Shaped || !ReferenceEquals(run.Use.Font, font)) continue;
                foreach (var code in run.Codes) { Charge(1); shown[code - 32] = 1; }
            }
            for (var group = owner.transparencyGroups; group is not null; group = group.Next)
            {
                Charge(1); if (!group.Used) continue;
                for (var chunk = group.Content?.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    Charge(1); if (chunk.Commands[i].Text is not { } run || run.Use.Shaped || !ReferenceEquals(run.Use.Font, font)) continue;
                    foreach (var code in run.Codes) { Charge(1); shown[code - 32] = 1; }
                }
            }
            for (var pattern = owner.patterns; pattern is not null; pattern = pattern.Next)
            {
                Charge(1); if (!pattern.Used) continue;
                for (var chunk = pattern.Content?.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    Charge(1); if (chunk.Commands[i].Text is not { } run || run.Use.Shaped || !ReferenceEquals(run.Use.Font, font)) continue;
                    foreach (var code in run.Codes) { Charge(1); shown[code - 32] = 1; }
                }
            }
            for (var page = 0; page < owner.pageCount; page++)
            for (var stamp = owner.pages[page].Stamps; stamp is not null; stamp = stamp.Next)
            {
                Charge(1); if (stamp.FlattenPaint is not null || stamp.Paragraph is not null || stamp.Font!.Use.Shaped || !ReferenceEquals(stamp.Font!.Use.Font, font)) continue;
                foreach (var code in stamp.Codes) { Charge(1); shown[code - 32] = 1; }
            }
            var shownCount = 0; foreach (var bit in shown) { Charge(1); shownCount += bit; }
            if (shownCount == 0) return null;
            var original = font.Program;
            var head = SourceTable(0x68656164).Begin;
            var maxp = SourceTable(0x6d617870).Begin;
            glyphs = FontU16(original, maxp + 4); glyf = SourceTable(0x676c7966).Begin;
            hmtx = SourceTable(0x686d7478).Begin; metrics = FontU16(original, SourceTable(0x68686561).Begin + 34);
            selected = Bytes(glyphs); colors = Bytes(glyphs);
            locations = Integers(glyphs + 1); newLocations = Integers(glyphs + 1);
            points = Integers(glyphs); contours = Integers(glyphs); depths = Integers(glyphs);
            // Explicit DFS frames: node/cursor/end, bounded by both actual G and configured depth.
            var frames = (int)Math.Min(glyphs, (long)font.Options.MaxSubsetDepth + 1);
            nodes = Integers(frames); cursors = Integers(frames); limits = Integers(frames);
            var loca = SourceTable(0x6c6f6361).Begin; var shortLoca = FontU16(original, head + 50) == 0;
            for (var i = 0; i <= glyphs; i++) { Charge(1); locations[i] = shortLoca ? 2 * FontU16(original, loca + 2 * i) : checked((int)FontU32(original, loca + 4 * i)); }
            Visit(0);
            for (var i = 0; i < 95; i++) { Charge(1); if (shown[i] != 0) Visit(font.Metrics!.Glyphs[i]); }
            var glyphBytes = 0;
            for (var i = 0; i < glyphs; i++)
            { Charge(1); newLocations[i] = glyphBytes; if (selected[i] != 0) glyphBytes = checked(glyphBytes + ((locations[i + 1] - locations[i] + 1) & ~1)); }
            newLocations[glyphs] = glyphBytes;
            var compactLoca = glyphBytes <= 131070;
            var count = FontU16(original, 4); var kept = 0;
            for (var i = 0; i < count; i++) { Charge(1); var tag = FontU32(original, 12 + 16 * i); if (tag is not (0x47444546 or 0x47504f53 or 0x47535542)) kept++; }
            Reserve(ArrayStorage(kept, 20)); Charge(kept); tables = new Table[kept];
            Span<char> tagName = stackalloc char[6]; var tagIndex = index;
            if (index >= 308915776) Refuse();
            while (true)
            {
                tagIndex = index;
                for (var i = 5; i >= 0; i--) { tagName[i] = (char)('A' + tagIndex % 26); tagIndex /= 26; }
                if (!owner.CopiedSubsetTagInUse(tagName, Charge)) break;
                Charge(1);
                if (++index >= 308915776) Refuse();
            }
            subsetName = new string(tagName) + "+LibrarySubset-Regular";
            var nameSize = NameSize();
            var total = checked(12 + 16 * kept); var slot = 0;
            for (var i = 0; i < count; i++)
            {
                Charge(1); var at = 12 + 16 * i; var tag = FontU32(original, at);
                if (tag is 0x47444546 or 0x47504f53 or 0x47535542) continue;
                var size = checked((int)FontU32(original, at + 12));
                size = tag switch { 0x676c7966 => glyphBytes, 0x6c6f6361 => checked((glyphs + 1) * (compactLoca ? 2 : 4)),
                    0x636d6170 => 44 + 8 * shownCount, 0x6e616d65 => nameSize, 0x706f7374 => 32, _ => size };
                tables[slot++] = new Table(tag, (int)FontU32(original, at + 8), (int)FontU32(original, at + 12), total, size);
                total = checked(total + ((size + 3) & ~3));
            }
            // Insertion sort keeps the small closed directory deterministic without comparer allocations.
            for (var i = 1; i < kept; i++) { var t = tables[i]; var j = i; while (j > 0 && tables[j - 1].Tag > t.Tag) { Charge(1); tables[j] = tables[j - 1]; j--; } tables[j] = t; }
            // Reassign sorted offsets so physical layout follows directory order.
            total = 12 + 16 * kept;
            for (var i = 0; i < kept; i++) { var t = tables[i]; tables[i] = t with { Output = total }; total = checked(total + ((t.Size + 3) & ~3)); }
            if (total > font.Options.MaxSubsetBytes || total > Array.MaxLength) Limit("MaxSubsetBytes");
            candidate = Bytes(total);
            FontW32(candidate, 0, 0x10000); FontW16(candidate, 4, kept);
            var power = 1; var selector = 0; while (2 * power <= kept) { power *= 2; selector++; }
            FontW16(candidate, 6, 16 * power); FontW16(candidate, 8, selector); FontW16(candidate, 10, 16 * kept - 16 * power);
            foreach (var t in tables)
            {
                Charge(1);
                if (t.Tag == 0x676c7966)
                { for (var i = 0; i < glyphs; i++) { Charge(1); if (selected[i] != 0) Copy(glyf + locations[i], t.Output + newLocations[i], locations[i + 1] - locations[i]); } }
                else if (t.Tag == 0x6c6f6361)
                { for (var i = 0; i <= glyphs; i++) { Charge(1); if (compactLoca) FontW16(candidate, t.Output + 2 * i, newLocations[i] / 2); else FontW32(candidate, t.Output + 4 * i, (uint)newLocations[i]); } }
                else if (t.Tag == 0x636d6170) WriteCmap(t.Output, shownCount);
                else if (t.Tag == 0x6e616d65) WriteNames(t.Output);
                else { Copy(t.Begin, t.Output, t.Size); if (t.Tag == 0x706f7374) FontW32(candidate, t.Output, 0x30000); }
            }
            RewriteMetrics(compactLoca, shownCount);
            var outputHead = 0;
            for (var i = 0; i < tables.Length; i++)
            {
                var t = tables[i]; var at = 12 + 16 * i;
                FontW32(candidate, at, t.Tag); FontW32(candidate, at + 8, (uint)t.Output); FontW32(candidate, at + 12, (uint)t.Size);
                FontW32(candidate, at + 4, Checksum(t.Output, t.Size)); if (t.Tag == 0x68656164) outputHead = t.Output;
            }
            FontW32(candidate, outputHead + 8, unchecked(0xb1b0afba - Checksum(0, candidate.Length)));
            retained = ArrayStorage(candidate.Length) + 512;
            var result = new SubsetPlan(font, candidate, subsetName, retained);
            candidate = null; storage -= retained;
            return result;
        }

        private int maxInstructions, maxElements;
        private void Visit(int root)
        {
            if (colors![root] == 2) { selected![root] = 1; return; }
            var level = 0; Enter(root);
            while (level >= 0)
            {
                Charge(1); var node = nodes![level]; var begin = glyf + locations![node]; var end = glyf + locations[node + 1];
                if (cursors![level] < limits![level])
                {
                    var cursor = cursors[level]; var child = Component(ref cursor, end, out var flags);
                    cursors[level] = (flags & 32) != 0 ? cursor : end;
                    if (colors[child] == 1) Refuse();
                    if (colors[child] != 2)
                    {
                        if (level + 1 >= nodes.Length || level + 1 > font.Options.MaxSubsetDepth) Limit("MaxSubsetDepth");
                        level++; Enter(child);
                    }
                    continue;
                }
                if (begin != end && unchecked((short)FontU16(font.Program, begin)) < 0)
                {
                    var cursor = begin + 10; var count = 0; var nesting = 0; var p = 0; var c = 0; var instructions = false; ushort flags;
                    do
                    {
                        var child = Component(ref cursor, end, out flags); count++; instructions |= (flags & 256) != 0;
                        p = checked(p + points![child]); c = checked(c + contours![child]); nesting = Math.Max(nesting, 1 + depths![child]);
                    } while ((flags & 32) != 0);
                    if (p > ushort.MaxValue || c > ushort.MaxValue || nesting > ushort.MaxValue) Refuse();
                    points![node] = p; contours![node] = c; depths![node] = nesting;
                    if (nesting > font.Options.MaxSubsetDepth) Limit("MaxSubsetDepth");
                    maxElements = Math.Max(maxElements, count);
                    if (instructions) maxInstructions = Math.Max(maxInstructions, FontU16(font.Program, cursor));
                }
                colors[node] = 2; level--;
            }
            void Enter(int node)
            {
                Charge(1); colors[node] = 1; selected![node] = 1; nodes![level] = node;
                var begin = glyf + locations![node]; var end = glyf + locations[node + 1];
                cursors![level] = limits![level] = end;
                if (begin == end) return;
                var count = unchecked((short)FontU16(font.Program, begin));
                if (count < 0) { cursors[level] = begin + 10; return; }
                contours![node] = count; points![node] = count == 0 ? 0 : FontU16(font.Program, begin + 10 + 2 * (count - 1)) + 1;
                if (count != 0 || end - begin > 10) maxInstructions = Math.Max(maxInstructions, FontU16(font.Program, begin + 10 + 2 * count));
            }
        }
        // Count each examined edge in both closure and expanded-metric passes;
        // the work cap therefore includes shared and repeated component instances.
        private int Component(ref int cursor, int end, out ushort flags)
        {
            Charge(1); if (++edges > font.Options.MaxSubsetEdges) Limit("MaxSubsetEdges");
            if (cursor > end - 4) { Refuse(); }
            flags = FontU16(font.Program, cursor); var child = FontU16(font.Program, cursor + 2); cursor += 4;
            if (child >= glyphs) Refuse();
            cursor = checked(cursor + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 64) != 0 ? 4 : (flags & 128) != 0 ? 8 : 0));
            if (cursor > end) Refuse();
            return child;
        }
        private void Copy(int source, int destination, int count)
        {
            for (var at = 0; at < count; at += 1024)
            { var n = Math.Min(1024, count - at); Charge(n); font.Program.Slice(source + at, n).CopyTo(candidate!.AsSpan(destination + at)); }
        }
        private static string? ReplacementName(int id, string tagged) => id switch
        { 1 or 16 => "LibrarySubset", 2 or 17 => "Regular", 3 or 6 => tagged, 4 => "LibrarySubset-Regular", _ => null };
        private int NameSize()
        {
            var begin = SourceTable(0x6e616d65).Begin; var count = FontU16(font.Program, begin + 2); var size = 6 + 12 * count;
            for (var i = 0; i < count; i++)
            { Charge(1); var at = begin + 6 + 12 * i; var value = ReplacementName(FontU16(font.Program, at + 6), subsetName!); size = checked(size + (value is null ? FontU16(font.Program, at + 8) : 2 * value.Length)); }
            if (size > ushort.MaxValue) Refuse(); return size;
        }
        private void WriteNames(int output)
        {
            var begin = SourceTable(0x6e616d65).Begin; var count = FontU16(font.Program, begin + 2); var strings = FontU16(font.Program, begin + 4);
            var next = 6 + 12 * count; var used = 0;
            FontW16(candidate!, output + 2, count); FontW16(candidate!, output + 4, next);
            for (var i = 0; i < count; i++)
            {
                Charge(1); var at = begin + 6 + 12 * i; var target = output + 6 + 12 * i;
                Copy(at, target, 8); var value = ReplacementName(FontU16(font.Program, at + 6), subsetName!);
                var size = value is null ? FontU16(font.Program, at + 8) : 2 * value.Length;
                FontW16(candidate!, target + 8, size); FontW16(candidate!, target + 10, used);
                if (value is null) Copy(begin + strings + FontU16(font.Program, at + 10), output + next + used, size);
                else for (var j = 0; j < value.Length; j++) { Charge(1); FontW16(candidate!, output + next + used + 2 * j, value[j]); }
                used += size;
            }
        }
        private void WriteCmap(int output, int count)
        {
            FontW16(candidate!, output + 2, 2); FontW16(candidate!, output + 4, 0); FontW16(candidate!, output + 6, 3); FontW32(candidate!, output + 8, 20);
            FontW16(candidate!, output + 12, 3); FontW16(candidate!, output + 14, 1); FontW32(candidate!, output + 16, 20);
            var sub = output + 20; var segments = count + 1;
            FontW16(candidate!, sub, 4); FontW16(candidate!, sub + 2, 16 + 8 * segments); FontW16(candidate!, sub + 6, 2 * segments);
            var power = 1; var selector = 0; while (power * 2 <= segments) { power *= 2; selector++; }
            FontW16(candidate!, sub + 8, 2 * power); FontW16(candidate!, sub + 10, selector); FontW16(candidate!, sub + 12, 2 * segments - 2 * power);
            var slot = 0;
            for (var i = 0; i <= 95; i++)
            {
                Charge(1); if (i < 95 && shown![i] == 0) continue;
                var code = i == 95 ? 65535 : i + 32; var gid = i == 95 ? 0 : font.Metrics!.Glyphs[i];
                FontW16(candidate!, sub + 14 + 2 * slot, code);
                FontW16(candidate!, sub + 16 + 2 * segments + 2 * slot, code);
                FontW16(candidate!, sub + 16 + 4 * segments + 2 * slot, (gid - code) & 65535); slot++;
            }
        }
        private int Output(uint tag) { foreach (var t in tables!) { Charge(1); if (t.Tag == tag) return t.Output; } Refuse(); return 0; }
        private void Signed(int at, int value) { if (value < short.MinValue || value > short.MaxValue) Refuse(); FontW16(candidate!, at, value & 65535); }
        private void RewriteMetrics(bool shortLoca, int shownCount)
        {
            var head = Output(0x68656164); FontW32(candidate!, head + 8, 0); FontW16(candidate!, head + 50, shortLoca ? 0 : 1);
            var minX = int.MaxValue; var minY = int.MaxValue; var maxX = int.MinValue; var maxY = int.MinValue;
            var left = int.MaxValue; var right = int.MaxValue; var extent = int.MinValue;
            var simplePoints = 0; var simpleContours = 0; var compositePoints = 0; var compositeContours = 0; var depth = 0;
            for (var i = 0; i < glyphs; i++)
            {
                Charge(1); if (selected![i] == 0) continue;
                var at = glyf + locations![i]; var end = glyf + locations[i + 1]; if (at == end) continue;
                if (unchecked((short)FontU16(font.Program, at)) >= 0)
                { simplePoints = Math.Max(simplePoints, points![i]); simpleContours = Math.Max(simpleContours, contours![i]); }
                else { compositePoints = Math.Max(compositePoints, points![i]); compositeContours = Math.Max(compositeContours, contours![i]); }
                depth = Math.Max(depth, depths![i]); if (contours![i] == 0) continue;
                var x0 = unchecked((short)FontU16(font.Program, at + 2)); var y0 = unchecked((short)FontU16(font.Program, at + 4));
                var x1 = unchecked((short)FontU16(font.Program, at + 6)); var y1 = unchecked((short)FontU16(font.Program, at + 8));
                minX = Math.Min(minX, x0); minY = Math.Min(minY, y0); maxX = Math.Max(maxX, x1); maxY = Math.Max(maxY, y1);
                var aw = FontU16(font.Program, hmtx + 4 * Math.Min(i, metrics - 1));
                var lsb = unchecked((short)FontU16(font.Program, i < metrics ? hmtx + 4 * i + 2 : hmtx + 4 * metrics + 2 * (i - metrics)));
                left = Math.Min(left, lsb); right = Math.Min(right, aw - lsb - (x1 - x0)); extent = Math.Max(extent, lsb + x1 - x0);
            }
            if (minX == int.MaxValue) { minX = minY = maxX = maxY = left = right = extent = 0; }
            Signed(head + 36, minX); Signed(head + 38, minY); Signed(head + 40, maxX); Signed(head + 42, maxY);
            var hhea = Output(0x68686561); Signed(hhea + 12, left); Signed(hhea + 14, right); Signed(hhea + 16, extent);
            var maxp = Output(0x6d617870);
            FontW16(candidate!, maxp + 6, simplePoints); FontW16(candidate!, maxp + 8, simpleContours); FontW16(candidate!, maxp + 10, compositePoints); FontW16(candidate!, maxp + 12, compositeContours);
            FontW16(candidate!, maxp + 26, maxInstructions); FontW16(candidate!, maxp + 28, maxElements); FontW16(candidate!, maxp + 30, depth);
            var os2 = Output(0x4f532f32);
            for (var i = 0; i < 4; i++) FontW32(candidate!, os2 + 42 + 4 * i, i == 0 && shownCount == 95 ? 1u : 0);
            FontW32(candidate!, os2 + 78, 0); FontW32(candidate!, os2 + 82, 0);
            var first = 0; while (shown![first] == 0) first++; var last = 94; while (shown[last] == 0) last--;
            FontW16(candidate!, os2 + 64, first + 32); FontW16(candidate!, os2 + 66, last + 32);
            FontW16(candidate!, os2 + 90, 0); FontW16(candidate!, os2 + 92, shown[0] != 0 ? 32 : 0); FontW16(candidate!, os2 + 94, 0);
            if (shown['x' - 32] == 0) FontW16(candidate!, os2 + 86, 0);
            if (shown['H' - 32] == 0) FontW16(candidate!, os2 + 88, 0);
        }
        private uint Checksum(int begin, int count)
        {
            uint sum = 0;
            for (var i = 0; i < count; i += 4)
            { Charge(4); uint word = 0; for (var j = 0; j < 4; j++) word = (word << 8) | (i + j < count ? candidate![begin + i + j] : 0u); sum = unchecked(sum + word); }
            return sum;
        }
        public void Dispose()
        {
            selected = colors = shown = candidate = null;
            locations = newLocations = points = contours = depths = nodes = cursors = limits = null;
            tables = null; subsetName = null;
            owner.liveStorage -= storage; storage = 0;
        }
    }
}
