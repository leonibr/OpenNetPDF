using System.Runtime.CompilerServices;

namespace PdfLibrary;

// Private, save/command-preparation state. The enclosing operation serializes access,
// keeps the validated font alive, and supplies its existing work/storage guards.
// Call Add in COMMAND-use order, never shaping/measurement order. Publish only the
// frozen plan and commands together; disposing an abandoned builder rolls back storage.
// Unicode provenance is the caller's responsibility: null means ambiguous/absent;
// only a truthful, nonempty original single-glyph cluster may supply a sequence.
internal sealed class ShapedFontEncodingBuilder : IDisposable
{
    private struct Entry
    {
        internal ushort Glyph;
        internal uint Hash;
        internal string? Unicode;
        internal decimal Width;
    }

    private readonly UnicodeTrueTypeValidationResult font;
    private readonly Action<long> reserve, release;
    private readonly int maxSequenceCodeUnits, maxTokenBytes;
    private readonly long maxContentBytes;
    private Entry[]? entries;
    private int[]? buckets;
    private int count, mappedCount;
    private long mappingLineBytes, storage;
    private bool disposed;

    private ShapedFontEncodingBuilder(UnicodeTrueTypeValidationResult font,
        int maxSequenceCodeUnits, int maxTokenBytes, long maxContentBytes,
        Action<long> reserve, Action<long> release)
    {
        this.font = font; this.maxSequenceCodeUnits = maxSequenceCodeUnits;
        this.maxTokenBytes = maxTokenBytes; this.maxContentBytes = maxContentBytes;
        this.reserve = reserve; this.release = release; storage = 512;
    }

    internal static ShapedFontEncodingBuilder Create(UnicodeTrueTypeValidationResult font,
        int maxSequenceCodeUnits, int maxTokenBytes, long maxContentBytes,
        string operation, Action<long> work, Action<long> reserve,
        Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(checkpoint); ArgumentException.ThrowIfNullOrEmpty(operation);
        if (maxSequenceCodeUnits <= 0 || maxTokenBytes <= 0 || maxContentBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxSequenceCodeUnits));
        checkpoint(); work(1); _ = font.Facts; checkpoint(); reserve(512);
        try { return new(font, maxSequenceCodeUnits, maxTokenBytes, maxContentBytes, reserve, release); }
        catch (Exception primary)
        {
            try { release(512); }
            catch { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
            throw;
        }
    }

