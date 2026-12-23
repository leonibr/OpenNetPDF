namespace PdfLibrary;

internal sealed partial class UnicodeTrueTypeSubsetEngine
{
    private readonly record struct Mapping(int Scalar, int Glyph);
    private Mapping[]? mappings;
    private int mappingCount, bmpSegments, format4Size;
    private int nameHeader, nameLanguages;

    private void Extent(int at, long bytes, int begin, int size)
    { Charge(1); if (at < begin || bytes < 0 || (long)at + bytes > (long)begin + size) throw Bad(at); }
    private int U16(int at) { Extent(at, 2, 0, length); Charge(2); return FontU16(data, at); }
    private uint U32(int at) { Extent(at, 4, 0, length); Charge(4); return FontU32(data, at); }

    private void Preflight(bool subset = true)
    {
        if (U32(0) != 0x10000) Refuse();
        var count = U16(4); if (count == 0) throw Bad(4);
        if (count > options.MaxTables) Limit("MaxTables");
        if (subset && count > 4095) Refuse(4);
        Extent(12, count * 16L, 0, length);
        for (var i = 0; i < count; i++)
        {
            var p = 12 + i * 16; var tag = U32(p); var start = U32(p + 8); var bytes = U32(p + 12);
            if (start > int.MaxValue || bytes > int.MaxValue || start < 12 + count * 16 || (start & 3) != 0) throw Bad(p);
            Extent((int)start, bytes, 0, length);
            for (var j = 0; j < i; j++)
            {
                var q = 12 + j * 16; var old = U32(q + 8); var n = U32(q + 12);
                if (U32(q) == tag || bytes != 0 && n != 0 && start < old + (ulong)n && old < start + (ulong)bytes) throw Bad(p);
            }
            if (subset && tag is not (0x676c7966 or 0x6c6f6361 or 0x68656164 or 0x6d617870 or 0x686d7478 or
                0x68686561 or 0x636d6170 or 0x6e616d65 or 0x4f532f32 or 0x706f7374 or 0x63767420 or
                0x6670676d or 0x70726570 or 0x67617370 or 0x47444546 or 0x47504f53 or 0x47535542 or
                0x76686561 or 0x766d7478)) Refuse(p);
            if (tag == 0x63767420 && (bytes & 1) != 0) throw Bad(p);
            if (tag == 0x67617370)
            {
                if (bytes < 4) throw Bad(p);
                if (U16((int)start) > 1) Refuse((int)start);
                var n = U16((int)start + 2); if (bytes != 4 + 4 * n) throw Bad(p);
                var previous = -1;
                for (var j = 0; j < n; j++)
                { var at = (int)start + 4 + j * 4; var ppem = U16(at); if (ppem <= previous || (U16(at + 2) & ~15) != 0) throw Bad(at); previous = ppem; }
            }
        }
        var head = SourceTable(0x68656164); var maxp = SourceTable(0x6d617870); var hhea = SourceTable(0x68686561);
        if (head.Length != 54 || maxp.Length != 32 || hhea.Length != 36) Refuse();
        if (U32(maxp.Begin) != 0x10000) Refuse(maxp.Begin);
        glyphs = U16(maxp.Begin + 4); if (glyphs == 0) throw Bad(maxp.Begin);
        if (glyphs > options.MaxGlyphs) Limit("MaxGlyphs");
        var format = U16(head.Begin + 50); if (format > 1) throw Bad(head.Begin + 50);
        var loca = SourceTable(0x6c6f6361); var glyf = SourceTable(0x676c7966);
        Extent(loca.Begin, (glyphs + 1L) * (format == 0 ? 2 : 4), loca.Begin, loca.Length);
        long prior = 0;
        for (var i = 0; i <= glyphs; i++)
        { var value = format == 0 ? 2L * U16(loca.Begin + 2 * i) : U32(loca.Begin + 4 * i); if (value < prior || value > glyf.Length) throw Bad(loca.Begin); prior = value; }
        var nmetrics = U16(hhea.Begin + 34); var hm = SourceTable(0x686d7478);
        if (nmetrics == 0 || nmetrics > glyphs) throw Bad(hhea.Begin + 34);
        Extent(hm.Begin, 4L * nmetrics + 2L * (glyphs - nmetrics), hm.Begin, hm.Length);
        var os = SourceTable(0x4f532f32); Extent(os.Begin, 2, os.Begin, os.Length); var version = U16(os.Begin);
        var expected = version switch { 1 => 86, 2 or 3 or 4 => 96, 5 => 100, _ => 0 };
        if (expected == 0) Refuse(os.Begin);
        if (os.Length != expected) throw Bad(os.Begin);
        var rights = U16(os.Begin + 8);
        var permissions = rights & 14;
        if ((rights & 1) != 0 || version >= 2 && (rights & ~0x030e) != 0 ||
            version >= 3 && permissions != 0 && (permissions & (permissions - 1)) != 0) throw Bad(os.Begin + 8);
        if (permissions != 0 || version >= 2 && (rights & (subset ? 0x0300 : 0x0200)) != 0) Refuse(os.Begin + 8);
        var post = SourceTable(0x706f7374); if (post.Length < 32) throw Bad(post.Begin);
        if (U32(post.Begin) is not (0x20000 or 0x30000)) Refuse(post.Begin);
        ValidateNames(subset);
    }

