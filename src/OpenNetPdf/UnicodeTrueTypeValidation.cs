using System.Buffers.Binary;

namespace OpenNetPdf;

// CPU-only admission for the Unicode static-glyf profile. The caller owns and
// accounts source[0..length] and must not mutate it during admission. Collection
// callers first reconstruct a standalone sfnt; no TTC checksum exception lives here.
// All callbacks belong to that operation; release is nonthrowing accounting and
// remains callable after cancellation. No callback may execute font-supplied code.
internal sealed partial class UnicodeTrueTypeValidation : IDisposable
{
    private readonly byte[] data;
    private readonly int length;
    private readonly PdfFontOptions limits;
    private readonly string operation;
    private readonly Action<long> ownerWork, ownerReserve, ownerRelease;
    private readonly Action checkpoint;
    private long storage;
    private int tableCount, glyphCount, maxpBegin, locaFormat, glyfBegin;
    private int maxSimplePoints, maxSimpleContours, maxComponentElements;
    private int maxCompositePoints, maxCompositeContours, maxComponentDepth, maxInstructions;
    private int[]? glyphOffsets, edgeStarts, edgeChildren, edgeFields, graphNodes, graphNext;
    private int[]? expandedPoints, expandedContours, expandedDepth;
    private byte[]? graphColors;
    private int edgeCount;