    internal ushort Add(ushort glyph, string? truthfulOriginalSequence, string operation,
        Action<long> work, Action checkpoint)
    {
        Check(); checkpoint(); Charge(1, work, checkpoint);
        var facts = font.Facts;
        if (glyph == 0 || glyph >= facts.GlyphCount)
            throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013");
        var sequence = truthfulOriginalSequence;
        if (sequence is not null)
        {
            if (sequence.Length == 0) throw new ArgumentException("A Unicode mapping must be nonempty.", nameof(truthfulOriginalSequence));
            if (sequence.Length > maxSequenceCodeUnits) Limit(operation, "MaxTextCodeUnitsPerRun");
            // The PDF hex string is ASCII: four digits per UTF16 code unit, two delimiters.
            if (4L * sequence.Length + 2 > maxTokenBytes) Limit(operation, "MaxTokenBytes");
        }
        uint hash = unchecked(2166136261u ^ glyph);
        // Explicit charged UTF16 hashing/validation avoids opaque string hashing and
        // rejects lone surrogates without replacement or Unicode normalization.
        if (sequence is not null)
        {
            for (var i = 0; i < sequence.Length; i++)
            {
                Charge(1, work, checkpoint); var c = sequence[i];
                if (char.IsHighSurrogate(c))
                {
                    Charge(1, work, checkpoint);
                    if (i + 1 == sequence.Length || !char.IsLowSurrogate(sequence[i + 1]))
                        throw new ArgumentException("Unicode mapping contains ill-formed UTF16.", nameof(truthfulOriginalSequence));
                }
                else if (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(sequence[i - 1])))
                    throw new ArgumentException("Unicode mapping contains ill-formed UTF16.", nameof(truthfulOriginalSequence));
                hash = unchecked((hash ^ c) * 16777619u);
            }
        }
        hash = unchecked((hash ^ (sequence is null ? 0u : 1u)) * 16777619u);
        if (buckets is not null)
        {
            var slot = (int)(hash & (uint)(buckets.Length - 1));
            while (true)
            {
                Charge(1, work, checkpoint); var index = buckets[slot] - 1;
                if (index < 0) break;
                ref var entry = ref entries![index];
                if (entry.Glyph == glyph && entry.Hash == hash && Equal(entry.Unicode, sequence, work, checkpoint))
                { checkpoint(); return checked((ushort)(index + 1)); }
                slot = (slot + 1) & (buckets.Length - 1);
            }
        }
        if (count == 65535) Limit(operation, "MaxFontCharacterCodes");
        if (2L * (count + 2) > maxContentBytes) Limit(operation, "MaxContentBytesPerStream");
        var nextMappedCount = mappedCount + (sequence is null ? 0 : 1);
        var nextLines = checked(mappingLineBytes + (sequence is null ? 0 : 10L + 4L * sequence.Length));
        var unicodeLength = UnicodeLength(nextMappedCount, nextLines, work, checkpoint);
        if (unicodeLength > maxContentBytes || unicodeLength > int.MaxValue) Limit(operation, "MaxContentBytesPerStream");
        Charge(1, work, checkpoint);
        var width = font.AdvanceUnits(glyph) * 1000m / facts.UnitsPerEm;
        var grow = entries is null || count == entries.Length;
        var capacity = grow ? Math.Min(65535, entries is null ? 16 : checked(entries.Length * 2)) : entries!.Length;
        // <=50% load, power-of-two probing. No dictionary enumeration controls CIDs.
        var bucketCapacity = 32;
        while (bucketCapacity < 2 * capacity) { Charge(1, work, checkpoint); bucketCapacity *= 2; }
        var arrayCost = grow ? ArrayStorage(capacity, Unsafe.SizeOf<Entry>()) + ArrayStorage(bucketCapacity, 4) : 0;
        var stringCost = sequence is null ? 0 : ArrayStorage(sequence.Length + 1, 2);
        var candidateCost = checked(arrayCost + stringCost);
        checkpoint(); reserve(candidateCost);
        var committed = false;
        Exception? primary = null;
        try
        {
            Entry[]? candidateEntries = null; int[]? candidateBuckets = null;
            if (grow)
            {
                Charge(checked((long)capacity * Unsafe.SizeOf<Entry>() + 4L * bucketCapacity), work, checkpoint);
                checkpoint(); candidateEntries = new Entry[capacity]; checkpoint(); candidateBuckets = new int[bucketCapacity];
                for (var i = 0; i < count; i++)
                {
                    Charge(1, work, checkpoint); candidateEntries[i] = entries![i];
                    var slot = (int)(candidateEntries[i].Hash & (uint)(bucketCapacity - 1));
                    while (true)
                    {
                        Charge(1, work, checkpoint); if (candidateBuckets[slot] == 0) break;
                        slot = (slot + 1) & (bucketCapacity - 1);
                    }
                    candidateBuckets[slot] = i + 1;
                }
            }
            string? ownedSequence = null;
            if (sequence is not null)
            { Charge(sequence.Length, work, checkpoint); checkpoint(); ownedSequence = new string(sequence.AsSpan()); }
            var targetEntries = candidateEntries ?? entries!; var targetBuckets = candidateBuckets ?? buckets!;
            var target = (int)(hash & (uint)(targetBuckets.Length - 1));
            while (true)
            {
                Charge(1, work, checkpoint); if (targetBuckets[target] == 0) break;
                target = (target + 1) & (targetBuckets.Length - 1);
            }
            var oldArrayCost = grow && entries is not null ? ArrayStorage(entries.Length, Unsafe.SizeOf<Entry>()) + ArrayStorage(buckets!.Length, 4) : 0;
            // No throwing callback/allocation follows this final admission until commit.
            checkpoint();
            targetEntries[count] = new Entry { Glyph = glyph, Hash = hash, Unicode = ownedSequence, Width = width };
            targetBuckets[target] = count + 1;
            entries = targetEntries; buckets = targetBuckets; count++;
            mappedCount = nextMappedCount; mappingLineBytes = nextLines;
            storage = checked(storage + candidateCost - oldArrayCost); committed = true;
            // Release callbacks are the existing owner's nonthrowing accounting hook.
            if (oldArrayCost != 0) release(oldArrayCost);
            return (ushort)count;
        }
        catch (Exception error) { primary = error; throw; }
        finally { if (!committed) ReleaseCandidate(candidateCost, primary); }
    }

    internal ShapedFontEncodingPlan Freeze(string operation, Action<long> work, Action checkpoint)
    {
        Check(); checkpoint();
        var unicodeLength = UnicodeLength(mappedCount, mappingLineBytes, work, checkpoint);
        var glyphMapLength = checked(2 * (count + 1));
        if (unicodeLength > maxContentBytes || unicodeLength > int.MaxValue || glyphMapLength > maxContentBytes)
            Limit(operation, "MaxContentBytesPerStream");
        // Snapshot includes CID0->GID0 and its actual nominal hmtx width. The plan
        // owns no source font alias, text strings, mutable hash map or full program.
        var planCost = checked(512 + ArrayStorage(glyphMapLength) + ArrayStorage((int)unicodeLength)
            + ArrayStorage(count + 1, 2) + ArrayStorage(count + 1, 16));
        checkpoint(); reserve(planCost); var transferred = false; Exception? primary = null;
        try
        {
            Charge(planCost, work, checkpoint); checkpoint(); var map = new byte[glyphMapLength];
            checkpoint(); var unicode = new byte[(int)unicodeLength];
            checkpoint(); var glyphs = new ushort[count + 1];
            checkpoint(); var widths = new decimal[count + 1];
            Charge(1, work, checkpoint); widths[0] = font.AdvanceUnits(0) * 1000m / font.Facts.UnitsPerEm;
            var at = 0; WriteAscii(UnicodeStart, unicode, ref at, work, checkpoint);
            var remaining = mappedCount; var inBlock = 0;
            for (var i = 0; i < count; i++)
            {
                Charge(8, work, checkpoint); var entry = entries![i]; var cid = i + 1;
                glyphs[cid] = entry.Glyph; widths[cid] = entry.Width;
                map[2 * cid] = (byte)(entry.Glyph >> 8); map[2 * cid + 1] = (byte)entry.Glyph;
                if (entry.Unicode is null) continue;
                if (inBlock == 0)
                {
                    var blockCount = Math.Min(100, remaining);
                    WriteInteger(blockCount, unicode, ref at, work, checkpoint);
                    WriteAscii(" beginbfchar\n", unicode, ref at, work, checkpoint); inBlock = blockCount;
                }
                WriteAscii("<", unicode, ref at, work, checkpoint); WriteHex((ushort)cid, unicode, ref at, work, checkpoint);
                WriteAscii("> <", unicode, ref at, work, checkpoint);
                for (var j = 0; j < entry.Unicode.Length; j++)
                { Charge(1, work, checkpoint); WriteHex(entry.Unicode[j], unicode, ref at, work, checkpoint); }
                WriteAscii(">\n", unicode, ref at, work, checkpoint); remaining--; inBlock--;
                if (inBlock == 0) WriteAscii("endbfchar\n", unicode, ref at, work, checkpoint);
            }
            WriteAscii(UnicodeEnd, unicode, ref at, work, checkpoint);
            checkpoint();
            var result = new ShapedFontEncodingPlan(map, unicode, glyphs, widths, planCost, release);
            transferred = true; return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally { if (!transferred) ReleaseCandidate(planCost, primary); }
    }

    private const string UnicodeStart = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /AM-Shaped-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n";
    private const string UnicodeEnd = "endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n";

    private static long UnicodeLength(int mappedCount, long lines, Action<long> work, Action checkpoint)
    {
        Charge(1, work, checkpoint);
        var delimiters = " beginbfchar\n".Length + "endbfchar\n".Length;
        var remainder = mappedCount % 100;
        return checked((long)UnicodeStart.Length + UnicodeEnd.Length + lines
            + (long)(mappedCount / 100) * (3 + delimiters)
            + (remainder == 0 ? 0 : (remainder >= 10 ? 2 : 1) + delimiters));
    }
    private static bool Equal(string? a, string? b, Action<long> work, Action checkpoint)
    {
        if (a is null || b is null) return a is null && b is null;
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) { Charge(1, work, checkpoint); if (a[i] != b[i]) return false; }
        return true;
    }
    private static void WriteAscii(string value, byte[] output, ref int at, Action<long> work, Action checkpoint)
    { foreach (var c in value) { Charge(1, work, checkpoint); output[at++] = (byte)c; } }
    private static void WriteHex(ushort value, byte[] output, ref int at, Action<long> work, Action checkpoint)
    {
        Charge(4, work, checkpoint); const string hex = "0123456789ABCDEF";
        output[at++] = (byte)hex[value >> 12]; output[at++] = (byte)hex[(value >> 8) & 15];
        output[at++] = (byte)hex[(value >> 4) & 15]; output[at++] = (byte)hex[value & 15];
    }
    private static void WriteInteger(int value, byte[] output, ref int at, Action<long> work, Action checkpoint)
    {
        Charge(3, work, checkpoint);
        if (value >= 100) output[at++] = (byte)('0' + value / 100);
        if (value >= 10) output[at++] = (byte)('0' + value / 10 % 10);
        output[at++] = (byte)('0' + value % 10);
    }
    private static void Charge(long amount, Action<long> work, Action checkpoint)
    { while (amount > 0) { checkpoint(); var step = Math.Min(1024, amount); work(step); amount -= step; } }
    private static long ArrayStorage(int count, int width = 1) => checked((64L + (long)count * width + 7) & ~7L);
    private static void Limit(string operation, string limit) => throw new PdfException("ResourceLimitExceeded", operation, limit, "PDF-080");
    private void Check() { if (disposed) throw new ObjectDisposedException(nameof(ShapedFontEncodingBuilder)); }
    private void ReleaseCandidate(long amount, Exception? primary)
    {
        try { release(amount); }
        catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; entries = null; buckets = null;
        var amount = storage; storage = 0; release(amount);
    }
}

