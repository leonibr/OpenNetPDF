using System.Buffers.Binary;

namespace OpenNetPdf;

// Immutable facts: geometry/advances/cap in original design units, ItalicAngle
// in degrees, StemV in1000-em units and flags/rights unscaled. A successful
// admission has a positive cap and source-outline estimate; nullable fields also
// describe the temporary missing-metric state before the final admission refusal.
internal readonly record struct UnicodeTrueTypeFontFacts(string Name, int GlyphCount, int UnitsPerEm,
    int Os2Version, int EmbeddingRights, int XMin, int YMin, int XMax, int YMax,
    int Ascent, int Descent, int? CapHeight, bool DerivedCapHeight,
    decimal ItalicAngle, bool FixedPitch, int DescriptorFlags, int? EstimatedStemV,
    int? CapitalHGlyph, int? CapitalHYMin, int? CapitalHYMax,
    int? SymbolicWitnessScalar, int? SymbolicWitnessGlyph);

internal sealed class UnicodeTrueTypeValidationResult : IDisposable
{
    private byte[]? cmap;
    private ushort[]? advances;
    private short[]? bearings;
    private Action<long>? release;
    private readonly long storage;
    private readonly int map;
    private UnicodeTrueTypeFontFacts facts;
    internal UnicodeTrueTypeFontFacts Facts { get { Check(); return facts; } }
    internal long AccountedStorage { get { Check(); return storage; } }

    internal UnicodeTrueTypeValidationResult(UnicodeTrueTypeFontFacts facts, byte[] cmap, int map,
        ushort[] advances, short[] bearings, long storage, Action<long> release)
    { this.facts = facts; this.cmap = cmap; this.map = map; this.advances = advances;
      this.bearings = bearings; this.storage = storage; this.release = release; }

    // Consumers charge their constant-time metric/facts reads in the same loops
    // that charge placement/serialization. There is no hidden registration budget.
    internal int AdvanceUnits(int glyph)
    { Check(); if ((uint)glyph >= advances!.Length) throw new ArgumentOutOfRangeException(nameof(glyph)); return advances[glyph]; }
    internal int LeftSideBearingUnits(int glyph)
    { Check(); if ((uint)glyph >= bearings!.Length) throw new ArgumentOutOfRangeException(nameof(glyph)); return bearings[glyph]; }

    // Each lookup uses the consuming operation's callbacks. No retained operation
    // budget is reset or hidden in a font cache. Missing/invalid Unicode maps to0;
    // public shaping/drawing decides its explicit unsupported-coverage failure.
    internal ushort GlyphForScalar(int scalar, Action<long> work, Action checkpoint)
    {
        Check(); ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(checkpoint);
        checkpoint(); work(1);
        if (scalar < 0 || scalar > 0x10ffff || scalar is >= 0xd800 and <= 0xdfff) return 0;
        checkpoint(); return Lookup(cmap!, map, scalar, work, checkpoint);
    }

    internal static ushort Lookup(byte[] bytes, int map, int scalar, Action<long> work, Action checkpoint)
    {
        void Charge(int n) { checkpoint(); work(n); }
        int U16(int at) { Charge(2); return BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at, 2)); }
        uint U32(int at) { Charge(4); return BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at, 4)); }
        var format = U16(map); if (format == 4 && scalar > 65535) return 0;
        var segments = format == 4 ? U16(map + 6) / 2 : (int)U32(map + 12);
        var low = 0; var high = segments - 1;
        while (low <= high)
        {
            Charge(1); var mid = low + (high - low) / 2;
            if (format == 12)
            {
                var p = map + 16 + 12 * mid; var first = U32(p); var last = U32(p + 4);
                if (scalar < first) high = mid - 1;
                else if (scalar > last) low = mid + 1;
                else { var gid = checked((ushort)(U32(p + 8) + scalar - first)); checkpoint(); return gid; }
            }
            else
            {
                var first = U16(map + 16 + 2 * segments + 2 * mid); var last = U16(map + 14 + 2 * mid);
                if (scalar < first) { high = mid - 1; continue; }
                if (scalar > last) { low = mid + 1; continue; }
                var delta = U16(map + 16 + 4 * segments + 2 * mid);
                var field = map + 16 + 6 * segments + 2 * mid; var range = U16(field);
                var glyph = range == 0 ? (scalar + delta) & 65535 : U16(field + range + 2 * (scalar - first));
                if (range != 0 && glyph != 0) glyph = (glyph + delta) & 65535;
                checkpoint(); return (ushort)glyph;
            }
        }
        checkpoint(); return 0;
    }

    private void Check() { if (cmap is null) throw new ObjectDisposedException(nameof(UnicodeTrueTypeValidationResult)); }
    public void Dispose()
    {
        if (cmap is null) return;
        cmap = null; advances = null; bearings = null; facts = default;
        var callback = release; release = null; callback!(storage);
    }
}

