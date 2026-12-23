using System.Buffers.Binary;

namespace PdfLibrary;

// Caller retains and accounts the validated source throughout construction. These
// callbacks share the actual operation/lifetime budget, deadline and cancellation.
// Release must be a nonthrowing accounting operation, including after cancellation.
internal readonly record struct UnicodeTrueTypeSubsetBounds(int XMin, int YMin, int XMax, int YMax);

internal sealed class UnicodeTrueTypeSubsetResult : IDisposable
{
    private byte[]? program;
    private Action<long>? release;
    internal string Name { get; }
    internal long AccountedStorage { get; }
    internal UnicodeTrueTypeSubsetBounds Bounds { get; }
    internal ReadOnlySpan<byte> Program => program ?? throw new ObjectDisposedException(nameof(UnicodeTrueTypeSubsetResult));
    internal byte[] ProgramBytes => program ?? throw new ObjectDisposedException(nameof(UnicodeTrueTypeSubsetResult));
    internal UnicodeTrueTypeSubsetResult(byte[] program, string name, UnicodeTrueTypeSubsetBounds bounds,
        long storage, Action<long> release)
    { this.program = program; Name = name; Bounds = bounds; AccountedStorage = storage; this.release = release; }
    public void Dispose()
    {
        if (program is null) return;
        program = null; var callback = release; release = null; callback!(AccountedStorage);
    }
}

internal sealed partial class UnicodeTrueTypeSubsetEngine : IDisposable
{
    internal readonly record struct Metadata(int GlyphCount, int UnitsPerEm, int Os2Version,
        int MappingCount, int FirstScalar, int LastScalar);
    private readonly byte[] data;
    private readonly int length;
    private readonly PdfFontOptions options;
    private readonly string operation, subsetName;
    private readonly Action<long> ownerWork, ownerReserve, ownerRelease;
    private readonly Action checkpoint;
    private long storage, edges;
    private byte[]? selected, colors, candidate;
    private int[]? locations, newLocations, points, contours, depths, nodes, cursors, limits;
    private readonly record struct Table(uint Tag, int Begin, int Length, int Output, int Size);
    private Table[]? tables;
    private int glyphs, glyf, metrics, hmtx;

    private UnicodeTrueTypeSubsetEngine(byte[] source, int length, PdfFontOptions options, string name,
        string operation, Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        data = source; this.length = length; this.options = options; subsetName = name;
        this.operation = operation; ownerWork = work; ownerReserve = reserve; ownerRelease = release; this.checkpoint = checkpoint;
    }