// Count/emit use these exact owned bytes. The future writer must await real IO
// over bounded Memory slices and charge each count/emit visit to its current
// operation; this plan neither performs IO nor captures a fresh work allowance.
// Omitted ToUnicode entries require the strict outer ActualText replacement
// profile. This plan alone does not establish complete logical extraction.
internal sealed class ShapedFontEncodingPlan : IDisposable
{
    private byte[]? glyphMap, unicode;
    private ushort[]? glyphs;
    private decimal[]? widths;
    private Action<long>? release;
    private readonly long storage;
    internal ShapedFontEncodingPlan(byte[] glyphMap, byte[] unicode, ushort[] glyphs,
        decimal[] widths, long storage, Action<long> release)
    { this.glyphMap = glyphMap; this.unicode = unicode; this.glyphs = glyphs; this.widths = widths; this.storage = storage; this.release = release; }
    internal int CharacterCodeCount { get { Check(); return glyphs!.Length - 1; } }
    internal ReadOnlyMemory<byte> CidToGidMap { get { Check(); return glyphMap!; } }
    internal ReadOnlyMemory<byte> ToUnicode { get { Check(); return unicode!; } }
    internal ushort Glyph(ushort cid)
    { Check(); if (cid >= glyphs!.Length) throw new ArgumentOutOfRangeException(nameof(cid)); return glyphs[cid]; }
    internal decimal NominalWidth(ushort cid)
    { Check(); if (cid >= widths!.Length) throw new ArgumentOutOfRangeException(nameof(cid)); return widths[cid]; }
    internal long AccountedStorage { get { Check(); return storage; } }
    private void Check() { if (glyphMap is null) throw new ObjectDisposedException(nameof(ShapedFontEncodingPlan)); }
    public void Dispose()
    {
        if (glyphMap is null) return; glyphMap = null; unicode = null; glyphs = null; widths = null;
        var callback = release; release = null; callback!(storage);
    }
}
