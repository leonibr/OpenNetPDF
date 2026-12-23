using System.Globalization;
using System.Text;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed partial class FontValidation
    {
        private void CffProgram(int count)
        {
            var (begin, bytes) = Table(count, 0x43464620); cffBegin = begin; cffEnd = checked(begin + bytes);
            Reserve(ArrayStorage(12, 8)); ChargeCff(12); cffSections = new CffType2Range[12];
            var cursor = begin;
            if (CffByte(ref cursor) != 1 || CffByte(ref cursor) != 0) throw CffUnsupported(begin);
            var header = CffByte(ref cursor); var offsetSize = CffByte(ref cursor);
            if (header < 4 || header > bytes || offsetSize is < 1 or > 4) throw CffBad(begin);
            CffSection(begin, header);
            cursor = begin + header;
            var names = CffIndex(ref cursor); var topIndex = CffIndex(ref cursor);
            var strings = CffIndex(ref cursor); var globals = CffIndex(ref cursor);
            if (names.Length != 1 || topIndex.Length != 1) throw CffUnsupported(begin);
            ValidateCffName(names[0], 127);
            for (var i = 0; i < names[0].Length; i++)
            { var value = data[names[0].Offset + i]; ChargeCff(1); if (value > 126 || value is 91 or 93 or 40 or 41 or 123 or 125 or 60 or 62 or 47 or 37) throw CffBad(names[0].Offset + i); }
            var top = CffDict(topIndex[0], false);
            if (top.TryGetValue(1206, out var type) && type[0] != 2) throw CffUnsupported(topIndex[0].Offset);
            if (top.TryGetValue(1207, out var matrix) && !matrix.AsSpan().SequenceEqual(new double[] { .001, 0, 0, .001, 0, 0 })) throw CffUnsupported(topIndex[0].Offset);
            foreach (var key in new[] { 0, 1, 2, 3, 4, 1200, 1222 })
                if (top.TryGetValue(key, out var sid) && (CffOffset(sid[0], begin) > 390 + strings.Length || sid[0] > 65535)) throw CffBad(begin);
            if (!top.TryGetValue(17, out var charstrings)) throw CffBad(begin);
            cursor = CffPosition(CffOffset(charstrings[0], begin));
            var glyphs = CffIndex(ref cursor);
            if (glyphs.Length != glyphCount) throw CffBad(cursor);
            var privateDict = new System.Collections.Generic.Dictionary<int, double[]>();
            var local = System.Array.Empty<CffType2Range>();
            if (top.TryGetValue(18, out var privateLocation))
            {
                var size = CffOffset(privateLocation[0], begin); var offset = CffOffset(privateLocation[1], begin);
                if ((long)offset + size > bytes) throw CffBad(begin);
                CffSection(begin + offset, size);
                privateDict = CffDict(new(begin + offset, size), true);
                if (privateDict.TryGetValue(19, out var subrs))
                {
                    var relative = CffOffset(subrs[0], begin + offset);
                    if ((long)offset + relative > bytes) throw CffBad(begin + offset);
                    cursor = begin + offset + relative; local = CffIndex(ref cursor);
                }
            }
            if (privateDict.TryGetValue(11, out var stem))
            {
                if (stem[0] <= 0 || stem[0] >= (double)decimal.MaxValue) throw CffUnsupported(begin);
                cffStem = (decimal)stem[0];
                if ((double)cffStem != stem[0] || decimal.Round(cffStem, 6) != cffStem) throw CffUnsupported(begin);
            }
            var charset = top.TryGetValue(15, out var charsetValue) ? CffOffset(charsetValue[0], begin) : 0;
            var sids = CffCharset(charset, strings);
            var encoding = top.TryGetValue(16, out var encodingValue) ? CffOffset(encodingValue[0], begin) : 0;
            CffEncoding(encoding, strings, sids);
            Reserve(ArrayStorage(256, 4)); ChargeCff(256); var standard = new int[256];
            for (var code = 0; code < 256; code++)
            {
                standard[code] = -1; var name = CffStandardData.StandardEncoding[code];
                if (name == ".notdef") continue;
                for (var gid = 0; gid < cffGlyphNames.Length; gid++)
                { ChargeCff(1); if (CffNameEquals(cffGlyphNames[gid], name)) { standard[code] = gid; break; } }
            }
            var type2Input = new CffType2Input {
                Program = data, ProgramLength = length, Glyphs = glyphs, LocalSubroutines = local,
                GlobalSubroutines = globals, HorizontalAdvances = cffAdvances, StandardEncodingGlyphs = standard,
                DefaultWidth = privateDict.TryGetValue(20, out var dw) ? dw[0] : 0,
                NominalWidth = privateDict.TryGetValue(21, out var nw) ? nw[0] : 0
            };
            CffType2Validator.ValidateAll(type2Input, new CffType2Budget {
                Charge = ChargeCff, Reserve = Reserve,
                Release = amount => { ExternalStorage?.Invoke(-amount); Storage -= amount; owner.liveStorage -= amount; owner.importOperation?.ChangeStorage(-amount); },
                Boundary = () => { importBoundary?.Invoke(); CheckBoundary(token, started, owner.options.Deadline, operation); },
                Operation = operation, MaxStepsPerGlyph = limits.MaxCffStepsPerGlyph, CancellationToken = token
            });
            CffInkConsumer?.Invoke(type2Input);
        }

        private System.Collections.Generic.Dictionary<int, double[]> CffDict(CffType2Range range, bool isPrivate)
        {
            Reserve(4096); var result = new System.Collections.Generic.Dictionary<int, double[]>();
            Span<double> stack = stackalloc double[48]; var used = 0; var cursor = range.Offset;
            var end = checked(range.Offset + range.Length);
            if (range.Offset < cffBegin || end > cffEnd) throw CffBad(range.Offset);
            while (cursor < end)
            {
                var at = cursor; var value = CffByte(ref cursor);
                if (value is 28 or 29 or 30 or >= 32)
                {
                    if (used == 48) throw CffBad(at);
                    double number;
                    if (value >= 32 && value <= 246) number = value - 139;
                    else if (value >= 247 && value <= 250) number = (value - 247) * 256 + CffByte(ref cursor) + 108;
                    else if (value >= 251 && value <= 254) number = -(value - 251) * 256 - CffByte(ref cursor) - 108;
                    else if (value == 28) number = unchecked((short)CffU16(ref cursor));
                    else if (value == 29)
                    { uint bits = 0; for (var b = 0; b < 4; b++) bits = (bits << 8) | (uint)CffByte(ref cursor); number = unchecked((int)bits); }
                    else if (value == 30) number = CffReal(ref cursor, end);
                    else throw CffBad(at);
                    if (cursor > end || !double.IsFinite(number)) throw CffBad(at);
                    stack[used++] = number; continue;
                }
                var key = value == 12 ? 1200 + CffByte(ref cursor) : value;
                if (cursor > end || result.ContainsKey(key)) throw CffBad(at);
                var arity = CffDictArity(key, isPrivate, at);
                if (arity >= 0 && used != arity || arity == -2 && (used > 14 || (used & 1) != 0) || arity == -3 && used > 12) throw CffBad(at);
                if (key is 15 or 16 or 17 or 19 or 13 or 1217 || key is 0 or 1 or 2 or 3 or 4 or 1200 or 1222)
                    for (var i = 0; i < used; i++) CffOffset(stack[i], at);
                if (key == 1219 && (stack[0] < int.MinValue || stack[0] > int.MaxValue || stack[0] != Math.Truncate(stack[0]))) throw CffBad(at);
                if (key == 13 && stack[0] > 16777215) throw CffBad(at);
                if (key == 1206 && stack[0] != Math.Truncate(stack[0])) throw CffBad(at);
                if (key == 14) for (var i = 0; i < used; i++) CffOffset(stack[i], at);
                if (key == 18) { CffOffset(stack[0], at); CffOffset(stack[1], at); }
                if (key is 1201 or 1214 && stack[0] is not (0 or 1)) throw CffBad(at);
                if (key == 1205 && stack[0] != 0) throw CffUnsupported(at);
                if (key == 1217 && stack[0] is not (0 or 1)) throw CffUnsupported(at);
                if (key == 5)
                {
                    if (stack[0] > stack[2] || stack[1] > stack[3]) throw CffBad(at);
                    for (var i = 0; i < 4; i++) if (Math.Abs(stack[i]) > 1000000) throw CffUnsupported(at);
                }
                if (key is 7 or 9 && used > 10) throw CffBad(at);
                if (key is 10 or 11 or 1209 or 1218 && stack[0] <= 0) throw CffBad(at);
                if (key is 1210 or 1211 && stack[0] < 0) throw CffBad(at);
                if (key is 6 or 7 or 8 or 9 or 1212 or 1213)
                {
                    double total = 0; double previous = double.NegativeInfinity;
                    for (var i = 0; i < used; i++)
                    {
                        ChargeCff(1); total += stack[i];
                        if (!double.IsFinite(total)) throw CffBad(at);
                        if (Math.Abs(total) > 1000000) throw CffUnsupported(at);
                        if (total < previous || (key is 1212 or 1213 && total <= 0)) throw CffBad(at);
                        previous = total;
                    }
                }
                Reserve(ArrayStorage(used, 8) + 128); ChargeCff(used);
                result.Add(key, stack[..used].ToArray()); used = 0;
            }
            if (used != 0) throw CffBad(cursor);
            return result;
        }

        private int CffDictArity(int key, bool isPrivate, int at)
        {
            if (key is 23 or 1227 or 1228 or 1229 or 1220 or 1221 or 1223 or 1230 or 1231 or 1232 or 1233 or 1234 or 1235 or 1236 or 1237 or 1238 or 1224 or 1225 or 1226) throw CffUnsupported(at);
            if (isPrivate)
                return key switch {
                    6 or 7 or 8 or 9 => -2, 1212 or 1213 => -3,
                    10 or 11 or 19 or 20 or 21 or 1209 or 1210 or 1211 or 1214 or 1217 or 1218 or 1219 => 1,
                    _ => throw CffBad(at) };
            return key switch {
                0 or 1 or 2 or 3 or 4 or 13 or 15 or 16 or 17 or 1200 or 1201 or 1202 or 1203 or 1204 or 1205 or 1206 or 1208 or 1222 => 1,
                5 => 4, 18 => 2, 1207 => 6, 14 => -1, _ => throw CffBad(at) };
        }

        private double CffReal(ref int cursor, int end)
        {
            Span<char> text = stackalloc char[64]; var used = 0;
            while (cursor < end)
            {
                var pair = CffByte(ref cursor);
                for (var half = 0; half < 2; half++)
                {
                    var nibble = half == 0 ? pair >> 4 : pair & 15;
                    if (nibble == 15)
                    {
                        if (half == 0 && (pair & 15) != 15) throw CffBad(cursor - 1);
                        if (!double.TryParse(text[..used], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value)) throw CffBad(cursor - 1);
                        return value;
                    }
                    if (nibble == 13) throw CffBad(cursor - 1);
                    if (used > 61) throw CffUnsupported(cursor - 1);
                    if (nibble < 10) text[used++] = (char)('0' + nibble);
                    else if (nibble == 10) text[used++] = '.';
                    else if (nibble is 11 or 12) { text[used++] = 'E'; if (nibble == 12) text[used++] = '-'; }
                    else text[used++] = '-';
                }
            }
            throw CffBad(cursor);
        }

        private byte[] CffSid(CffType2Range[] strings, int sid)
        {
            if (sid < 0 || sid > 65535 || sid > 390 + strings.Length) throw CffBad(cffBegin);
            if (sid < 391)
            {
                var name = CffStandardData.cffStandardStrings[sid];
                if (name.Length > limits.MaxCffGlyphNameBytes) throw CffLimit("MaxCffGlyphNameBytes");
                Reserve(ArrayStorage(name.Length)); ChargeCff(name.Length); return Encoding.ASCII.GetBytes(name);
            }
            var range = strings[sid - 391]; ValidateCffName(range, limits.MaxCffGlyphNameBytes);
            Reserve(ArrayStorage(range.Length)); ChargeCff(range.Length); return data.AsSpan(range.Offset, range.Length).ToArray();
        }

        private void ValidateCffName(CffType2Range range, int cap)
        {
            if (range.Length == 0) throw CffBad(range.Offset);
            if (range.Length > cap) throw CffLimit("MaxCffGlyphNameBytes");
            for (var i = 0; i < range.Length; i++) { Visit(range.Offset + i, 1); if (data[range.Offset + i] <= 32 || data[range.Offset + i] == 127) throw CffBad(range.Offset + i); }
        }

        private int[] CffCharset(int charset, CffType2Range[] strings)
        {
            Reserve(ArrayStorage(glyphCount, 4) + ArrayStorage(glyphCount, 8) + 256);
            ChargeCff(2L * glyphCount); var sids = new int[glyphCount]; cffGlyphNames = new byte[glyphCount][];
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (charset <= 2)
            {
                var predefined = charset == 0 ? CffStandardData.cffISOAdobeStrings : charset == 1 ? CffStandardData.cffIExpertStrings : CffStandardData.cffExpertSubsetStrings;
                if (glyphCount > predefined.Length) throw CffBad(cffBegin);
                for (var gid = 0; gid < glyphCount; gid++)
                { ChargeCff(391); sids[gid] = System.Array.IndexOf(CffStandardData.cffStandardStrings, predefined[gid]); }
            }
            else
            {
                var cursor = CffPosition(charset); var format = CffByte(ref cursor); var gid = 1;
                if (format > 2) throw CffBad(cursor - 1);
                while (gid < glyphCount)
                {
                    var sid = CffU16(ref cursor); var left = format == 0 ? 0 : format == 1 ? CffByte(ref cursor) : CffU16(ref cursor);
                    if (left >= glyphCount - gid || sid + left > 65535) throw CffBad(cursor);
                    for (var i = 0; i <= left; i++) { ChargeCff(1); sids[gid++] = sid + i; }
                }
                CffSection(CffPosition(charset), cursor - CffPosition(charset));
            }
            for (var gid = 0; gid < glyphCount; gid++)
            {
                var name = CffSid(strings, sids[gid]); Reserve(128 + 2L * name.Length); ChargeCff(name.Length);
                if (!names.Add(Encoding.Latin1.GetString(name))) throw CffBad(cffBegin);
                cffGlyphNames[gid] = name;
            }
            return sids;
        }

        private int CffPosition(int relative)
        {
            if (relative < 0 || relative > cffEnd - cffBegin) throw CffBad(cffBegin);
            return cffBegin + relative;
        }

        private bool CffNameEquals(byte[] bytes, string name)
        {
            if (bytes.Length != name.Length) { ChargeCff(1); return false; }
            for (var i = 0; i < bytes.Length; i++) { ChargeCff(1); if (bytes[i] != name[i]) return false; }
            return true;
        }

        private void CffEncoding(int encoding, CffType2Range[] strings, int[] sids)
        {
            if (encoding <= 1) return;
            var cursor = CffPosition(encoding); var format = CffByte(ref cursor); var supplements = (format & 128) != 0; format &= 127;
            if (format > 1) throw CffBad(cursor - 1);
            Span<bool> codes = stackalloc bool[256]; codes.Clear(); var gid = 1; var count = CffByte(ref cursor);
            for (var i = 0; i < count; i++)
            {
                var first = CffByte(ref cursor); var left = format == 0 ? 0 : CffByte(ref cursor);
                if (first + left > 255 || gid + left >= glyphCount) throw CffBad(cursor);
                for (var code = first; code <= first + left; code++)
                { ChargeCff(1); if (codes[code]) throw CffBad(cursor); codes[code] = true; gid++; }
            }
            if (!supplements) { CffSection(CffPosition(encoding), cursor - CffPosition(encoding)); return; }
            var extra = CffByte(ref cursor);
            for (var i = 0; i < extra; i++)
            {
                var code = CffByte(ref cursor); var sid = CffU16(ref cursor);
                if (codes[code]) throw CffBad(cursor); codes[code] = true;
                CffSid(strings, sid); var found = false;
                for (var g = 1; g < sids.Length; g++) { ChargeCff(1); found |= sids[g] == sid; }
                if (!found) throw CffBad(cursor);
            }
            CffSection(CffPosition(encoding), cursor - CffPosition(encoding));
        }

        internal FontMetrics CffMetrics()
        {
            var head = Table(tableCount, 0x68656164).Begin; var os2 = Table(tableCount, 0x4f532f32).Begin; var post = Table(tableCount, 0x706f7374).Begin;
            var ascent = unchecked((short)UInt16(os2 + 68)); var descent = unchecked((short)UInt16(os2 + 70)); var cap = unchecked((short)UInt16(os2 + 88));
            if (ascent <= 0 || descent > 0 || cap <= 0) throw CffUnsupported(os2);
            var angle = unchecked((int)UInt32(post + 4)) / 65536m;
            if (decimal.Round(angle, 6) != angle) throw CffUnsupported(post + 4);
            if ((angle != 0) != ((UInt16(os2 + 62) & 1) != 0) || (angle != 0) != ((UInt16(head + 44) & 2) != 0)) throw CffBad(os2 + 62);
            Reserve(ArrayStorage(95, 16) + ArrayStorage(95, 8));
            ChargeCff(190); var widths = new decimal[95]; var names = new byte[95][];
            for (var i = 0; i < 95; i++) { ChargeCff(1); widths[i] = cffAdvances[cffMapped[i]]; names[i] = cffGlyphNames[cffMapped[i]]; }
            var flags = (cffSymbolic ? 4 : 32) | (UInt32(post + 12) != 0 ? 1 : 0) | (angle != 0 ? 64 : 0);
            return new(PostScriptName(), cffMapped, widths, flags,
                unchecked((short)UInt16(head + 36)), unchecked((short)UInt16(head + 38)), unchecked((short)UInt16(head + 40)), unchecked((short)UInt16(head + 42)),
                ascent, descent, cap, angle, cffStem) { CffNames = names };
        }
    }
}