internal sealed partial class UnicodeTrueTypeValidation
{
    private UnicodeTrueTypeValidationResult Metadata()
    {
        var head = Table(0x68656164).Begin; var os = Table(0x4f532f32).Begin;
        var post = Table(0x706f7374).Begin; var hm = Table(0x686d7478).Begin;
        var hmetrics = UInt16(Table(0x68686561).Begin + 34); var cmapTable = Table(0x636d6170);
        var map = -1; var map12 = false; var records = UInt16(cmapTable.Begin + 2);
        for (var i = 0; i < records; i++)
        {
            var p = cmapTable.Begin + 4 + 8 * i; var platform = UInt16(p); var encoding = UInt16(p + 2);
            if (!(platform == 0 && encoding != 5 || platform == 3 && encoding is 1 or 10)) continue;
            var candidate = cmapTable.Begin + (int)UInt32(p + 4); var format = UInt16(candidate);
            if (map < 0 || !map12 && format == 12) { map = candidate; map12 = format == 12; }
        }
        if (map < 0) throw Unsupported(cmapTable.Begin);
        var nameTable = Table(0x6e616d65).Begin; var names = UInt16(nameTable + 2); var strings = UInt16(nameTable + 4);
        var selectedName = -1; var nameLength = 0;
        for (var i = 0; i < names; i++)
        {
            var p = nameTable + 6 + 12 * i; var platform = UInt16(p); var encoding = UInt16(p + 2);
            if (UInt16(p + 6) != 6 || !(platform == 0 || platform == 3 && encoding is 0 or 1 or 10)) continue;
            var bytes = UInt16(p + 8); var at = nameTable + strings + UInt16(p + 10);
            if (selectedName >= 0)
            {
                if (nameLength != bytes / 2) throw Malformed(p);
                for (var j = 0; j < nameLength; j++) if (UInt16(at + 2 * j) != UInt16(selectedName + 2 * j)) throw Malformed(p);
            }
            selectedName = at; nameLength = bytes / 2;
        }
        if (selectedName < 0) throw Unsupported(nameTable);
        var version = UInt16(os); var ascent = Signed(os + 68); var descent = Signed(os + 70);
        if (ascent <= 0 || descent > 0) throw Unsupported(os + 68);
        var angle = unchecked((int)UInt32(post + 4)) / 65536m;
        if ((angle != 0) != ((UInt16(os + 62) & 1) != 0)) throw Malformed(os + 62);
        // Use only validated original cmap, including non-ASCII and supplementary mappings.
        var h = UnicodeTrueTypeValidationResult.Lookup(data, map, 72, ownerWork, checkpoint);
        int? hmin = null, hmax = null;
        if (h != 0 && glyphOffsets![h + 1] - glyphOffsets[h] >= 10)
        { var begin = glyfBegin + glyphOffsets[h]; hmin = Signed(begin + 4); hmax = Signed(begin + 8); }
        int? cap = version >= 2 ? Signed(os + 88) : null;
        var derived = false;
        // I11-kickoff generic descriptor policy permits older OS/2 H-box derivation
        // only with baseline-origin and positive-height checks. Missing facts stay absent.
        if (version == 1 && hmin == 0 && hmax > 0) { cap = hmax; derived = true; }
        if (!cap.HasValue || cap.Value <= 0) throw Unsupported(version == 1 ? os : os + 88);
        var stem = EstimateStem(h, cap.Value);
        var flags = ClassifyRepertoire(map) | (UInt32(post + 12) != 0 ? 1 : 0) | (angle != 0 ? 64 : 0);

        var retained = 1024 + ArrayStorage(nameLength, 2) + ArrayStorage(cmapTable.Bytes) + 2 * ArrayStorage(glyphCount, 2);
        Reserve(retained); ChargeValidation(cmapTable.Bytes + 4L * glyphCount + 2L * nameLength); checkpoint();
        // All output and name-buffer capacity is reserved before these allocations;
        // output stays charged after transfer until result disposal or owner transfer.
        var cmap = new byte[cmapTable.Bytes]; var advances = new ushort[glyphCount]; var bearings = new short[glyphCount];
        Span<char> characters = stackalloc char[63];
        for (var i = 0; i < nameLength; i++) characters[i] = (char)UInt16(selectedName + 2 * i);
        var name = new string(characters[..nameLength]);
        for (var i = 0; i < cmap.Length; i += 1024)
        { var count = Math.Min(1024, cmap.Length - i); Visit(cmapTable.Begin + i, count); data.AsSpan(cmapTable.Begin + i, count).CopyTo(cmap.AsSpan(i)); }
        for (var gid = 0; gid < glyphCount; gid++)
        {
            ChargeValidation(2); advances[gid] = UInt16(hm + 4 * Math.Min(gid, hmetrics - 1));
            bearings[gid] = (short)Signed(gid < hmetrics ? hm + 4 * gid + 2 : hm + 4 * hmetrics + 2 * (gid - hmetrics));
        }
        var facts = new UnicodeTrueTypeFontFacts(name, glyphCount, UInt16(head + 18), version, UInt16(os + 8),
            Signed(head + 36), Signed(head + 38), Signed(head + 40), Signed(head + 42), ascent, descent,
            cap, derived, angle, UInt32(post + 12) != 0, flags, stem, h == 0 ? null : (int)h, hmin, hmax,
            symbolicWitnessScalar, symbolicWitnessGlyph);
        checkpoint();
        var result = new UnicodeTrueTypeValidationResult(facts, cmap, map - cmapTable.Begin, advances, bearings, retained, ownerRelease);
        checkpoint();
        storage -= retained; return result;
    }
}
