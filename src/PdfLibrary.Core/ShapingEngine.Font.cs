namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private int cmap4, cmap12;
    private void ValidateCmap()
    {
        if (U16(cmap, cmap.Start) != 0) throw Bad();
        var n = U16(cmap, cmap.Start + 2); Extent(cmap, cmap.Start + 4, n * 8L);
        for (var i = 0; i < n; i++)
        {
            var p = cmap.Start + 4 + i * 8;
            var platform = U16(cmap, p); var encoding = U16(cmap, p + 2);
            var sub = Offset(cmap, cmap.Start, p + 4, true);
            var format = U16(cmap, sub);
            if (!(platform == 0 || platform == 3 && encoding is 1 or 10)) continue;
            if (format == 4 && cmap4 == 0) cmap4 = sub;
            if (format == 12 && cmap12 == 0) cmap12 = sub;
        }
        if (cmap4 == 0 && cmap12 == 0) throw RequiredSemantics();
        if (cmap4 != 0)
        {
            var p = cmap4; var len = U16(cmap, p + 2); Extent(cmap, p, len);
            var r = new Range(p, len); var twice = U16(r, p + 6);
            if (twice == 0 || (twice & 1) != 0) throw Bad();
            var nseg = twice / 2; Extent(r, p + 14, 8L * nseg + 2);
            if (U16(r, p + 14 + nseg * 2) != 0) throw Bad();
            var previous = -1;
            for (var i = 0; i < nseg; i++)
            {
                var end = U16(r, p + 14 + i * 2); var start = U16(r, p + 16 + nseg * 2 + i * 2);
                if (start > end || start <= previous) throw Bad(); previous = end;
                var ro = p + 16 + nseg * 6 + i * 2; var delta = S16(r, p + 16 + nseg * 4 + i * 2);
                var off = U16(r, ro); if ((off & 1) != 0) throw Bad();
                if (off != 0) Extent(r, ro + off, (end - start + 1L) * 2);
                for (var scalar = start; scalar <= end; scalar++)
                {
                    var gid = off == 0 ? (scalar + delta) & 65535 : U16(r, ro + off + (scalar - start) * 2);
                    if (off != 0 && gid != 0) gid = (gid + delta) & 65535;
                    Gid(gid);
                }
            }
            if (previous != 65535) throw Bad();
        }
        if (cmap12 != 0)
        {
            var p = cmap12; if (U16(cmap, p + 2) != 0) throw Bad();
            var length = U32(cmap, p + 4); if (length > int.MaxValue) throw Bad(); Extent(cmap, p, length);
            var r = new Range(p, (int)length); var groups = U32(r, p + 12); Extent(r, p + 16, groups * 12L);
            long previous = -1;
            for (uint i = 0; i < groups; i++)
            {
                var q = p + 16 + (int)i * 12; var start = U32(r, q); var end = U32(r, q + 4); var gid = U32(r, q + 8);
                if (start > end || start <= previous || end > 0x10FFFF || gid + (ulong)end - start >= (ulong)glyphCount) throw Bad();
                previous = end;
            }
        }
    }
    private ushort Map(int scalar)
    {
        if (cmap12 != 0)
        {
            var n = (int)U32(cmap, cmap12 + 12); var low = 0; var high = n - 1;
            while (low <= high)
            {
                Charge(1); var mid = low + (high - low) / 2; var p = cmap12 + 16 + mid * 12;
                var start = U32(cmap, p); var end = U32(cmap, p + 4);
                if (scalar < start) high = mid - 1;
                else if (scalar > end) low = mid + 1;
                else return (ushort)Gid((int)(U32(cmap, p + 8) + scalar - start));
            }
        }
        if (cmap4 != 0 && scalar <= 65535)
        {
            var p = cmap4; var n = U16(cmap, p + 6) / 2;
            for (var i = 0; i < n; i++)
            {
                var end = U16(cmap, p + 14 + i * 2); if (scalar > end) continue;
                var start = U16(cmap, p + 16 + n * 2 + i * 2); if (scalar < start) return 0;
                var delta = S16(cmap, p + 16 + n * 4 + i * 2);
                var ro = p + 16 + n * 6 + i * 2; var off = U16(cmap, ro);
                var gid = off == 0 ? (scalar + delta) & 65535 : U16(cmap, ro + off + (scalar - start) * 2);
                if (off != 0 && gid != 0) gid = (gid + delta) & 65535;
                return (ushort)Gid(gid);
            }
        }
        return 0;
    }

    private void ParseGdef()
    {
        if (gdef.Length == 0) return;
        var p = gdef.Start; var major = U16(gdef, p); var minor = U16(gdef, p + 2);
        if (major != 1 || minor is not (0 or 2 or 3)) throw RequiredSemantics();
        glyphClasses = Offset(gdef, p, p + 4, nullable: true);
        var attachments = Offset(gdef, p, p + 6, nullable: true);
        var carets = Offset(gdef, p, p + 8, nullable: true);
        markClasses = Offset(gdef, p, p + 10, nullable: true);
        if (glyphClasses != 0) Class(gdef, glyphClasses, 0, 4);
        if (markClasses != 0) Class(gdef, markClasses, 0, 255);
        if (minor >= 2) markSets = Offset(gdef, p, p + 12, nullable: true);
        if (minor >= 3 && U32(gdef, p + 14) != 0) throw RequiredSemantics();
        if (markSets != 0)
        {
            if (U16(gdef, markSets) != 1) throw Bad(); var n = U16(gdef, markSets + 2);
            Extent(gdef, markSets + 4, n * 4L);
            for (var i = 0; i < n; i++) Coverage(gdef, Offset(gdef, markSets, markSets + 4 + i * 4, true), 0);
        }
        if (attachments != 0) ValidateGdefList(attachments, false);
        if (carets != 0) ValidateGdefList(carets, true);
    }

    private void ValidateGdefList(int p, bool caret)
    {
        var cov = Offset(gdef, p, p); var n = U16(gdef, p + 2);
        if (n != CoverageCount(gdef, cov)) throw Bad(); Extent(gdef, p + 4, n * 2L);
        for (var i = 0; i < n; i++)
        {
            var item = Offset(gdef, p, p + 4 + i * 2); var m = U16(gdef, item); Extent(gdef, item + 2, m * 2L); var previous = -1;
            for (var j = 0; j < m; j++)
            {
                if (!caret)
                { var point = U16(gdef, item + 2 + j * 2); if (point <= previous) throw Bad(); previous = point; continue; }
                var value = Offset(gdef, item, item + 2 + j * 2); var format = U16(gdef, value); _ = U16(gdef, value + 2);
                if (format == 3)
                { var device = Offset(gdef, value, value + 4, nullable: true); if (device != 0) Device(gdef, device); }
                else if (format is not (1 or 2)) throw Bad();
            }
        }
    }

    // Coverage returns the coverage index, or -1. Every record is validated even
    // when the queried glyph is absent, including dense index correspondence.
    private int Coverage(Range r, int p, int gid)
    {
        var format = U16(r, p); var n = U16(r, p + 2); var result = -1; var previous = -1; var index = 0;
        if (format == 1)
        {
            Extent(r, p + 4, n * 2L);
            for (var i = 0; i < n; i++) { var g = Gid(U16(r, p + 4 + i * 2)); if (g <= previous) throw Bad(); previous = g; if (g == gid) result = i; }
        }
        else if (format == 2)
        {
            Extent(r, p + 4, n * 6L);
            for (var i = 0; i < n; i++)
            {
                var q = p + 4 + i * 6; var start = Gid(U16(r, q)); var end = Gid(U16(r, q + 2));
                if (start > end || start <= previous || U16(r, q + 4) != index) throw Bad();
                if (gid >= start && gid <= end) result = index + gid - start;
                index += end - start + 1; previous = end;
            }
        }
        else throw Bad();
        return result;
    }
    private int CoverageCount(Range r, int p)
    {
        Coverage(r, p, -1);
        var n = U16(r, p + 2); if (U16(r, p) == 1) return n;
        if (n == 0) return 0;
        var q = p + 4 + (n - 1) * 6;
        return U16(r, q + 4) + U16(r, q + 2) - U16(r, q) + 1;
    }
    private int CoverageGlyph(Range r, int p, int index)
    {
        var n = U16(r, p + 2);
        if (U16(r, p) == 1) return Gid(U16(r, p + 4 + index * 2));
        for (var i = 0; i < n; i++)
        {
            var q = p + 4 + i * 6; var first = U16(r, q + 4); var start = U16(r, q); var end = U16(r, q + 2);
            if (index >= first && index <= first + end - start) return Gid(start + index - first);
        }
        throw Bad();
    }
    private int Class(Range r, int p, int gid, int maximum = 65535)
    {
        if (p == 0) return 0;
        var format = U16(r, p); var result = 0;
        if (format == 1)
        {
            var start = U16(r, p + 2); var n = U16(r, p + 4); Extent(r, p + 6, n * 2L);
            if ((long)start + n > glyphCount) throw Bad();
            for (var i = 0; i < n; i++) { var value = U16(r, p + 6 + i * 2); if (value > maximum) throw Bad(); if (gid == start + i) result = value; }
        }
        else if (format == 2)
        {
            var n = U16(r, p + 2); Extent(r, p + 4, n * 6L); var previous = -1;
            for (var i = 0; i < n; i++)
            {
                var q = p + 4 + i * 6; var start = Gid(U16(r, q)); var end = Gid(U16(r, q + 2)); var value = U16(r, q + 4);
                if (start > end || start <= previous || value > maximum) throw Bad(); previous = end;
                if (gid >= start && gid <= end) result = value;
            }
        }
        else throw Bad();
        return result;
    }
    private bool Ignored(int i, int flags, int filter)
    {
        var cls = Class(gdef, glyphClasses, glyphs[i].Id, 4);
        if (cls == 1 && (flags & 2) != 0 || cls == 2 && (flags & 4) != 0 || cls == 3 && (flags & 8) != 0) return true;
        if (cls != 3) return false;
        if ((flags & 16) != 0)
        {
            if (markSets == 0 || filter >= U16(gdef, markSets + 2)) throw Bad();
            return Coverage(gdef, Offset(gdef, markSets, markSets + 4 + filter * 4, true), glyphs[i].Id) < 0;
        }
        var attachment = flags >> 8;
        return attachment != 0 && Class(gdef, markClasses, glyphs[i].Id, 255) != attachment;
    }
    private int Next(int i, int direction, int flags, int filter)
    {
        for (i += direction; i >= 0 && i < count; i += direction) { Charge(1); if (!Ignored(i, flags, filter)) return i; }
        return -1;
    }
}
