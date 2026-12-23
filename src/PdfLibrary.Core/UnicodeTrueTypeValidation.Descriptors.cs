using System.Runtime.CompilerServices;

namespace PdfLibrary;

internal sealed partial class UnicodeTrueTypeValidation
{
    private readonly record struct OutlinePoint(decimal X, decimal Y);
    private readonly record struct Crossing(decimal X, int Change);
    // current-unicode-font-descriptor-policy.md: source-outline estimate.
    // Quadratics use exactly256 dyadic
    // segments; this does not change legacy I11 metrics or certify ink geometry.
        private int EstimateStem(int gid, decimal capHeight)
        {
            if (gid == 0) throw Unsupported(Table(0x636d6170).Begin);
            var begin = glyfBegin + glyphOffsets![gid];
            var end = glyfBegin + glyphOffsets[gid + 1];
            if (begin == end) throw Unsupported(begin);
            var contours = unchecked((short)UInt16(begin));
            if (contours <= 0) throw Unsupported(begin);
            var pointCount = UInt16(begin + 10 + 2 * (contours - 1)) + 1;
            var storage = ArrayStorage(contours, 4) + ArrayStorage(pointCount) + ArrayStorage(pointCount, Unsafe.SizeOf<OutlinePoint>());
            // Endpoints, point records and flags remain live with two crossing inventories.
            Reserve(storage);
            int[]? ends = null;
            byte[]? flags = null;
            OutlinePoint[]? points = null;
            Crossing[]? crossings = null;
            Crossing[]? scratch = null;
            long crossingStorage = 0;
            Exception? primary = null;
            try
            {
                ChargeValidation(4L * contours + (1L + Unsafe.SizeOf<OutlinePoint>()) * pointCount); checkpoint();
                ends = new int[contours]; flags = new byte[pointCount]; points = new OutlinePoint[pointCount];
                var cursor = begin + 10;
                for (var i = 0; i < contours; i++) ends[i] = GlyphWord(ref cursor, end);
                var instructions = GlyphWord(ref cursor, end);
                for (var at = 0; at < instructions; at += 1024) Visit(cursor + at, Math.Min(1024, instructions - at));
                cursor += instructions;
                for (var at = 0; at < pointCount;)
                {
                    var flag = GlyphByte(ref cursor, end);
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
                var crossingCapacity = checked(2 * pointCount);
                var nextCrossingStorage = 2 * ArrayStorage(crossingCapacity, Unsafe.SizeOf<Crossing>());
                Reserve(nextCrossingStorage);
                crossingStorage = nextCrossingStorage;
                ChargeValidation(2L * Unsafe.SizeOf<Crossing>() * crossingCapacity); checkpoint();
                crossings = new Crossing[crossingCapacity]; scratch = new Crossing[crossingCapacity];
                var quarter = WidthAt(capHeight / 4);
                var threeQuarter = WidthAt(3 * capHeight / 4);
                if (quarter <= 0 || threeQuarter <= 0) throw Unsupported(begin);
                var units = UInt16(Table(0x68656164).Begin + 18);
                var estimate = decimal.Round(1000m * (quarter + threeQuarter) / (2m * units), 0, MidpointRounding.AwayFromZero);
                if (estimate <= 0 || estimate > 1_000_000) throw Unsupported(begin);
                return checked((int)estimate);

                decimal WidthAt(decimal line)
                {
                    var count = 0; var first = 0;
                    foreach (var last in ends)
                    {
                        ChargeValidation(1);
                        // OpenType implied on-curve start and consecutive controls.
                        var firstOn = (flags[first] & 1) != 0; var lastOn = (flags[last] & 1) != 0;
                        var start = firstOn ? points[first] : lastOn ? points[last] : Midpoint(points[last], points[first]);
                        var current = start; var stop = firstOn || !lastOn ? last : last - 1;
                        var i = firstOn ? first + 1 : first;
                        while (i <= stop)
                        {
                            ChargeValidation(1); var point = points[i];
                            if ((flags[i] & 1) != 0) { Segment(current, point); current = point; i++; continue; }
                            var control = point; OutlinePoint target;
                            if (i == stop) { target = start; i++; }
                            else if ((flags[i + 1] & 1) != 0) { target = points[i + 1]; i += 2; }
                            else { target = Midpoint(control, points[i + 1]); i++; }
                            var previous = current;
                            for (var step = 1; step <= 256; step++)
                            {
                                ChargeValidation(1);
                                var opposite = 256 - step;
                                var a = opposite * opposite; var b = 2 * opposite * step; var c = step * step;
                                var next = new OutlinePoint(
                                    checked((a * current.X + b * control.X + c * target.X) / 65536m),
                                    checked((a * current.Y + b * control.Y + c * target.Y) / 65536m));
                                Segment(previous, next); previous = next;
                            }
                            current = target;
                        }
                        Segment(current, start); first = last + 1;
                    }
                    void Segment(OutlinePoint a, OutlinePoint b)
                    {
                        ChargeValidation(1);
                        if (!((a.Y <= line && b.Y > line) || (b.Y <= line && a.Y > line))) return;
                        // Each original quadratic has at most two crossings per
                        // line; the streamed dyadic approximation needs no tree.
                        if (count == crossings.Length) Limit("MaxDescriptorCrossings");
                        crossings[count++] = new Crossing(checked(a.X + (line - a.Y) * (b.X - a.X) / (b.Y - a.Y)), b.Y > a.Y ? 1 : -1);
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
                    if (winding != 0) throw Unsupported(begin);
                    return smallest == decimal.MaxValue ? 0 : smallest;
                }
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                ends = null; flags = null; points = null; crossings = null; scratch = null;
                ReleaseScratch(storage + crossingStorage, primary);
            }
        }
    private static OutlinePoint Midpoint(OutlinePoint a, OutlinePoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private int? symbolicWitnessScalar, symbolicWitnessGlyph;

    private int ClassifyRepertoire(int map)
    {
            ReadOnlySpan<ushort> latin = [0x0020, 0x0021, 0x0022, 0x0023, 0x0024, 0x0025, 0x0026, 0x0027, 0x0028, 0x0029, 0x002A, 0x002B, 0x002C, 0x002D, 0x002E, 0x002F, 0x0030, 0x0031, 0x0032, 0x0033, 0x0034, 0x0035, 0x0036, 0x0037, 0x0038, 0x0039, 0x003A, 0x003B, 0x003C, 0x003D, 0x003E, 0x003F, 0x0040, 0x0041, 0x0042, 0x0043, 0x0044, 0x0045, 0x0046, 0x0047, 0x0048, 0x0049, 0x004A, 0x004B, 0x004C, 0x004D, 0x004E, 0x004F, 0x0050, 0x0051, 0x0052, 0x0053, 0x0054, 0x0055, 0x0056, 0x0057, 0x0058, 0x0059, 0x005A, 0x005B, 0x005C, 0x005D, 0x005E, 0x005F, 0x0060, 0x0061, 0x0062, 0x0063, 0x0064, 0x0065, 0x0066, 0x0067, 0x0068, 0x0069, 0x006A, 0x006B, 0x006C, 0x006D, 0x006E, 0x006F, 0x0070, 0x0071, 0x0072, 0x0073, 0x0074, 0x0075, 0x0076, 0x0077, 0x0078, 0x0079, 0x007A, 0x007B, 0x007C, 0x007D, 0x007E, 0x00A0, 0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7, 0x00A8, 0x00A9, 0x00AA, 0x00AB, 0x00AC, 0x00AD, 0x00AE, 0x00AF, 0x00B0, 0x00B1, 0x00B2, 0x00B3, 0x00B4, 0x00B5, 0x00B6, 0x00B7, 0x00B8, 0x00B9, 0x00BA, 0x00BB, 0x00BC, 0x00BD, 0x00BE, 0x00BF, 0x00C0, 0x00C1, 0x00C2, 0x00C3, 0x00C4, 0x00C5, 0x00C6, 0x00C7, 0x00C8, 0x00C9, 0x00CA, 0x00CB, 0x00CC, 0x00CD, 0x00CE, 0x00CF, 0x00D0, 0x00D1, 0x00D2, 0x00D3, 0x00D4, 0x00D5, 0x00D6, 0x00D7, 0x00D8, 0x00D9, 0x00DA, 0x00DB, 0x00DC, 0x00DD, 0x00DE, 0x00DF, 0x00E0, 0x00E1, 0x00E2, 0x00E3, 0x00E4, 0x00E5, 0x00E6, 0x00E7, 0x00E8, 0x00E9, 0x00EA, 0x00EB, 0x00EC, 0x00ED, 0x00EE, 0x00EF, 0x00F0, 0x00F1, 0x00F2, 0x00F3, 0x00F4, 0x00F5, 0x00F6, 0x00F7, 0x00F8, 0x00F9, 0x00FA, 0x00FB, 0x00FC, 0x00FD, 0x00FE, 0x00FF, 0x0131, 0x0141, 0x0142, 0x0152, 0x0153, 0x0160, 0x0161, 0x0178, 0x017D, 0x017E, 0x0192, 0x02C6, 0x02C7, 0x02D8, 0x02D9, 0x02DA, 0x02DB, 0x02DC, 0x02DD, 0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E, 0x2020, 0x2021, 0x2022, 0x2026, 0x2030, 0x2039, 0x203A, 0x2044, 0x20AC, 0x2122, 0x2212, 0xFB01, 0xFB02];
        var format = UInt16(map); var count = format == 4 ? UInt16(map + 6) / 2 : (int)UInt32(map + 12);
        for (var i = 0; i < count; i++)
        {
            int first, last;
            if (format == 4)
            { first = UInt16(map + 16 + 2 * count + 2 * i); last = UInt16(map + 14 + 2 * i); }
            else { first = (int)UInt32(map + 16 + 12 * i); last = (int)UInt32(map + 20 + 12 * i); }
            for (var scalar = first; scalar <= last; scalar++)
            {
                ChargeValidation(1);
                var gid = UnicodeTrueTypeValidationResult.Lookup(data, map, scalar, ownerWork, checkpoint);
                if (gid == 0) continue;
                var low = 0; var high = latin.Length - 1; var found = false;
                while (low <= high)
                {
                    ChargeValidation(1); var mid = low + (high - low) / 2;
                    if (latin[mid] == scalar) { found = true; break; }
                    if (latin[mid] < scalar) low = mid + 1; else high = mid - 1;
                }
                if (!found)
                {
                    // Ascending cmap traversal supplies the lowest original
                    // non-Adobe-Latin witness required by Unicode Subset policy.
                    symbolicWitnessScalar = scalar; symbolicWitnessGlyph = gid;
                    return 4;
                }
            }
        }
        return 32;
    }
}