    private void AddMapping(int scalar, int glyph)
    {
        Charge(1);
        if (scalar < 0 || scalar > 0x10ffff || scalar is >= 0xd800 and <= 0xdfff)
        { if (glyph != 0) throw Bad(); return; }
        if (glyph < 0 || glyph >= glyphs) throw Bad();
        var low = 0; var high = mappingCount - 1;
        while (low <= high)
        {
            Charge(1); var mid = low + (high - low) / 2; var value = mappings![mid];
            if (value.Scalar == scalar) { if (value.Glyph != glyph) throw Bad(); return; }
            if (value.Scalar < scalar) low = mid + 1; else high = mid - 1;
        }
        if (mappingCount == (mappings?.Length ?? 0))
        {
            var capacity = Math.Min(0x110000, Math.Max(16, checked(mappingCount * 2)));
            if (capacity <= mappingCount) throw Bad();
            Reserve(ArrayStorage(capacity, 8)); Charge(8L * capacity); checkpoint();
            var next = new Mapping[capacity];
            for (var i = 0; i < mappingCount; i++) { Charge(1); next[i] = mappings![i]; }
            var old = mappings; mappings = next;
            if (old is not null) { var bytes = ArrayStorage(old.Length, 8); old = null; storage -= bytes; ownerRelease(bytes); }
        }
        for (var i = mappingCount; i > low; i--) { Charge(1); mappings![i] = mappings[i - 1]; }
        mappings![low] = new Mapping(scalar, glyph); mappingCount++;
    }

