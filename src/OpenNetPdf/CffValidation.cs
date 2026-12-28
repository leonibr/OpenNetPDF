using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed partial class FontValidation
    {
        private ushort[] cffAdvances = [];
        private ushort[] cffMapped = [];
        private byte[][] cffGlyphNames = [];
        private decimal cffStem = 80;
        private int cffBegin, cffEnd;
        private bool cffSymbolic;
        private CffType2Range[] cffSections = [];
        private int cffSectionCount;

        private void CffSection(int offset, int bytes)
        {
            if (offset < cffBegin || bytes < 0 || offset > cffEnd - bytes) throw CffBad(offset);
            for (var i = 0; i < cffSectionCount; i++)
            {
                ChargeCff(1); var prior = cffSections[i];
                if (bytes != 0 && prior.Length != 0 && offset < prior.Offset + prior.Length && prior.Offset < offset + bytes) throw CffBad(offset);
            }
            if (cffSectionCount == cffSections.Length) throw CffBad(offset);
            cffSections[cffSectionCount++] = new(offset, bytes);
        }

        private void CffDirectory(int count)
        {
            if (limits.EmbeddingMode == PdfFontEmbeddingMode.Subset) throw CffUnsupported(0);
            if (count > 4095) throw CffBad(4);
            var directoryPower = 1; var directorySelector = 0;
            while (directoryPower * 2 <= count) { ChargeCff(1); directoryPower *= 2; directorySelector++; }
            if (UInt16(6) != directoryPower * 16 || UInt16(8) != directorySelector || UInt16(10) != count * 16 - directoryPower * 16) throw CffBad(6);
            for (var i = 0; i < count; i++)
            {
                var tag = UInt32(12 + 16 * i);
                if (tag != 0x44534947 && !KnownOpenTypeTable(tag, true)) throw CffUnsupported(12 + 16 * i);
            }
            Head(count);
            var head = Table(count, 0x68656164).Begin;
            if (UInt16(head + 18) != 1000) throw CffUnsupported(head + 18);
            var (maxp, maxpBytes) = Table(count, 0x6d617870);
            if (maxpBytes < 6) throw CffBad(maxp);
            if (UInt32(maxp) != 0x5000) throw CffUnsupported(maxp);
            glyphCount = UInt16(maxp + 4);
            if (glyphCount == 0) throw CffBad(maxp + 4);
            if (glyphCount > limits.MaxGlyphs) throw CffLimit("MaxGlyphs");
            var (hhea, hheaBytes) = Table(count, 0x68686561);
            if (hheaBytes < 36) throw CffBad(hhea);
            if (UInt32(hhea) != 0x10000 || UInt16(hhea + 32) != 0) throw CffUnsupported(hhea);
            for (var at = 24; at <= 30; at += 2) if (UInt16(hhea + at) != 0) throw CffBad(hhea + at);
            var metrics = UInt16(hhea + 34);
            if (metrics == 0 || metrics > glyphCount) throw CffBad(hhea + 34);
            var (hmtx, hmtxBytes) = Table(count, 0x686d7478);
            if (hmtxBytes < 4 * metrics + 2 * (glyphCount - metrics)) throw CffBad(hmtx);
            Reserve(ArrayStorage(glyphCount, 2)); ChargeCff(glyphCount);
            cffAdvances = new ushort[glyphCount];
            for (var gid = 0; gid < glyphCount; gid++)
            {
                cffAdvances[gid] = UInt16(hmtx + 4 * Math.Min(gid, metrics - 1));
                UInt16(gid < metrics ? hmtx + 4 * gid + 2 : hmtx + 4 * metrics + 2 * (gid - metrics));
            }
            Names(count); Rights(count);
            var (os2, os2Bytes) = Table(count, 0x4f532f32);
            if (UInt16(os2) < 2) throw CffUnsupported(os2);
            if (os2Bytes < (UInt16(os2) == 5 ? 100 : 96)) throw CffBad(os2);
            var (post, postBytes) = Table(count, 0x706f7374);
            if (postBytes < 32) throw CffBad(post);
            if (UInt32(post) != 0x30000) throw CffUnsupported(post);
            CffCmap(count);
            CffProgram(count);
        }

        private void CffCmap(int count)
        {
            var (begin, bytes) = Table(count, 0x636d6170);
            if (bytes < 4 || UInt16(begin) != 0) throw CffBad(begin);
            var records = UInt16(begin + 2);
            if (4 + 8 * records > bytes) throw CffBad(begin);
            Reserve(ArrayStorage(95, 2)); ChargeCff(95); cffMapped = new ushort[95];
            var selected = false;
            for (var r = 0; r < records; r++)
            {
                var entry = begin + 4 + 8 * r; var platform = UInt16(entry); var encoding = UInt16(entry + 2);
                var offset = UInt32(entry + 4);
                if (offset < 4 + 8 * records || offset > bytes - 2) throw CffBad(entry + 4);
                var table = begin + (int)offset; var format = UInt16(table);
                var unicode = platform == 0 || platform == 3 && encoding is 1 or 10;
                if (format is not (4 or 12))
                { OptionalCmapExtent(table, format, bytes - (int)offset, entry + 4); throw CffUnsupported(table); }
                if (format == 4)
                {
                    if (bytes - offset < 16) throw CffBad(table);
                    var size = UInt16(table + 2); var doubled = UInt16(table + 6);
                    if (size < 16 || size > bytes - offset || doubled == 0 || (doubled & 1) != 0) throw CffBad(table);
                    var segments = doubled / 2;
                    if (16 + 8 * segments > size || UInt16(table + 14 + 2 * segments) != 0) throw CffBad(table);
                    var previous = -1;
                    for (var segment = 0; segment < segments; segment++)
                    {
                        var last = UInt16(table + 14 + 2 * segment);
                        var first = UInt16(table + 16 + 2 * segments + 2 * segment);
                        if (first > last || first <= previous) throw CffBad(table);
                        previous = last;
                        var rangeField = table + 16 + 6 * segments + 2 * segment; var range = UInt16(rangeField);
                        if ((range & 1) != 0) throw CffBad(rangeField);
                        for (var code = (int)first; code <= last; code++)
                        {
                            ChargeCff(1); var delta = UInt16(table + 16 + 4 * segments + 2 * segment);
                            var gid = (code + delta) & 65535;
                            if (range != 0)
                            {
                                var field = rangeField + range + 2 * (code - first);
                                if (field < table + 16 + 8 * segments || field > table + size - 2) throw CffBad(rangeField);
                                gid = UInt16(field); if (gid != 0) gid = (gid + delta) & 65535;
                            }
                            if (gid >= glyphCount) throw CffBad(table);
                            if (unicode && gid != 0 && !CffLatinScalar((uint)code)) cffSymbolic = true;
                        }
                    }
                    if (previous != 65535 || UInt16(table + 16 + 2 * segments + 2 * (segments - 1)) != 65535) throw CffBad(table);
                }
                else if (format == 12)
                {
                    if (bytes - offset < 16 || UInt16(table + 2) != 0) throw CffBad(table);
                    var size = UInt32(table + 4); var groups = UInt32(table + 12);
                    if (size < 16 || size > bytes - offset || 16UL + 12UL * groups > size) throw CffBad(table);
                    long previous = -1;
                    for (var g = 0; g < groups; g++)
                    {
                        var entryAt = table + 16 + 12 * g; var first = UInt32(entryAt); var last = UInt32(entryAt + 4); var gid = UInt32(entryAt + 8);
                        if (first > last || first <= previous || last > 0x10ffff || (first <= 0xdfff && last >= 0xd800) ||
                            (ulong)gid + last - first >= (ulong)glyphCount) throw CffBad(entryAt);
                        for (var scalar = (ulong)first; scalar <= last; scalar++)
                        { ChargeCff(1); if (unicode && gid + scalar - first != 0 && !CffLatinScalar((uint)scalar)) cffSymbolic = true; }
                        previous = last;
                    }
                }
                else throw CffUnsupported(table);
                if (!unicode) continue;
                for (var code = 32; code <= 126; code++)
                {
                    var gid = format == 4 ? MappedGlyph(table, code) : CffMap12(table, code);
                    if (selected && cffMapped[code - 32] != gid) throw CffBad(table);
                    cffMapped[code - 32] = (ushort)gid;
                }
                selected = true;
            }
            if (!selected) throw CffUnsupported(begin);
        }

        private bool CffLatinScalar(uint code)
        {
            ReadOnlySpan<ushort> latin = [0x0020, 0x0021, 0x0022, 0x0023, 0x0024, 0x0025, 0x0026, 0x0027, 0x0028, 0x0029, 0x002A, 0x002B, 0x002C, 0x002D, 0x002E, 0x002F, 0x0030, 0x0031, 0x0032, 0x0033, 0x0034, 0x0035, 0x0036, 0x0037, 0x0038, 0x0039, 0x003A, 0x003B, 0x003C, 0x003D, 0x003E, 0x003F, 0x0040, 0x0041, 0x0042, 0x0043, 0x0044, 0x0045, 0x0046, 0x0047, 0x0048, 0x0049, 0x004A, 0x004B, 0x004C, 0x004D, 0x004E, 0x004F, 0x0050, 0x0051, 0x0052, 0x0053, 0x0054, 0x0055, 0x0056, 0x0057, 0x0058, 0x0059, 0x005A, 0x005B, 0x005C, 0x005D, 0x005E, 0x005F, 0x0060, 0x0061, 0x0062, 0x0063, 0x0064, 0x0065, 0x0066, 0x0067, 0x0068, 0x0069, 0x006A, 0x006B, 0x006C, 0x006D, 0x006E, 0x006F, 0x0070, 0x0071, 0x0072, 0x0073, 0x0074, 0x0075, 0x0076, 0x0077, 0x0078, 0x0079, 0x007A, 0x007B, 0x007C, 0x007D, 0x007E, 0x00A0, 0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7, 0x00A8, 0x00A9, 0x00AA, 0x00AB, 0x00AC, 0x00AD, 0x00AE, 0x00AF, 0x00B0, 0x00B1, 0x00B2, 0x00B3, 0x00B4, 0x00B5, 0x00B6, 0x00B7, 0x00B8, 0x00B9, 0x00BA, 0x00BB, 0x00BC, 0x00BD, 0x00BE, 0x00BF, 0x00C0, 0x00C1, 0x00C2, 0x00C3, 0x00C4, 0x00C5, 0x00C6, 0x00C7, 0x00C8, 0x00C9, 0x00CA, 0x00CB, 0x00CC, 0x00CD, 0x00CE, 0x00CF, 0x00D0, 0x00D1, 0x00D2, 0x00D3, 0x00D4, 0x00D5, 0x00D6, 0x00D7, 0x00D8, 0x00D9, 0x00DA, 0x00DB, 0x00DC, 0x00DD, 0x00DE, 0x00DF, 0x00E0, 0x00E1, 0x00E2, 0x00E3, 0x00E4, 0x00E5, 0x00E6, 0x00E7, 0x00E8, 0x00E9, 0x00EA, 0x00EB, 0x00EC, 0x00ED, 0x00EE, 0x00EF, 0x00F0, 0x00F1, 0x00F2, 0x00F3, 0x00F4, 0x00F5, 0x00F6, 0x00F7, 0x00F8, 0x00F9, 0x00FA, 0x00FB, 0x00FC, 0x00FD, 0x00FE, 0x00FF, 0x0131, 0x0141, 0x0142, 0x0152, 0x0153, 0x0160, 0x0161, 0x0178, 0x017D, 0x017E, 0x0192, 0x02C6, 0x02C7, 0x02D8, 0x02D9, 0x02DA, 0x02DB, 0x02DC, 0x02DD, 0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E, 0x2020, 0x2021, 0x2022, 0x2026, 0x2030, 0x2039, 0x203A, 0x2044, 0x20AC, 0x2122, 0x2212, 0xFB01, 0xFB02];
            var low = 0; var high = latin.Length - 1;
            while (low <= high)
            {
                ChargeCff(1); var middle = low + (high - low) / 2;
                if (latin[middle] == code) return true;
                if (latin[middle] < code) low = middle + 1; else high = middle - 1;
            }
            return false;
        }

        private int CffMap12(int table, int code)
        {
            var groups = UInt32(table + 12);
            for (var g = 0; g < groups; g++)
            {
                var entry = table + 16 + 12 * g; var first = UInt32(entry); var last = UInt32(entry + 4);
                if (code >= first && code <= last) return checked((int)(UInt32(entry + 8) + code - first));
            }
            return 0;
        }

        private CffType2Range[] CffIndex(ref int cursor)
        {
            var start = cursor; var count = CffU16(ref cursor);
            if (count > limits.MaxCffIndexEntries) throw CffLimit("MaxCffIndexEntries");
            Reserve(ArrayStorage(count, 8)); ChargeCff(count); var result = new CffType2Range[count];
            if (count == 0) { CffSection(start, cursor - start); return result; }
            var width = CffByte(ref cursor);
            if (width is < 1 or > 4 || (long)cursor + (long)(count + 1) * width > cffEnd) throw CffBad(cursor);
            uint previous = 0;
            for (var i = 0; i <= count; i++)
            {
                uint value = 0; for (var b = 0; b < width; b++) value = (value << 8) | (uint)CffByte(ref cursor);
                if ((i == 0 && value != 1) || value < previous || value > (long)cffEnd - cffBegin + 1) throw CffBad(cursor - width);
                if (i != 0) result[i - 1] = new(checked((int)previous), checked((int)(value - previous)));
                previous = value;
            }
            if (previous == 0 || (ulong)cursor + previous - 1 > (ulong)cffEnd) throw CffBad(start);
            var origin = cursor - 1;
            for (var i = 0; i < count; i++) { ChargeCff(1); result[i] = result[i] with { Offset = checked(origin + result[i].Offset) }; }
            cursor = checked(origin + (int)previous); CffSection(start, cursor - start); return result;
        }

        private int CffByte(ref int cursor)
        { if (cursor < cffBegin || cursor >= cffEnd) throw CffBad(cursor); Visit(cursor, 1); return data[cursor++]; }
        private int CffU16(ref int cursor) => (CffByte(ref cursor) << 8) | CffByte(ref cursor);
        private int CffOffset(double value, int at)
        { if (!double.IsFinite(value) || value < 0 || value > int.MaxValue || value != Math.Truncate(value)) throw CffBad(at); return (int)value; }
        private void ChargeCff(long amount)
        {
            for (long at = 0; at < amount; at += 1024) ChargeValidation(Math.Min(1024, amount - at));
        }
        private PdfException CffBad(int at) => new("MalformedInput", operation, featureId: "PDF-013", sourceOffset: at);
        private PdfException CffUnsupported(int at) => new("UnsupportedFeature", operation, featureId: "PDF-013", sourceOffset: at);
        private PdfException CffLimit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    }
}