    private UnicodeTrueTypeValidation(byte[] source, int length, PdfFontOptions options, string operation,
        Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    { data = source; this.length = length; limits = options; this.operation = operation;
      ownerWork = work; ownerReserve = reserve; ownerRelease = release; this.checkpoint = checkpoint; }

    internal static UnicodeTrueTypeValidationResult Validate(byte[] source, int length, PdfFontOptions options,
        string operation, Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operation); ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (length < 0 || length > source.Length) throw new ArgumentOutOfRangeException(nameof(length));
        if (options.MaxInputBytes <= 0 || options.MaxTables <= 0 || options.MaxGlyphs <= 0 ||
            options.MaxSubsetDepth <= 0 || options.MaxSubsetEdges <= 0 || options.MaxSubsetBytes <= 0 ||
            options.EmbeddingMode is not (PdfFontEmbeddingMode.Full or PdfFontEmbeddingMode.Subset))
            throw new ArgumentOutOfRangeException(nameof(options));
        checkpoint(); reserve(4096);
        UnicodeTrueTypeValidation? engine = null;
        Exception? primary = null;
        try
        {
            engine = new(source, length, options, operation, work, reserve, release, checkpoint) { storage = 4096 };
            return engine.Run();
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (engine is null) release(4096); else engine.Dispose(); }
            catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
        }
    }

    private UnicodeTrueTypeValidationResult Run()
    {
        if (length > limits.MaxInputBytes) Limit("MaxInputBytes");
        Directory(); Head(); HorizontalMetrics(); Locations(); GlyphHeaders(); ValidateGraph(); Post();
        // Reuse the shared cmap4/12 agreement, name0/1 UTF16, version-correct
        // OS/2 rights and subset-profile admission. It retains no source aliases.
        UnicodeTrueTypeSubsetEngine.InspectUnicodeMetadata(data, length, limits,
            limits.EmbeddingMode == PdfFontEmbeddingMode.Subset, operation,
            ownerWork, ownerReserve, ownerRelease, checkpoint);
        return Metadata();
    }

    private void Directory()
    {
        Visit(0, 12);
        if (UInt32(0) != 0x00010000) throw Unsupported(0);
        tableCount = UInt16(4);
        if (tableCount == 0) throw Malformed(4);
        if (tableCount > limits.MaxTables) Limit("MaxTables");
        var directoryEnd = 12 + 16 * tableCount; Visit(12, 16 * tableCount);
        uint previousTag = 0;
        for (var i = 0; i < tableCount; i++)
        {
            var entry = 12 + 16 * i; var tag = UInt32(entry);
            for (var shift = 0; shift <= 24; shift += 8)
            { ChargeValidation(1); var c = (tag >> shift) & 255; if (c < 32 || c > 126) throw Malformed(entry); }
            if (tag <= previousTag) throw Malformed(entry); previousTag = tag;
            var begin = UInt32(entry + 8); var bytes = UInt32(entry + 12);
            if (begin < directoryEnd || (begin & 3) != 0 || (ulong)begin + bytes > (ulong)length)
                throw Malformed(entry + 8);
            for (var j = 0; j < i; j++)
            {
                var old = 12 + 16 * j; var oldBegin = UInt32(old + 8); var oldBytes = UInt32(old + 12);
                if (bytes != 0 && oldBytes != 0 && begin < (ulong)oldBegin + oldBytes &&
                    oldBegin < (ulong)begin + bytes) throw Malformed(entry + 8);
            }
            if (tag is not (0x676c7966 or 0x6c6f6361 or 0x68656164 or 0x6d617870 or 0x686d7478 or
                0x68686561 or 0x636d6170 or 0x6e616d65 or 0x4f532f32 or 0x706f7374 or 0x63767420 or
                0x6670676d or 0x70726570 or 0x67617370 or 0x47444546 or 0x47504f53 or 0x47535542 or
                0x76686561 or 0x766d7478 or 0x42415345 or 0x6b65726e or 0x53544154 or 0x564f5247 or 0x44534947))
                throw Unsupported(entry);
            if (tag == 0x44534947 && limits.EmbeddingMode == PdfFontEmbeddingMode.Subset) throw Unsupported(entry);
            var sum = Checksum((int)begin, (int)bytes, tag == 0x68656164 ? 8 : -1);
            if (sum != UInt32(entry + 4)) throw Malformed(entry + 4);
        }
        var whole = Checksum(0, length);
        if (whole != 0xb1b0afba) throw Malformed(Table(0x68656164).Begin + 8);
        // Directory order is by tag, independently of physical table order. Check
        // all bytes between extents as sfnt padding, without an uncharged sort or
        // another table inventory. Empty tables consume no extent.
        var end = directoryEnd;
        while (true)
        {
            var next = length; var nextBytes = 0; var found = false;
            for (var i = 0; i < tableCount; i++)
            {
                var at = 12 + 16 * i; var begin = (int)UInt32(at + 8); var bytes = (int)UInt32(at + 12);
                if (bytes != 0 && begin >= end && (!found || begin < next))
                { found = true; next = begin; nextBytes = bytes; }
            }
            for (var at = end; at < next;)
            {
                var count = Math.Min(1024, next - at); Visit(at, count);
                for (var i = 0; i < count; i++) if (data[at + i] != 0) throw Malformed(at + i);
                at += count;
            }
            if (!found) break;
            end = next + nextBytes;
        }
    }

    private void Head()
    {
        var (begin, bytes) = Table(0x68656164);
        if (bytes < 54) throw Malformed(begin);
        if (UInt32(begin) != 0x10000) throw Unsupported(begin);
        if (UInt32(begin + 12) != 0x5f0f3cf5) throw Malformed(begin + 12);
        OrderedBox(begin + 36);
        if (UInt16(begin + 18) is < 16 or > 16384) throw Malformed(begin + 18);
        locaFormat = UInt16(begin + 50);
        if (locaFormat > 1) throw Malformed(begin + 50);
        if (UInt16(begin + 52) != 0) throw Unsupported(begin + 52);
    }

    private void HorizontalMetrics()
    {
        var (maxp, bytes) = Table(0x6d617870);
        if (bytes < 6) throw Malformed(maxp);
        if (UInt32(maxp) != 0x10000) throw Unsupported(maxp);
        if (bytes < 32) throw Malformed(maxp);
        glyphCount = UInt16(maxp + 4); maxpBegin = maxp;
        if (glyphCount == 0) throw Malformed(maxp + 4);
        if (glyphCount > limits.MaxGlyphs) Limit("MaxGlyphs");
        maxSimplePoints = UInt16(maxp + 6); maxSimpleContours = UInt16(maxp + 8);
        maxCompositePoints = UInt16(maxp + 10); maxCompositeContours = UInt16(maxp + 12);
        maxInstructions = UInt16(maxp + 26); maxComponentElements = UInt16(maxp + 28);
        maxComponentDepth = UInt16(maxp + 30);
        if (UInt16(maxp + 14) is not (1 or 2)) throw Malformed(maxp + 14);
        var hhea = Table(0x68686561);
        if (hhea.Bytes < 36) throw Malformed(hhea.Begin);
        if (UInt32(hhea.Begin) != 0x10000 || UInt16(hhea.Begin + 32) != 0) throw Unsupported(hhea.Begin);
        for (var at = 24; at <= 30; at += 2) if (UInt16(hhea.Begin + at) != 0) throw Malformed(hhea.Begin + at);
        var metrics = UInt16(hhea.Begin + 34); var hmtx = Table(0x686d7478);
        if (metrics == 0 || metrics > glyphCount) throw Malformed(hhea.Begin + 34);
        if (hmtx.Bytes < 4 * metrics + 2 * (glyphCount - metrics)) throw Malformed(hmtx.Begin);
        // Touch every long metric and trailing LSB, not just the authored repertoire.
        for (var at = 0; at < 4 * metrics + 2 * (glyphCount - metrics); at += 2) UInt16(hmtx.Begin + at);
    }

    private void Locations()
    {
        var loca = Table(0x6c6f6361); var glyf = Table(0x676c7966); var width = locaFormat == 0 ? 2 : 4;
        if (loca.Bytes < (glyphCount + 1) * width) throw Malformed(loca.Begin);
        glyphOffsets = Integers(glyphCount + 1); edgeStarts = Integers(glyphCount + 1);
        var frames = (int)Math.Min(glyphCount, (long)limits.MaxSubsetDepth + 1);
        graphColors = Bytes(glyphCount); graphNodes = Integers(frames); graphNext = Integers(frames);
        expandedPoints = Integers(glyphCount); expandedContours = Integers(glyphCount); expandedDepth = Integers(glyphCount);
        uint previous = 0;
        for (var i = 0; i <= glyphCount; i++)
        {
            var at = loca.Begin + width * i; var current = width == 2 ? 2u * UInt16(at) : UInt32(at);
            if (current < previous || current > glyf.Bytes) throw Malformed(at);
            glyphOffsets[i] = (int)current; previous = current;
        }
        glyfBegin = glyf.Begin;
    }

    private void Post()
    {
        var (begin, bytes) = Table(0x706f7374);
        if (bytes < 32) throw Malformed(begin);
        var version = UInt32(begin);
        if (version is not (0x20000 or 0x30000)) throw Unsupported(begin);
        Visit(begin + 4, 28);
        if (version == 0x30000) return;
        if (bytes < 34) throw Malformed(begin + 32);
        var names = UInt16(begin + 32);
        if (names != glyphCount || 34 + 2 * names > bytes) throw Malformed(begin + 32);
        var highest = 257;
        for (var i = 0; i < names; i++)
        { var index = UInt16(begin + 34 + 2 * i); if (index > 32767) throw Malformed(begin + 34 + 2 * i); highest = Math.Max(highest, index); }
        var cursor = begin + 34 + 2 * names;
        for (var i = 258; i <= highest; i++)
        { var size = GlyphByte(ref cursor, begin + bytes); if (size > begin + bytes - cursor) throw Malformed(cursor - 1); Visit(cursor, size); cursor += size; }
    }

    private (int Begin, int Bytes) Table(uint wanted)
    {
        for (var i = 0; i < tableCount; i++)
        { var at = 12 + 16 * i; if (UInt32(at) == wanted) return ((int)UInt32(at + 8), (int)UInt32(at + 12)); }
        throw Malformed(12);
    }
    private void OrderedBox(int at)
    {
        if (Signed(at) > Signed(at + 4)) throw Malformed(at);
        if (Signed(at + 2) > Signed(at + 6)) throw Malformed(at + 2);
    }
    private int Signed(int at) => unchecked((short)UInt16(at));
    private uint Checksum(int begin, int bytes, int zeroWord = -1)
    {
        // Check and charge each bounded chunk before reading the owned font bytes.
        uint sum = 0;
        for (var offset = 0; offset < bytes;)
        {
            int size = Math.Min(1024, bytes - offset);
            int position = begin + offset;
            Visit(position, size);
            var chunk = data.AsSpan(position, size);
            int aligned = size & ~3;
            for (var at = 0; at < aligned; at += 4)
                sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(chunk[at..]));

            if (aligned != size)
            {
                uint last = 0;
                for (int at = aligned; at < size; at++)
                    last |= (uint)chunk[at] << (24 - 8 * (at - aligned));
                sum = unchecked(sum + last);
            }
            offset += size;
        }
        if (zeroWord >= 0 && zeroWord < bytes)
        {
            uint adjustment = 0;
            for (int at = 0; at < Math.Min(4, bytes - zeroWord); at++)
                adjustment |= (uint)data[begin + zeroWord + at] << (24 - 8 * at);
            sum = unchecked(sum - adjustment);
        }
        return sum;
    }
    private ushort UInt16(int at)
    { Visit(at, 2); return (ushort)((data[at] << 8) | data[at + 1]); }
    private uint UInt32(int at)
    { Visit(at, 4); return (uint)((data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3]); }
    private void Visit(int at, int bytes)
    { ChargeValidation(bytes); if (at < 0 || bytes < 0 || at > length - bytes) throw Malformed(at); }
    private void ChargeValidation(long amount)
    { while (amount > 0) { checkpoint(); var n = Math.Min(amount, 1024); ownerWork(n); amount -= n; } }
    private static long ArrayStorage(int count, int width = 1) => checked((64L + (long)count * width + 7) & ~7L);
    private void Reserve(long amount) { checkpoint(); ownerReserve(amount); storage = checked(storage + amount); }
    private void Release(long amount) { storage -= amount; ownerRelease(amount); }
    private void ReleaseScratch(long amount, Exception? primary)
    {
        try { Release(amount); }
        catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
    }
    private int[] Integers(int count) { Reserve(ArrayStorage(count, 4)); ChargeValidation(4L * count); checkpoint(); return new int[count]; }
    private byte[] Bytes(int count) { Reserve(ArrayStorage(count)); ChargeValidation(count); checkpoint(); return new byte[count]; }
    private PdfException Malformed(int at) => new("MalformedInput", operation, featureId: "PDF-013", sourceOffset: at);
    private PdfException Unsupported(int at) => new("UnsupportedFeature", operation, featureId: "PDF-013", sourceOffset: at);
    private void Limit(string name) => throw new PdfException("ResourceLimitExceeded", operation, name, "PDF-080");
    public void Dispose()
    {
        glyphOffsets = edgeStarts = edgeChildren = edgeFields = graphNodes = graphNext = null;
        expandedPoints = expandedContours = expandedDepth = null; graphColors = null;
        var amount = storage; storage = 0; if (amount != 0) ownerRelease(amount);
    }
}