    // This adds the generic Unicode profile checks that legacy I13 validation lacks.
    // It does not replace full registration validation: the caller must validate
    // directory checksums, head/hmtx/loca, every outline, graph, post and rights first.
    // Facts must come from successful UnicodeTrueTypeValidation of this same
    // immutable owned source. No descriptor re-estimation occurs during Save.
    // Seeds are actual committed GIDs plus the approved H/classification witnesses;
    // retaining these witnesses never creates commands, CIDs or logical text.
    internal static UnicodeTrueTypeSubsetResult Build(byte[] validatedOwnedSource, int length,
        ReadOnlySpan<ushort> requestedGlyphs, UnicodeTrueTypeFontFacts validatedFacts,
        PdfFontOptions options, string sixLetterTag,
        string operation, Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(validatedOwnedSource); ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sixLetterTag); ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(checkpoint);
        if (length < 12 || length > validatedOwnedSource.Length) throw new ArgumentOutOfRangeException(nameof(length));
        if (options.MaxSubsetBytes <= 0 || options.MaxSubsetDepth <= 0 || options.MaxSubsetEdges <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (sixLetterTag.Length != 6) throw new ArgumentException("Expected six uppercase letters.", nameof(sixLetterTag));
        foreach (var c in sixLetterTag) if (c < 'A' || c > 'Z') throw new ArgumentException("Expected six uppercase letters.", nameof(sixLetterTag));
        checkpoint(); reserve(4096);
        UnicodeTrueTypeSubsetEngine? engine = null;
        Exception? primary = null;
        try
        {
            engine = new UnicodeTrueTypeSubsetEngine(validatedOwnedSource, length, options,
                sixLetterTag + "+LibrarySubset-Regular", operation, work, reserve, release, checkpoint) { storage = 4096 };
            return engine.Run(requestedGlyphs, validatedFacts);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (engine is null) release(4096); else engine.Dispose(); }
            catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
        }
    }

    // Registration seam: run in addition to existing whole-file checksum/head,
    // outline/graph/post validation. Full performs no rewriting and retains the
    // caller's original UVS/legacy bytes. No source buffer is retained by this call.
    internal static Metadata InspectUnicodeMetadata(byte[] ownedSource, int length, PdfFontOptions options,
        bool subset, string operation, Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(ownedSource); ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(checkpoint);
        if (length < 12 || length > ownedSource.Length) throw new ArgumentOutOfRangeException(nameof(length));
        checkpoint(); reserve(4096);
        UnicodeTrueTypeSubsetEngine? engine = null;
        Exception? primary = null;
        try
        {
            engine = new UnicodeTrueTypeSubsetEngine(ownedSource, length, options, "AAAAAA+LibrarySubset-Regular",
                operation, work, reserve, release, checkpoint) { storage = 4096 };
            engine.Preflight(subset); engine.ReadMappings(); checkpoint();
            var head = engine.SourceTable(0x68656164).Begin; var os = engine.SourceTable(0x4f532f32).Begin;
            var metadata = new Metadata(engine.glyphs, engine.U16(head + 18), engine.U16(os), engine.mappingCount,
                engine.mappingCount == 0 ? -1 : engine.mappings![0].Scalar,
                engine.mappingCount == 0 ? -1 : engine.mappings![engine.mappingCount - 1].Scalar);
            checkpoint(); return metadata;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (engine is null) release(4096); else engine.Dispose(); }
            catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
        }
    }

    private void Charge(long amount)
    {
        while (amount > 0) { checkpoint(); var n = Math.Min(amount, 1024); ownerWork(n); amount -= n; }
    }
    private void Reserve(long amount) { checkpoint(); ownerReserve(amount); storage = checked(storage + amount); }
    private static long ArrayStorage(int count, int width = 1) => checked((64L + (long)count * width + 7) & ~7L);
    private int[] Integers(int count) { Reserve(ArrayStorage(count, 4)); Charge(4L * count); checkpoint(); return new int[count]; }
    private byte[] Bytes(int count) { Reserve(ArrayStorage(count)); Charge(count); checkpoint(); return new byte[count]; }
    private PdfException Bad(int at = 0) => new("MalformedInput", operation, featureId: "PDF-013", sourceOffset: at);
    private void Refuse(int at = 0) => throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013", sourceOffset: at);
    private void Limit(string name) => throw new PdfException("ResourceLimitExceeded", operation, name, "PDF-080");
    private static ushort FontU16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(at, 2));
    private static uint FontU32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(at, 4));
    private static void FontW16(Span<byte> bytes, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.Slice(at, 2), checked((ushort)value));
    private static void FontW32(Span<byte> bytes, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.Slice(at, 4), value);
    private (int Begin, int Length) SourceTable(uint tag)
    {
        for (var i = 0; i < FontU16(data, 4); i++)
        {
            Charge(16); var at = 12 + 16 * i;
            if (FontU32(data, at) == tag) return ((int)FontU32(data, at + 8), (int)FontU32(data, at + 12));
        }
        throw Bad();
    }

    private UnicodeTrueTypeSubsetResult Run(ReadOnlySpan<ushort> requested, UnicodeTrueTypeFontFacts facts)
    {
        // The entry point reserved engine/result/name/callback context before allocation.
        Preflight();
        var head = SourceTable(0x68656164).Begin;
        glyphs = FontU16(data, SourceTable(0x6d617870).Begin + 4);
        glyf = SourceTable(0x676c7966).Begin; hmtx = SourceTable(0x686d7478).Begin;
        metrics = FontU16(data, SourceTable(0x68686561).Begin + 34);
        selected = Bytes(glyphs); colors = Bytes(glyphs);
        locations = Integers(glyphs + 1); newLocations = Integers(glyphs + 1);
        points = Integers(glyphs); contours = Integers(glyphs); depths = Integers(glyphs);
        var frames = (int)Math.Min(glyphs, (long)options.MaxSubsetDepth + 1);
        nodes = Integers(frames); cursors = Integers(frames); limits = Integers(frames);
        var loca = SourceTable(0x6c6f6361).Begin; var shortLoca = FontU16(data, head + 50) == 0;
        for (var i = 0; i <= glyphs; i++) { Charge(4); locations[i] = shortLoca ? 2 * FontU16(data, loca + 2 * i) : checked((int)FontU32(data, loca + 4 * i)); }
        Visit(0);
        foreach (var gid in requested) { Charge(2); if (gid >= glyphs) throw Bad(); Visit(gid); }
        RetainDescriptorWitnesses(facts);
        ReadMappings();
        RequireRetainedMapping(72, facts.CapitalHGlyph!.Value);
        if ((facts.DescriptorFlags & 4) != 0)
            RequireRetainedMapping(facts.SymbolicWitnessScalar!.Value, facts.SymbolicWitnessGlyph!.Value);
        var glyphBytes = 0;
        for (var i = 0; i < glyphs; i++)
        { Charge(1); newLocations[i] = glyphBytes; if (selected[i] != 0) glyphBytes = checked(glyphBytes + ((locations[i + 1] - locations[i] + 1) & ~1)); }
        newLocations[glyphs] = glyphBytes;
        var compact = glyphBytes <= 131070;
        var count = FontU16(data, 4);
        Reserve(ArrayStorage(count, 20)); Charge(20L * count); checkpoint(); tables = new Table[count];
        var total = checked(12 + 16 * count);
        var cmapSize = CmapSize(); var nameSize = NameSize();
        for (var i = 0; i < count; i++)
        {
            Charge(16); var at = 12 + i * 16; var tag = FontU32(data, at); var size = (int)FontU32(data, at + 12);
            size = tag switch { 0x676c7966 => glyphBytes, 0x6c6f6361 => checked((glyphs + 1) * (compact ? 2 : 4)),
                0x636d6170 => cmapSize, 0x6e616d65 => nameSize, 0x706f7374 => 32, _ => size };
            tables[i] = new Table(tag, (int)FontU32(data, at + 8), (int)FontU32(data, at + 12), 0, size);
        }
        for (var i = 1; i < count; i++)
        { Charge(1); var t = tables[i]; var j = i; while (j > 0) { Charge(1); if (tables[j - 1].Tag <= t.Tag) break; tables[j] = tables[j - 1]; j--; } tables[j] = t; }
        for (var i = 0; i < count; i++) { Charge(1); var t = tables[i]; tables[i] = t with { Output = total }; total = checked(total + ((t.Size + 3) & ~3)); }
        if (total > options.MaxSubsetBytes || total > Array.MaxLength) Limit("MaxSubsetBytes");
        candidate = Bytes(total);
        FontW32(candidate, 0, 0x10000); FontW16(candidate, 4, count);
        var power = 1; var selector = 0; while (2 * power <= count) { Charge(1); power *= 2; selector++; }
        FontW16(candidate, 6, 16 * power); FontW16(candidate, 8, selector); FontW16(candidate, 10, 16 * count - 16 * power);
        foreach (var t in tables)
        {
            Charge(1);
            if (t.Tag == 0x676c7966)
            { for (var i = 0; i < glyphs; i++) { Charge(1); if (selected[i] != 0) Copy(glyf + locations[i], t.Output + newLocations[i], locations[i + 1] - locations[i]); } }
            else if (t.Tag == 0x6c6f6361)
            { for (var i = 0; i <= glyphs; i++) { Charge(1); if (compact) FontW16(candidate, t.Output + 2 * i, newLocations[i] / 2); else FontW32(candidate, t.Output + 4 * i, (uint)newLocations[i]); } }
            else if (t.Tag == 0x636d6170) WriteCmap(t.Output);
            else if (t.Tag == 0x6e616d65) WriteNames(t.Output);
            else { Copy(t.Begin, t.Output, t.Size); if (t.Tag == 0x706f7374) FontW32(candidate, t.Output, 0x30000); }
        }
        var subsetBounds = RewriteMetrics(compact);
        var outputHead = 0;
        for (var i = 0; i < count; i++)
        {
            Charge(16); var t = tables[i]; var at = 12 + 16 * i;
            FontW32(candidate, at, t.Tag); FontW32(candidate, at + 8, (uint)t.Output); FontW32(candidate, at + 12, (uint)t.Size);
            FontW32(candidate, at + 4, Checksum(t.Output, t.Size)); if (t.Tag == 0x68656164) outputHead = t.Output;
        }
        FontW32(candidate, outputHead + 8, unchecked(0xb1b0afba - Checksum(0, candidate.Length)));
        checkpoint();
        // Existing result/name allowance plus the four raw signed-int bounds.
        var retained = ArrayStorage(candidate.Length) + 512 + 16;
        Charge(16); checkpoint();
        var result = new UnicodeTrueTypeSubsetResult(candidate, subsetName, subsetBounds, retained, ownerRelease);
        candidate = null; storage -= retained;
        return result;
    }

    private void RetainDescriptorWitnesses(UnicodeTrueTypeFontFacts facts)
    {
        Charge(64);
        var head = SourceTable(0x68656164).Begin; var os = SourceTable(0x4f532f32).Begin;
        if (facts.GlyphCount != glyphs || facts.UnitsPerEm != U16(head + 18) || facts.Os2Version != U16(os)) throw Bad();
        var h = facts.CapitalHGlyph ?? 0;
        if (h <= 0 || h >= glyphs) Refuse();
        Visit(h);
        var symbolic = (facts.DescriptorFlags & 4) != 0;
        if (symbolic == ((facts.DescriptorFlags & 32) != 0)) throw Bad();
        if (symbolic)
        {
            if (facts.SymbolicWitnessScalar is not int scalar || scalar < 0 || scalar > 0x10ffff ||
                scalar is >= 0xd800 and <= 0xdfff || facts.SymbolicWitnessGlyph is not int gid || gid <= 0 || gid >= glyphs)
                throw Bad();
            Visit(gid);
        }
        else if (facts.SymbolicWitnessScalar is not null || facts.SymbolicWitnessGlyph is not null) throw Bad();
        // These two direct Visit calls use the same per-GID masks/DFS arrays,
        // MaxSubsetDepth/Edges, work and storage as painted seeds. No seed queue.
    }

    private void RequireRetainedMapping(int scalar, int glyph)
    {
        var low = 0; var high = mappingCount - 1;
        while (low <= high)
        {
            Charge(8); var mid = low + (high - low) / 2; var m = mappings![mid];
            if (m.Scalar < scalar) low = mid + 1;
            else if (m.Scalar > scalar) high = mid - 1;
            else { if (m.Glyph != glyph) throw Bad(); return; }
        }
        throw Bad();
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
                    if (colors[child] == 1) throw Bad();
                    if (colors[child] != 2)
                    {
                        if (level + 1 >= nodes.Length || level + 1 > options.MaxSubsetDepth) Limit("MaxSubsetDepth");
                        level++; Enter(child);
                    }
                    continue;
                }
                if (begin != end && unchecked((short)FontU16(data, begin)) < 0)
                {
                    var cursor = begin + 10; var count = 0; var nesting = 0; var p = 0; var c = 0; var instructions = false; ushort flags;
                    do
                    {
                        var child = Component(ref cursor, end, out flags); count++; instructions |= (flags & 256) != 0;
                        if (count > 65535 || points![child] > 65535 - p || contours![child] > 65535 - c) throw Bad(begin);
                        p += points[child]; c += contours[child]; nesting = Math.Max(nesting, 1 + depths![child]);
                    } while ((flags & 32) != 0);
                    if (p > ushort.MaxValue || c > ushort.MaxValue || nesting > ushort.MaxValue) throw Bad();
                    points![node] = p; contours![node] = c; depths![node] = nesting;
                    if (nesting > options.MaxSubsetDepth) Limit("MaxSubsetDepth");
                    maxElements = Math.Max(maxElements, count);
                    if (instructions)
                    {
                        if (cursor > end - 2) throw Bad(cursor);
                        Charge(2); var bytes = FontU16(data, cursor);
                        if (bytes > end - cursor - 2) throw Bad(cursor);
                        maxInstructions = Math.Max(maxInstructions, bytes);
                    }
                }
                colors[node] = 2; level--;
            }
            void Enter(int node)
            {
                Charge(16); colors[node] = 1; selected![node] = 1; nodes![level] = node;
                var begin = glyf + locations![node]; var end = glyf + locations[node + 1];
                cursors![level] = limits![level] = end;
                if (begin == end) return;
                if (end - begin < 10) throw Bad(begin);
                var count = unchecked((short)FontU16(data, begin));
                if (count < 0) { cursors[level] = begin + 10; return; }
                if (count != 0 || end - begin > 10)
                {
                    if (end - begin < 12 + 2 * count) throw Bad(begin);
                    var previous = -1;
                    for (var i = 0; i < count; i++)
                    { Charge(2); var value = FontU16(data, begin + 10 + 2 * i); if (value <= previous || value == 65535) throw Bad(begin); previous = value; }
                    Charge(2);
                    var bytes = FontU16(data, begin + 10 + 2 * count);
                    if (bytes > end - begin - 12 - 2 * count) throw Bad(begin);
                }
                contours![node] = count; points![node] = count == 0 ? 0 : FontU16(data, begin + 10 + 2 * (count - 1)) + 1;
                if (count != 0 || end - begin > 10) maxInstructions = Math.Max(maxInstructions, FontU16(data, begin + 10 + 2 * count));
            }
        }
        // Count each examined edge in both closure and expanded-metric passes;
        // the work cap therefore includes shared and repeated component instances.
        private int Component(ref int cursor, int end, out ushort flags)
        {
            Charge(16); if (++edges > options.MaxSubsetEdges) Limit("MaxSubsetEdges");
            if (cursor > end - 4) { throw Bad(); }
            flags = FontU16(data, cursor); var child = FontU16(data, cursor + 2); cursor += 4;
            var transforms = flags & 0xc8;
            if ((flags & 0xe010) != 0 || transforms != 0 && (transforms & (transforms - 1)) != 0 ||
                (flags & 0x1800) == 0x1800) throw Bad(cursor - 4);
            if (child >= glyphs) throw Bad();
            cursor = checked(cursor + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 64) != 0 ? 4 : (flags & 128) != 0 ? 8 : 0));
            if (cursor > end) throw Bad();
            return child;
        }
        private void Copy(int source, int destination, int count)
        {
            for (var at = 0; at < count; at += 1024)
            { var n = Math.Min(1024, count - at); Charge(n); data.AsSpan(source + at, n).CopyTo(candidate!.AsSpan(destination + at)); }
        }
        private int Output(uint tag) { foreach (var t in tables!) { Charge(1); if (t.Tag == tag) return t.Output; } throw Bad(); }
        private void Signed(int at, int value) { if (value < short.MinValue || value > short.MaxValue) Refuse(at); FontW16(candidate!, at, value & 65535); }
        private UnicodeTrueTypeSubsetBounds RewriteMetrics(bool shortLoca)
        {
            var head = Output(0x68656164); FontW32(candidate!, head + 8, 0); FontW16(candidate!, head + 50, shortLoca ? 0 : 1);
            var minX = int.MaxValue; var minY = int.MaxValue; var maxX = int.MinValue; var maxY = int.MinValue;
            var left = int.MaxValue; var right = int.MaxValue; var extent = int.MinValue;
            var simplePoints = 0; var simpleContours = 0; var compositePoints = 0; var compositeContours = 0; var depth = 0;
            for (var i = 0; i < glyphs; i++)
            {
                Charge(32); if (selected![i] == 0) continue;
                var at = glyf + locations![i]; var end = glyf + locations[i + 1]; if (at == end) continue;
                if (unchecked((short)FontU16(data, at)) >= 0)
                { simplePoints = Math.Max(simplePoints, points![i]); simpleContours = Math.Max(simpleContours, contours![i]); }
                else { compositePoints = Math.Max(compositePoints, points![i]); compositeContours = Math.Max(compositeContours, contours![i]); }
                depth = Math.Max(depth, depths![i]); if (contours![i] == 0) continue;
                var x0 = unchecked((short)FontU16(data, at + 2)); var y0 = unchecked((short)FontU16(data, at + 4));
                var x1 = unchecked((short)FontU16(data, at + 6)); var y1 = unchecked((short)FontU16(data, at + 8));
                minX = Math.Min(minX, x0); minY = Math.Min(minY, y0); maxX = Math.Max(maxX, x1); maxY = Math.Max(maxY, y1);
                var aw = FontU16(data, hmtx + 4 * Math.Min(i, metrics - 1));
                var lsb = unchecked((short)FontU16(data, i < metrics ? hmtx + 4 * i + 2 : hmtx + 4 * metrics + 2 * (i - metrics)));
                left = Math.Min(left, lsb); right = Math.Min(right, aw - lsb - (x1 - x0)); extent = Math.Max(extent, lsb + x1 - x0);
            }
            if (minX == int.MaxValue) { minX = minY = maxX = maxY = left = right = extent = 0; }
            Signed(head + 36, minX); Signed(head + 38, minY); Signed(head + 40, maxX); Signed(head + 42, maxY);
            var hhea = Output(0x68686561); Signed(hhea + 12, left); Signed(hhea + 14, right); Signed(hhea + 16, extent);
            var maxp = Output(0x6d617870);
            FontW16(candidate!, maxp + 6, simplePoints); FontW16(candidate!, maxp + 8, simpleContours); FontW16(candidate!, maxp + 10, compositePoints); FontW16(candidate!, maxp + 12, compositeContours);
            FontW16(candidate!, maxp + 26, maxInstructions); FontW16(candidate!, maxp + 28, maxElements); FontW16(candidate!, maxp + 30, depth);
            RewriteOs2();
            Charge(16);
            return new UnicodeTrueTypeSubsetBounds(minX, minY, maxX, maxY);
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
        selected = colors = candidate = null;
        locations = newLocations = points = contours = depths = nodes = cursors = limits = null;
        tables = null; mappings = null;
        var amount = storage; storage = 0; if (amount != 0) ownerRelease(amount);
    }
}
