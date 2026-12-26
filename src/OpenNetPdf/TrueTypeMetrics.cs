namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal sealed record FontMetrics(string Name, ushort[] Glyphs, decimal[] Widths,
        int Flags, decimal XMin, decimal YMin, decimal XMax, decimal YMax,
        decimal Ascent, decimal Descent, decimal CapHeight, decimal ItalicAngle, decimal StemV)
    {
        internal byte[][]? CffNames { get; init; }
        internal bool IsCff => CffNames is not null;
    }

    private sealed partial class FontValidation
    {
        private readonly record struct OutlinePoint(decimal X, decimal Y);
        private readonly record struct Crossing(decimal X, int Change);

        internal FontMetrics Metrics()
        {
            if (IsCff) return CffMetrics();
            var head = Table(tableCount, 0x68656164).Begin;
            var os2 = Table(tableCount, 0x4f532f32).Begin;
            var post = Table(tableCount, 0x706f7374).Begin;
            var hhea = Table(tableCount, 0x68686561).Begin;
            var hmtx = Table(tableCount, 0x686d7478).Begin;
            var units = UInt16(head + 18);
            var ascent = unchecked((short)UInt16(os2 + 68));
            var descent = unchecked((short)UInt16(os2 + 70));
            if (ascent <= 0 || descent > 0) throw Unsupported(os2 + 68);
            var h = MappedGlyph(unicodeMap, 72);
            if (h == 0) throw Unsupported(unicodeMap);
            var hBegin = glyfBegin + glyphOffsets![h];
            var hEnd = glyfBegin + glyphOffsets[h + 1];
            if (hEnd - hBegin < 10) throw Unsupported(hBegin);
            var cap = UInt16(os2) >= 2 ? unchecked((short)UInt16(os2 + 88)) : unchecked((short)UInt16(hBegin + 8));
            if (cap <= 0 || (UInt16(os2) < 2 && unchecked((short)UInt16(hBegin + 4)) != 0)) throw Unsupported(os2);
            var stem = EstimateStem(h, cap);
            var metrics = UInt16(hhea + 34);
            ChargeValidation(190);
            var glyphs = new ushort[95]; var widths = new decimal[95];
            for (var i = 0; i < 95; i++)
            {
                ChargeValidation(2);
                var gid = MappedGlyph(unicodeMap, i + 32);
                glyphs[i] = (ushort)gid;
                widths[i] = UInt16(hmtx + 4 * Math.Min(gid, metrics - 1)) * 1000m / units;
            }
            var angle = unchecked((int)UInt32(post + 4)) / 65536m;
            var selection = UInt16(os2 + 62);
            if ((angle != 0) != ((selection & 1) != 0)) throw Malformed(os2 + 62);
            var flags = ClassifyRepertoire() | (UInt32(post + 12) != 0 ? 1 : 0) | (angle != 0 ? 64 : 0);
            return new FontMetrics(PostScriptName(), glyphs, widths, flags,
                unchecked((short)UInt16(head + 36)) * 1000m / units,
                unchecked((short)UInt16(head + 38)) * 1000m / units,
                unchecked((short)UInt16(head + 40)) * 1000m / units,
                unchecked((short)UInt16(head + 42)) * 1000m / units,
                ascent * 1000m / units, descent * 1000m / units, cap * 1000m / units, angle, stem);
        }

        private string PostScriptName()
        {
            var begin = Table(tableCount, 0x6e616d65).Begin;
            var records = UInt16(begin + 2); var strings = UInt16(begin + 4);
            for (var i = 0; i < records; i++)
            {
                var at = begin + 6 + 12 * i;
                var platform = UInt16(at); var encoding = UInt16(at + 2);
                if (UInt16(at + 6) != 6 || (platform != 0 && !(platform == 3 && (encoding is 0 or 1 or 10)))) continue;
                var bytes = UInt16(at + 8); var offset = UInt16(at + 10);
                Span<char> name = stackalloc char[63];
                ChargeValidation(bytes / 2);
                for (var j = 0; j < bytes / 2; j++) name[j] = (char)UInt16(begin + strings + offset + 2 * j);
                return new string(name[..(bytes / 2)]);
            }
            throw Unsupported(begin);
        }

        private int ClassifyRepertoire()
        {
            // ISO32000-1 AnnexD.2 + SHY/NBSP aliases, pinned D8EB3DE2 (231 scalars).
            ReadOnlySpan<ushort> latin = [0x0020, 0x0021, 0x0022, 0x0023, 0x0024, 0x0025, 0x0026, 0x0027, 0x0028, 0x0029, 0x002A, 0x002B, 0x002C, 0x002D, 0x002E, 0x002F, 0x0030, 0x0031, 0x0032, 0x0033, 0x0034, 0x0035, 0x0036, 0x0037, 0x0038, 0x0039, 0x003A, 0x003B, 0x003C, 0x003D, 0x003E, 0x003F, 0x0040, 0x0041, 0x0042, 0x0043, 0x0044, 0x0045, 0x0046, 0x0047, 0x0048, 0x0049, 0x004A, 0x004B, 0x004C, 0x004D, 0x004E, 0x004F, 0x0050, 0x0051, 0x0052, 0x0053, 0x0054, 0x0055, 0x0056, 0x0057, 0x0058, 0x0059, 0x005A, 0x005B, 0x005C, 0x005D, 0x005E, 0x005F, 0x0060, 0x0061, 0x0062, 0x0063, 0x0064, 0x0065, 0x0066, 0x0067, 0x0068, 0x0069, 0x006A, 0x006B, 0x006C, 0x006D, 0x006E, 0x006F, 0x0070, 0x0071, 0x0072, 0x0073, 0x0074, 0x0075, 0x0076, 0x0077, 0x0078, 0x0079, 0x007A, 0x007B, 0x007C, 0x007D, 0x007E, 0x00A0, 0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7, 0x00A8, 0x00A9, 0x00AA, 0x00AB, 0x00AC, 0x00AD, 0x00AE, 0x00AF, 0x00B0, 0x00B1, 0x00B2, 0x00B3, 0x00B4, 0x00B5, 0x00B6, 0x00B7, 0x00B8, 0x00B9, 0x00BA, 0x00BB, 0x00BC, 0x00BD, 0x00BE, 0x00BF, 0x00C0, 0x00C1, 0x00C2, 0x00C3, 0x00C4, 0x00C5, 0x00C6, 0x00C7, 0x00C8, 0x00C9, 0x00CA, 0x00CB, 0x00CC, 0x00CD, 0x00CE, 0x00CF, 0x00D0, 0x00D1, 0x00D2, 0x00D3, 0x00D4, 0x00D5, 0x00D6, 0x00D7, 0x00D8, 0x00D9, 0x00DA, 0x00DB, 0x00DC, 0x00DD, 0x00DE, 0x00DF, 0x00E0, 0x00E1, 0x00E2, 0x00E3, 0x00E4, 0x00E5, 0x00E6, 0x00E7, 0x00E8, 0x00E9, 0x00EA, 0x00EB, 0x00EC, 0x00ED, 0x00EE, 0x00EF, 0x00F0, 0x00F1, 0x00F2, 0x00F3, 0x00F4, 0x00F5, 0x00F6, 0x00F7, 0x00F8, 0x00F9, 0x00FA, 0x00FB, 0x00FC, 0x00FD, 0x00FE, 0x00FF, 0x0131, 0x0141, 0x0142, 0x0152, 0x0153, 0x0160, 0x0161, 0x0178, 0x017D, 0x017E, 0x0192, 0x02C6, 0x02C7, 0x02D8, 0x02D9, 0x02DA, 0x02DB, 0x02DC, 0x02DD, 0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E, 0x2020, 0x2021, 0x2022, 0x2026, 0x2030, 0x2039, 0x203A, 0x2044, 0x20AC, 0x2122, 0x2212, 0xFB01, 0xFB02];
            var cmap = Table(tableCount, 0x636d6170).Begin;
            var count = UInt16(cmap + 2); var symbolic = false;
            for (var record = 0; record < count; record++)
            {
                var entry = cmap + 4 + 8 * record;
                var platform = UInt16(entry); var encoding = UInt16(entry + 2);
                if (platform != 0 && !(platform == 3 && (encoding is 1 or 10))) continue;
                var table = cmap + (int)UInt32(entry + 4);
                var segments = UInt16(table + 6) / 2;
                for (var segment = 0; segment < segments; segment++)
                {
                    var first = UInt16(table + 16 + 2 * segments + 2 * segment);
                    var last = UInt16(table + 14 + 2 * segment);
                    for (var code = (int)first; code <= last; code++)
                    {
                        ChargeValidation(1);
                        if (MappedGlyph(table, code) == 0) continue;
                        var low = 0; var high = latin.Length - 1; var found = false;
                        while (low <= high)
                        {
                            ChargeValidation(1);
                            var middle = low + (high - low) / 2;
                            var member = latin[middle];
                            if (member == code) { found = true; break; }
                            if (member < code) low = middle + 1; else high = middle - 1;
                        }
                        symbolic |= !found;
                    }
                }
            }
            return symbolic ? 4 : 32;
        }

        private int EstimateStem(int gid, decimal capHeight)
        {
            if (gid == 0) throw Unsupported(unicodeMap);
            var begin = glyfBegin + glyphOffsets![gid];
            var end = glyfBegin + glyphOffsets[gid + 1];
            if (begin == end) throw Unsupported(begin);
            var contours = unchecked((short)UInt16(begin));
            if (contours <= 0) throw Unsupported(begin);
            var pointCount = UInt16(begin + 10 + 2 * (contours - 1)) + 1;
            var storage = 128L * (2L * pointCount + contours);
            // Endpoints, point records and flags remain live with two crossing inventories.
            Reserve(storage);
            int[]? ends = null;
            byte[]? flags = null;
            OutlinePoint[]? points = null;
            Crossing[]? crossings = null;
            Crossing[]? scratch = null;
            long crossingStorage = 0;
            try
            {
                ChargeValidation(contours + 2L * pointCount);
                ends = new int[contours]; flags = new byte[pointCount]; points = new OutlinePoint[pointCount];
                var cursor = begin + 10;
                for (var i = 0; i < contours; i++) ends[i] = GlyphWord(ref cursor, end);
                var instructions = GlyphWord(ref cursor, end);
                for (var at = 0; at < instructions; at += 1024) Visit(cursor + at, Math.Min(1024, instructions - at));
                cursor += instructions;
                for (var at = 0; at < pointCount;)
                {
                    var field = cursor;
                    var flag = GlyphByte(ref cursor, end);
                    if ((flag & 1) == 0) throw Unsupported(field);
                    var repeat = (flag & 8) != 0 ? GlyphByte(ref cursor, end) : 0;
                    ChargeValidation(repeat + 1);
                    for (var j = 0; j <= repeat; j++) flags[at++] = flag;
                }
                for (var axis = 0; axis < 2; axis++)
                {
                    var value = 0;
                    var shortBit = axis == 0 ? 2 : 4; var sameBit = axis == 0 ? 16 : 32;
                    for (var i = 0; i < pointCount; i++)
                    {
                        ChargeValidation(1);
                        var flag = flags[i]; var delta = 0;
                        if ((flag & shortBit) != 0) { delta = GlyphByte(ref cursor, end); if ((flag & sameBit) == 0) delta = -delta; }
                        else if ((flag & sameBit) == 0) delta = unchecked((short)GlyphWord(ref cursor, end));
                        value = checked(value + delta);
                        points[i] = axis == 0 ? new OutlinePoint(value, 0) : new OutlinePoint(points[i].X, value);
                    }
                }
                var nextCrossingStorage = 128L * 2 * pointCount;
                Reserve(nextCrossingStorage);
                crossingStorage = nextCrossingStorage;
                ChargeValidation(2L * pointCount);
                crossings = new Crossing[pointCount]; scratch = new Crossing[pointCount];
                var quarter = WidthAt(capHeight / 4);
                var threeQuarter = WidthAt(3 * capHeight / 4);
                if (quarter <= 0 || quarter != threeQuarter) throw Unsupported(begin);
                var units = UInt16(Table(tableCount, 0x68656164).Begin + 18);
                return checked((int)decimal.Round(quarter * 1000 / units, 0, MidpointRounding.AwayFromZero));

                decimal WidthAt(decimal line)
                {
                    var count = 0; var first = 0;
                    foreach (var last in ends)
                    {
                        for (var i = first; i <= last; i++)
                        {
                            ChargeValidation(1);
                            var a = points[i]; var b = points[i == last ? first : i + 1];
                            if (!((a.Y <= line && b.Y > line) || (b.Y <= line && a.Y > line))) continue;
                            crossings[count++] = new Crossing(checked(a.X + (line - a.Y) * (b.X - a.X) / (b.Y - a.Y)), b.Y > a.Y ? 1 : -1);
                        }
                        first = last + 1;
                    }
                    for (var width = 1; width < count; width *= 2)
                    {
                        for (var start = 0; start < count; start += 2 * width)
                        {
                            var middle = Math.Min(start + width, count); var stop = Math.Min(start + 2 * width, count);
                            var left = start; var right = middle;
                            for (var at = start; at < stop; at++)
                            {
                                ChargeValidation(2);
                                scratch[at] = right == stop || (left < middle && crossings[left].X <= crossings[right].X) ? crossings[left++] : crossings[right++];
                            }
                        }
                        (crossings, scratch) = (scratch, crossings);
                    }
                    decimal smallest = decimal.MaxValue, intervalStart = 0;
                    var winding = 0;
                    for (var i = 0; i < count;)
                    {
                        ChargeValidation(1);
                        var x = crossings[i].X;
                        var before = winding;
                        while (i < count)
                        {
                            ChargeValidation(1);
                            if (crossings[i].X != x) break;
                            winding += crossings[i++].Change;
                        }
                        if (before == 0 && winding != 0) intervalStart = x;
                        if (before != 0 && winding == 0 && x > intervalStart) smallest = Math.Min(smallest, x - intervalStart);
                    }
                    return smallest == decimal.MaxValue ? 0 : smallest;
                }
            }
            finally
            {
                ends = null; flags = null; points = null; crossings = null; scratch = null;
                Storage -= storage + crossingStorage; owner.liveStorage -= storage + crossingStorage;
                owner.importOperation?.ChangeStorage(-storage - crossingStorage);
                ExternalStorage?.Invoke(-storage - crossingStorage);
            }
        }
    }
}