    private void ReadMappings()
    {
        var c = SourceTable(0x636d6170); Extent(c.Begin, 4, c.Begin, c.Length);
        if (U16(c.Begin) != 0) throw Bad(c.Begin);
        var n = U16(c.Begin + 2); var header = 4 + 8 * n; Extent(c.Begin, header, c.Begin, c.Length);
        var selectedMap = false;
        for (var i = 0; i < n; i++)
        {
            var p = c.Begin + 4 + 8 * i; var platform = U16(p); var encoding = U16(p + 2); var off = U32(p + 4);
            if (off < header || off > c.Length - 2) throw Bad(p);
            var at = c.Begin + (int)off; var fmt = U16(at);
            var unicode = platform == 0 && encoding != 5 || platform == 3 && encoding is 1 or 10;
            int size;
            if (fmt is 0 or 2 or 4 or 6) { Extent(at, 6, c.Begin, c.Length); size = U16(at + 2); }
            else if (fmt is 8 or 10 or 12 or 13)
            { Extent(at, 12, c.Begin, c.Length); var value = U32(at + 4); if (value > int.MaxValue) throw Bad(at); size = (int)value; }
            else if (fmt == 14)
            { Extent(at, 10, c.Begin, c.Length); var value = U32(at + 2); if (value > int.MaxValue) throw Bad(at); size = (int)value; }
            else { Refuse(at); return; }
            Extent(at, size, c.Begin, c.Length);
            var minimum = fmt switch { 0 => 262, 2 => 518, 4 => 16, 6 => 10, 8 => 8208, 10 => 20, 12 or 13 => 16, 14 => 10, _ => 0 };
            if (size < minimum) throw Bad(at);
            if (fmt == 14)
            {
                if (platform != 0 || encoding != 5) throw Bad(p);
                Extent(at + 10, 11L * U32(at + 6), at, size); // UVS contents never executed; Full retains source bytes.
                continue;
            }
            if (!unicode)
            {
                if (fmt == 6)
                {
                    var first = U16(at + 6); var entries = U16(at + 8);
                    if (first + entries > 65536) throw Bad(at);
                    Extent(at + 10, 2L * entries, at, size);
                    for (var j = 0; j < entries; j++) if (U16(at + 10 + 2 * j) >= glyphs) throw Bad(at);
                }
                continue; // bounded unselected legacy metadata, omitted from Subset
            }
            if (fmt is not (4 or 12)) Refuse(at);
            selectedMap = true;
            if (fmt == 4)
            {
                if (U16(at + 4) != 0) throw Bad(at + 4);
                var twice = U16(at + 6); if (twice == 0 || (twice & 1) != 0) throw Bad(at);
                var segments = twice / 2; var arraysEnd = at + 16 + 8 * segments; Extent(at, arraysEnd - at, at, size);
                if (U16(at + 14 + 2 * segments) != 0) throw Bad(at);
                var previous = -1;
                for (var j = 0; j < segments; j++)
                {
                    var end = U16(at + 14 + 2 * j); var start = U16(at + 16 + 2 * segments + 2 * j);
                    if (start > end || start <= previous) throw Bad(at); previous = end;
                    var delta = U16(at + 16 + 4 * segments + 2 * j); var ro = at + 16 + 6 * segments + 2 * j; var range = U16(ro);
                    if ((range & 1) != 0) throw Bad(ro);
                    if (range != 0) { if (ro + range < arraysEnd) throw Bad(ro); Extent(ro + range, 2L * (end - start + 1), at, size); }
                    for (var scalar = start; scalar <= end; scalar++)
                    {
                        Charge(1); var gid = range == 0 ? (scalar + delta) & 65535 : U16(ro + range + 2 * (scalar - start));
                        if (range != 0 && gid != 0) gid = (gid + delta) & 65535;
                        if (scalar == 65535 && gid != 0) throw Bad(at);
                        AddMapping(scalar, gid);
                    }
                    if (j == segments - 1 && (start != 65535 || end != 65535)) throw Bad(at);
                }
            }
            else
            {
                if (U16(at + 2) != 0 || U32(at + 8) != 0) throw Bad(at);
                var groups = U32(at + 12); Extent(at + 16, groups * 12L, at, size); long previous = -1;
                for (var j = 0; j < groups; j++)
                {
                    var pgroup = at + 16 + j * 12; var start = U32(pgroup); var end = U32(pgroup + 4); var gid = U32(pgroup + 8);
                    if (start > end || start <= previous || end > 0x10ffff || gid + (ulong)end - start >= (ulong)glyphs) throw Bad(pgroup);
                    previous = end;
                    for (var scalar = (int)start; scalar <= end; scalar++) AddMapping(scalar, (int)(gid + scalar - start));
                }
            }
        }
        if (!selectedMap) Refuse(c.Begin);
        ValidateMapAgreement(c.Begin, n);
        var retained = 0;
        for (var i = 0; i < mappingCount; i++)
        { Charge(1); var m = mappings![i]; if (m.Glyph != 0 && (selected is null || selected[m.Glyph] != 0)) mappings[retained++] = m; }
        mappingCount = retained;
    }

    private void ValidateMapAgreement(int begin, int records)
    {
        // Missing entries also map to zero. A format4 record has a BMP domain;
        // format12 has the full scalar domain. Never let the choice of platform
        // silently change a mapping within the common domain.
        for (var record = 0; record < records; record++)
        {
            var p = begin + 4 + 8 * record; var platform = U16(p); var encoding = U16(p + 2);
            if (!(platform == 0 && encoding != 5 || platform == 3 && encoding is 1 or 10)) continue;
            var at = begin + (int)U32(p + 4); var format = U16(at);
            if (format is not (4 or 12)) continue;
            for (var i = 0; i < mappingCount; i++)
            {
                Charge(1); var m = mappings![i]; if (format == 4 && m.Scalar > 65535) break;
                var gid = 0; var low = 0;
                var high = format == 4 ? U16(at + 6) / 2 - 1 : (int)U32(at + 12) - 1;
                while (low <= high)
                {
                    Charge(1); var mid = low + (high - low) / 2;
                    if (format == 4)
                    {
                        var segments = U16(at + 6) / 2;
                        var end = U16(at + 14 + 2 * mid); var start = U16(at + 16 + 2 * segments + 2 * mid);
                        if (m.Scalar < start) { high = mid - 1; continue; }
                        if (m.Scalar > end) { low = mid + 1; continue; }
                        var delta = U16(at + 16 + 4 * segments + 2 * mid); var ro = at + 16 + 6 * segments + 2 * mid; var range = U16(ro);
                        gid = range == 0 ? (m.Scalar + delta) & 65535 : U16(ro + range + 2 * (m.Scalar - start));
                        if (range != 0 && gid != 0) gid = (gid + delta) & 65535;
                    }
                    else
                    {
                        var q = at + 16 + 12 * mid; var start = U32(q); var end = U32(q + 4);
                        if (m.Scalar < start) { high = mid - 1; continue; }
                        if (m.Scalar > end) { low = mid + 1; continue; }
                        gid = (int)(U32(q + 8) + m.Scalar - start);
                    }
                    break;
                }
                if (gid != m.Glyph) throw Bad(at);
            }
        }
    }

