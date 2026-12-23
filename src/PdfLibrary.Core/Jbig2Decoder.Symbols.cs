namespace PdfLibrary;

internal sealed partial class Jbig2Decoder
{
    private const int IADH = 0, IADW = 1, IAEX = 2, IAAI = 3, IADT = 4, IAFS = 5,
        IADS = 6, IAIT = 7, IARI = 8, IARDW = 9, IARDH = 10, IARDX = 11, IARDY = 12;

    private void SymbolDictionary(Segment segment, DataReader reader)
    {
        var flags = reader.U16(); var huffman = (flags & 1) != 0; var aggregate = (flags & 2) != 0;
        var template = (flags >> 10) & 3; var refinementTemplate = (flags >> 12) & 1;
        if ((flags & 0xE000) != 0 || (!huffman && (flags & 252) != 0)
            || (huffman && template != 0) || (!aggregate && (flags & 0x1080) != 0)
            || (huffman && !aggregate && (flags & 768) != 0)) throw budget.Malformed(reader.At);
        segment.DictionaryFlags = flags; segment.Adaptive = Ints(12);
        if (!huffman) ReadAdaptive(reader, segment.Adaptive.AsSpan(0, 8), template == 0 ? 4 : 1, true);
        if (aggregate && refinementTemplate == 0)
        {
            ReadAdaptive(reader, segment.Adaptive.AsSpan(8, 2), 1, true);
            ReadAdaptive(reader, segment.Adaptive.AsSpan(10, 2), 1, false);
        }
        var exports = reader.U32(); var newCount = reader.U32(); var inputCount = ImportedCount(segment);
        var maximum = checked(inputCount + (long)newCount);
        if (maximum > budget.Limits.MaxJbig2Symbols || exports > budget.Limits.MaxJbig2Symbols)
            throw budget.Limit("MaxJbig2Symbols");
        if (exports > maximum) throw budget.Malformed(reader.At);
        var all = Symbols((int)maximum); CopyImported(segment, all);
        var widths = Ints((int)newCount); var statistics = Bytes(13 * 512);
        var codeLength = SymbolCodeLength((int)maximum);
        if (codeLength > 30) throw budget.Limit("MaxImageCodecScratchBytes");
        var identifiers = Bytes(1 << codeLength);
        byte[] genericContexts = [], refinementContexts = [];
        Exception? primary = null;
        try
        {
            if (!huffman) genericContexts = Bytes(1 << (template == 0 ? 16 : template == 1 ? 13 : 10));
            if (aggregate) refinementContexts = Bytes(refinementTemplate == 0 ? 8192 : 1024);
            if ((flags & 256) != 0) RestoreContexts(segment, genericContexts, refinementContexts);
            var supplied = 0;
            var heightTable = huffman ? SelectTable(segment, ref supplied, (flags >> 2) & 3, 4, 5) : null;
            var widthTable = huffman ? SelectTable(segment, ref supplied, (flags >> 4) & 3, 2, 3, oob: true) : null;
            var sizeTable = huffman ? SelectTable(segment, ref supplied, (flags & 64) == 0 ? 0 : 3, 1) : null;
            var aggregationTable = huffman && aggregate ? SelectTable(segment, ref supplied, (flags & 128) == 0 ? 0 : 3, 1) : null;
            FinishTableSelection(segment, supplied);
            var payload = reader.Take(reader.Remaining);
            var bits = huffman ? new BitReader(payload, budget) : null;
            var mq = huffman ? null : new Arithmetic(payload, budget);
            var decoded = 0; long height = 0;
            while (decoded < newCount)
            {
                budget.Work(); var first = decoded;
                height = AddNumber(height, ReadInteger(huffman, bits, mq, statistics, IADH, heightTable));
                var checkedHeight = Dimension(height); long width = 0; long totalWidth = 0;
                while (true)
                {
                    var delta = huffman ? widthTable!.Read(bits!, budget) : mq!.Integer(statistics, IADW * 512);
                    if (delta is null) break;
                    if (decoded >= newCount) throw budget.Malformed();
                    width = AddNumber(width, delta.Value); var checkedWidth = Dimension(width);
                    if (huffman && !aggregate) { totalWidth = AddNumber(totalWidth, width); Dimension(totalWidth); }
                    widths[decoded] = checkedWidth;
                    if (!huffman || aggregate)
                    {
                        var symbol = NewBitmap((uint)checkedWidth, (uint)checkedHeight);
                        all[inputCount + decoded] = symbol;
                        if (!aggregate) Generic(symbol, mq!, genericContexts, template, false, segment.Adaptive.AsSpan(0, 8), null);
                        else
                        {
                            var instances = ReadInteger(huffman, bits, mq, statistics, IAAI, aggregationTable);
                            if (instances <= 0 || instances > uint.MaxValue) throw budget.Malformed();
                            if (instances == 1)
                            {
                                var id = huffman ? (int)bits!.Read(Math.Max(codeLength, 1)) : mq!.Identifier(identifiers, codeLength);
                                if ((uint)id >= (uint)(inputCount + decoded) || all[id] is null) throw budget.Malformed();
                                var dx = ReadInteger(huffman, bits, mq, statistics, IARDX, huffman ? Standard(15) : null);
                                var dy = ReadInteger(huffman, bits, mq, statistics, IARDY, huffman ? Standard(15) : null);
                                DecodeRefined(symbol, all[id]!, SignedCoordinate(dx), SignedCoordinate(dy),
                                    huffman, bits, mq, refinementContexts, refinementTemplate, segment.Adaptive.AsSpan(8, 4), huffman ? Standard(1) : null);
                            }
                            else
                            {
                                var textFlags = 2 | 16 | (refinementTemplate << 15) | (huffman ? 1 : 0);
                                DecodeText(symbol, all, inputCount + decoded, (uint)instances, textFlags,
                                    bits, mq, statistics, identifiers, codeLength, null,
                                    huffman ? Standard(6) : null, huffman ? Standard(8) : null, huffman ? Standard(11) : null,
                                    huffman ? Standard(15) : null, huffman ? Standard(15) : null,
                                    huffman ? Standard(15) : null, huffman ? Standard(15) : null, huffman ? Standard(1) : null,
                                    refinementContexts, segment.Adaptive.AsSpan(8, 4), fixedIdentifiers: true);
                            }
                        }
                    }
                    decoded++;
                }
                if (decoded == first) throw budget.Malformed();
                if (huffman && !aggregate)
                {
                    var size = sizeTable!.Read(bits!, budget) ?? throw budget.Malformed();
                    if (size < 0 || size > int.MaxValue) throw budget.Malformed();
                    var collective = NewBitmap((uint)totalWidth, (uint)checkedHeight);
                    try
                    {
                        if (size == 0)
                        {
                            var stride = ((int)totalWidth + 7) / 8;
                            var rawLength = checked((long)stride * checkedHeight);
                            if (rawLength > int.MaxValue) throw budget.Limit("MaxImageCodecScratchBytes");
                            var raw = bits!.Take((int)rawLength);
                            for (var y = 0; y < collective.Height; y++)
                                for (var x = 0; x < collective.Width; x++)
                                { budget.Work(); collective.Set(x, y, (raw.Span[y * stride + x / 8] >> (7 - (x & 7))) & 1); }
                        }
                        else
                        {
                            var raw = bits!.Take((int)size);
                            if (Mmr(collective, raw, false) != raw.Length) throw budget.Malformed();
                        }
                        var offsetX = 0;
                        for (var i = first; i < decoded; i++)
                        { budget.Work(); all[inputCount + i] = View(collective, offsetX, 0, widths[i], checkedHeight); offsetX += widths[i]; }
                    }
                    finally { ReleaseBitmap(collective); }
                }
            }
            segment.Symbols = Symbols((int)exports);
            var position = 0; var outAt = 0; var flag = false;
            while (position < maximum)
            {
                var run = ReadInteger(huffman, bits, mq, statistics, IAEX, huffman ? Standard(1) : null);
                // Zero-length export runs are explicitly permitted by 6.5.10.
                // Every iteration decodes fresh entropy decisions and changes the
                // export sense; no retry at an unchanged parser/coder state occurs.
                if (run < 0 || run > maximum - position) throw budget.Malformed();
                for (var i = 0; i < run; i++)
                {
                    budget.Work();
                    if (flag)
                    {
                        if (outAt == segment.Symbols.Length || all[position] is null) throw budget.Malformed();
                        segment.Symbols[outAt++] = all[position]; all[position]!.Handles++;
                    }
                    position++;
                }
                flag = !flag;
            }
            if (outAt != exports) throw budget.Malformed();
            if (huffman) bits!.Finish(); else mq!.Finish();
            if ((flags & 512) != 0)
            {
                segment.GenericContexts = genericContexts; genericContexts = [];
                segment.RefinementContexts = refinementContexts; refinementContexts = [];
            }
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            try
            {
                ReleaseSymbols(ref all);
                var widthBytes = 32L + 4L * widths.Length; widths = []; Release(widthBytes);
                ReleaseBytes(ref statistics); ReleaseBytes(ref identifiers);
                if (genericContexts.Length != 0) ReleaseBytes(ref genericContexts);
                if (refinementContexts.Length != 0) ReleaseBytes(ref refinementContexts);
            }
            catch (Exception) when (primary is not null)
            { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
        }
    }

    private int ImportedCount(Segment segment)
    {
        long total = 0;
        foreach (var index in segment.References)
        { budget.Work(); if (segments[index]!.Type == 0) total += segments[index]!.Symbols.Length; }
        if (total > budget.Limits.MaxJbig2Symbols) throw budget.Limit("MaxJbig2Symbols");
        return (int)total;
    }
    private void CopyImported(Segment segment, Bitmap?[] symbols)
    {
        var at = 0;
        foreach (var index in segment.References)
        {
            budget.Work(); var dictionary = segments[index]!;
            if (dictionary.Type != 0) continue;
            foreach (var symbol in dictionary.Symbols)
            { budget.Work(); if (symbol is null) throw budget.Malformed(); symbols[at++] = symbol; symbol.Handles++; }
        }
    }
    private void ReleaseSymbols(ref Bitmap?[] symbols)
    {
        for (var i = 0; i < symbols.Length; i++)
        {
            budget.Work(2);
            if (symbols[i] is { } bitmap) { symbols[i] = null; ReleaseBitmap(bitmap); }
        }
        var count = symbols.Length; symbols = []; symbolSlots -= count; Release(32L + 8L * count);
    }
    private void RestoreContexts(Segment segment, byte[] generic, byte[] refinement)
    {
        Segment? last = null;
        foreach (var index in segment.References) { budget.Work(); if (segments[index]!.Type == 0) last = segments[index]; }
        if (last is null || (last.DictionaryFlags & 512) == 0 || (last.DictionaryFlags & 0x1C03) != (segment.DictionaryFlags & 0x1C03)
            || generic.Length != last.GenericContexts.Length || refinement.Length != last.RefinementContexts.Length)
            throw budget.Malformed(segment.Origin);
        for (var i = 0; i < 12; i++) { budget.Work(); if (last.Adaptive[i] != segment.Adaptive[i]) throw budget.Malformed(segment.Origin); }
        for (var i = 0; i < generic.Length; i++) { budget.Work(); generic[i] = last.GenericContexts[i]; }
        for (var i = 0; i < refinement.Length; i++) { budget.Work(); refinement[i] = last.RefinementContexts[i]; }
    }
    private HuffmanTable SelectTable(Segment segment, ref int supplied, int selection,
        int first, int second = 0, int third = 0, bool oob = false)
    {
        HuffmanTable result;
        if (selection == 3)
        {
            while (supplied < segment.References.Length && segments[segment.References[supplied]]!.Type != 53) { budget.Work(); supplied++; }
            if (supplied == segment.References.Length) throw budget.Malformed(segment.Origin);
            result = segments[segment.References[supplied++]]!.Table ?? throw budget.Malformed(segment.Origin);
        }
        else
        {
            var number = selection switch { 0 => first, 1 => second, 2 => third, _ => 0 };
            if (number == 0) throw budget.Malformed(segment.Origin);
            result = Standard(number);
        }
        if (result.HasOob != oob) throw budget.Malformed(segment.Origin);
        return result;
    }
    private void FinishTableSelection(Segment segment, int supplied)
    {
        for (; supplied < segment.References.Length; supplied++)
        { budget.Work(); if (segments[segment.References[supplied]]!.Type == 53) throw budget.Malformed(segment.Origin); }
    }
    private long ReadInteger(bool huffman, BitReader? bits, Arithmetic? mq, byte[] statistics, int label, HuffmanTable? table)
        => (huffman ? table!.Read(bits!, budget) : mq!.Integer(statistics, label * 512)) ?? throw budget.Malformed();
    private int Dimension(long value)
    { if (value < 0 || value > uint.MaxValue) throw budget.Malformed(); if (value > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension"); return (int)value; }
    private int SignedCoordinate(long value)
    { if (value is < int.MinValue or > int.MaxValue) throw budget.Malformed(); return (int)value; }
    private long AddNumber(long a, long b)
    { try { return checked(a + b); } catch (OverflowException) { throw budget.Malformed(); } }
}