    private int CmapSize()
    {
        bmpSegments = 1;
        for (var i = 0; i < mappingCount; i++)
        {
            Charge(1); var m = mappings![i]; if (m.Scalar >= 65535) break;
            if (i == 0 || mappings[i - 1].Scalar + 1 != m.Scalar || mappings[i - 1].Glyph + 1 != m.Glyph) bmpSegments++;
        }
        format4Size = 16 + 8 * bmpSegments;
        if (format4Size > 65535) format4Size = 0; // full-repertoire format12 remains exact for highly sparse BMP maps
        for (var i = 0; i < mappingCount; i++)
        { Charge(1); if (mappings![i].Scalar == 65535) { format4Size = 0; break; } }
        return checked((format4Size == 0 ? 20 : 36 + format4Size) + 16 + 12 * mappingCount);
    }

    private void WriteCmap(int output)
    {
        var has4 = format4Size != 0; var records = has4 ? 4 : 2; var sub12 = output + 4 + 8 * records + format4Size;
        FontW16(candidate!, output + 2, records);
        void Record(int index, int platform, int encoding, int sub)
        { Charge(8); var p = output + 4 + 8 * index; FontW16(candidate!, p, platform); FontW16(candidate!, p + 2, encoding); FontW32(candidate!, p + 4, (uint)(sub - output)); }
        if (has4)
        {
            var sub = output + 36;
            Record(0, 0, 3, sub); Record(1, 0, 4, sub12); Record(2, 3, 1, sub); Record(3, 3, 10, sub12);
            FontW16(candidate!, sub, 4); FontW16(candidate!, sub + 2, format4Size); FontW16(candidate!, sub + 6, 2 * bmpSegments);
            var power = 1; var selector = 0; while (2 * power <= bmpSegments) { Charge(1); power *= 2; selector++; }
            FontW16(candidate!, sub + 8, 2 * power); FontW16(candidate!, sub + 10, selector); FontW16(candidate!, sub + 12, 2 * bmpSegments - 2 * power);
            var slot = 0;
            for (var i = 0; i < mappingCount;)
            {
                Charge(1); var first = mappings![i]; if (first.Scalar >= 65535) break;
                var last = first; i++;
                while (i < mappingCount) { Charge(1); var m = mappings[i]; if (m.Scalar >= 65535 || m.Scalar != last.Scalar + 1 || m.Glyph != last.Glyph + 1) break; last = m; i++; }
                Segment(slot++, first.Scalar, last.Scalar, first.Glyph);
            }
            Segment(slot, 65535, 65535, 0);
            void Segment(int index, int first, int last, int gid)
            {
                Charge(8); FontW16(candidate!, sub + 14 + 2 * index, last);
                FontW16(candidate!, sub + 16 + 2 * bmpSegments + 2 * index, first);
                FontW16(candidate!, sub + 16 + 4 * bmpSegments + 2 * index, (gid - first) & 65535);
            }
        }
        else { Record(0, 0, 4, sub12); Record(1, 3, 10, sub12); }
        FontW16(candidate!, sub12, 12); FontW32(candidate!, sub12 + 4, (uint)(16 + 12 * mappingCount)); FontW32(candidate!, sub12 + 12, (uint)mappingCount);
        for (var i = 0; i < mappingCount; i++)
        {
            Charge(12); var m = mappings![i]; var p = sub12 + 16 + 12 * i;
            FontW32(candidate!, p, (uint)m.Scalar); FontW32(candidate!, p + 4, (uint)m.Scalar); FontW32(candidate!, p + 8, (uint)m.Glyph);
        }
    }

    private void RewriteOs2()
    {
        var os = Output(0x4f532f32); var version = FontU16(candidate!, os);
        for (var i = 0; i < 4; i++) { Charge(4); FontW32(candidate!, os + 42 + 4 * i, 0); }
        FontW32(candidate!, os + 78, 0); FontW32(candidate!, os + 82, 0);
        var first = mappingCount == 0 ? 65535 : Math.Min(65535, mappings![0].Scalar);
        var last = mappingCount == 0 ? 65535 : Math.Min(65535, mappings![mappingCount - 1].Scalar);
        FontW16(candidate!, os + 64, first); FontW16(candidate!, os + 66, last);
        if (version >= 2)
        {
            var space = false;
            for (var i = 0; i < mappingCount; i++) { Charge(1); if (mappings![i].Scalar == 32) { space = true; break; } }
            FontW16(candidate!, os + 90, 0); FontW16(candidate!, os + 92, space ? 32 : 0); FontW16(candidate!, os + 94, 0);
        }
        // xAvgCharWidth, typo/Windows metrics and present xHeight/capHeight stay original.
    }
}
