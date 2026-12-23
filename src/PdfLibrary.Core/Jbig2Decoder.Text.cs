namespace PdfLibrary;

internal sealed partial class Jbig2Decoder
{
    private void TextSegment(Segment segment, DataReader reader, Bitmap bitmap)
    {
        var flags = reader.U16(); var huffman = (flags & 1) != 0; var refine = (flags & 2) != 0;
        var template = (flags >> 15) & 1;
        if (!refine && template != 0) throw budget.Malformed(reader.At);
        var huffmanFlags = huffman ? reader.U16() : 0;
        if ((huffmanFlags & 32768) != 0 || (!refine && (huffmanFlags & 32704) != 0)) throw budget.Malformed(reader.At);
        Span<int> adaptive = stackalloc int[4];
        if (refine && template == 0)
        {
            ReadAdaptive(reader, adaptive[..2], 1, true); ReadAdaptive(reader, adaptive[2..], 1, false);
        }
        var instances = reader.U32(); var imported = ImportedCount(segment);
        if (instances != 0 && imported == 0) throw budget.Malformed(reader.At);
        var symbols = Symbols(imported); CopyImported(segment, symbols);
        var statistics = Bytes(13 * 512); var length = SymbolCodeLength(imported);
        if (length > 30) throw budget.Limit("MaxImageCodecScratchBytes");
        var identifiers = Bytes(1 << length); var refinementContexts = Bytes(template == 0 ? 8192 : 1024);
        HuffmanTable? symbolCodes = null;
        Exception? primary = null;
        try
        {
            var supplied = 0;
            var firstTable = huffman ? SelectTable(segment, ref supplied, huffmanFlags & 3, 6, 7) : null;
            var deltaTable = huffman ? SelectTable(segment, ref supplied, (huffmanFlags >> 2) & 3, 8, 9, 10, true) : null;
            var stripTable = huffman ? SelectTable(segment, ref supplied, (huffmanFlags >> 4) & 3, 11, 12, 13) : null;
            var dwTable = huffman && refine ? SelectTable(segment, ref supplied, (huffmanFlags >> 6) & 3, 14, 15) : null;
            var dhTable = huffman && refine ? SelectTable(segment, ref supplied, (huffmanFlags >> 8) & 3, 14, 15) : null;
            var dxTable = huffman && refine ? SelectTable(segment, ref supplied, (huffmanFlags >> 10) & 3, 14, 15) : null;
            var dyTable = huffman && refine ? SelectTable(segment, ref supplied, (huffmanFlags >> 12) & 3, 14, 15) : null;
            var sizeTable = huffman && refine ? SelectTable(segment, ref supplied, (huffmanFlags & 16384) == 0 ? 0 : 3, 1) : null;
            FinishTableSelection(segment, supplied);
            var payload = reader.Take(reader.Remaining);
            var bits = huffman ? new BitReader(payload, budget) : null;
            var mq = huffman ? null : new Arithmetic(payload, budget);
            if (huffman) symbolCodes = SymbolCodes(bits!, imported);
            DecodeText(bitmap, symbols, imported, instances, flags, bits, mq, statistics, identifiers, length, symbolCodes,
                firstTable, deltaTable, stripTable, dwTable, dhTable, dxTable, dyTable, sizeTable,
                refinementContexts, adaptive, fixedIdentifiers: false);
            if (huffman) bits!.Finish(); else mq!.Finish();
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            try
            {
                if (symbolCodes is not null) ReleaseTable(symbolCodes);
                ReleaseSymbols(ref symbols); ReleaseBytes(ref statistics); ReleaseBytes(ref identifiers);
                ReleaseBytes(ref refinementContexts);
            }
            catch (Exception) when (primary is not null)
            { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
        }
    }

    private void DecodeText(Bitmap target, Bitmap?[] symbols, int available, uint instances, int flags,
        BitReader? bits, Arithmetic? mq, byte[] statistics, byte[] identifiers, int codeLength, HuffmanTable? symbolCodes,
        HuffmanTable? firstTable, HuffmanTable? deltaTable, HuffmanTable? stripTable,
        HuffmanTable? dwTable, HuffmanTable? dhTable, HuffmanTable? dxTable, HuffmanTable? dyTable, HuffmanTable? sizeTable,
        byte[] refinementContexts, ReadOnlySpan<int> adaptive, bool fixedIdentifiers)
    {
        var huffman = (flags & 1) != 0; var refine = (flags & 2) != 0;
        var logStrips = (flags >> 2) & 3; var strips = 1 << logStrips; var corner = (flags >> 4) & 3;
        var transposed = (flags & 64) != 0; var operation = (flags >> 7) & 3;
        var dsOffset = (flags >> 10) & 31; if (dsOffset >= 16) dsOffset -= 32;
        var template = (flags >> 15) & 1;
        if ((flags & 512) != 0) Fill(target, 1);
        var strip = -ReadInteger(huffman, bits, mq, statistics, IADT, stripTable) * strips;
        long first = 0; uint decoded = 0;
        while (decoded != instances)
        {
            budget.Work(); strip = AddNumber(strip, ReadInteger(huffman, bits, mq, statistics, IADT, stripTable) * strips);
            var firstInStrip = true; long current = 0;
            while (true)
            {
                if (firstInStrip)
                {
                    first = AddNumber(first, ReadInteger(huffman, bits, mq, statistics, IAFS, firstTable));
                    current = first; firstInStrip = false;
                }
                else
                {
                    var delta = huffman ? deltaTable!.Read(bits!, budget) : mq!.Integer(statistics, IADS * 512);
                    if (delta is null) break;
                    current = AddNumber(current, AddNumber(delta.Value, dsOffset));
                }
                if (decoded == instances) throw budget.Malformed();
                var t = strips == 1 ? 0 : huffman ? (long)bits!.Read(logStrips)
                    : mq!.Integer(statistics, IAIT * 512) ?? throw budget.Malformed();
                if (t < 0 || t >= strips) throw budget.Malformed();
                t = AddNumber(strip, t);
                var id = huffman
                    ? fixedIdentifiers ? (long)bits!.Read(Math.Max(codeLength, 1)) : symbolCodes!.Read(bits!, budget) ?? throw budget.Malformed()
                    : mq!.Identifier(identifiers, codeLength);
                if (id < 0 || id >= available || symbols[id] is not { } original) throw budget.Malformed();
                var ri = refine ? huffman ? (long)bits!.Read(1) : mq!.Integer(statistics, IARI * 512) ?? throw budget.Malformed() : 0;
                if (ri is not 0 and not 1) throw budget.Malformed();
                var symbol = original; var temporary = false;
                try
                {
                    if (ri != 0)
                    {
                        var dw = ReadInteger(huffman, bits, mq, statistics, IARDW, dwTable);
                        var dh = ReadInteger(huffman, bits, mq, statistics, IARDH, dhTable);
                        var dx = ReadInteger(huffman, bits, mq, statistics, IARDX, dxTable);
                        var dy = ReadInteger(huffman, bits, mq, statistics, IARDY, dyTable);
                        var width = Dimension(AddNumber(original.Width, dw)); var height = Dimension(AddNumber(original.Height, dh));
                        symbol = NewBitmap((uint)width, (uint)height); temporary = true;
                        DecodeRefined(symbol, original, SignedCoordinate(AddNumber(dw >> 1, dx)), SignedCoordinate(AddNumber(dh >> 1, dy)),
                            huffman, bits, mq, refinementContexts, template, adaptive, sizeTable);
                    }
                    var right = corner is 2 or 3; var bottom = corner is 0 or 2;
                    if ((!transposed && right) || (transposed && bottom))
                        current = AddNumber(current, (transposed ? symbol.Height : symbol.Width) - 1L);
                    var x = transposed ? t : current; var y = transposed ? current : t;
                    if (right) x = AddNumber(x, 1L - symbol.Width);
                    if (bottom) y = AddNumber(y, 1L - symbol.Height);
                    Compose(target, symbol, x, y, operation);
                    if ((!transposed && !right) || (transposed && !bottom))
                        current = AddNumber(current, (transposed ? symbol.Height : symbol.Width) - 1L);
                }
                finally { if (temporary) ReleaseBitmap(symbol); }
                decoded++;
            }
        }
    }

    private void DecodeRefined(Bitmap target, Bitmap reference, int dx, int dy, bool huffman,
        BitReader? bits, Arithmetic? mq, byte[] contexts, int template, ReadOnlySpan<int> adaptive, HuffmanTable? sizeTable)
    {
        if (huffman)
        {
            var size = sizeTable!.Read(bits!, budget) ?? throw budget.Malformed();
            if (size < 0 || size > int.MaxValue) throw budget.Malformed();
            var block = new Arithmetic(bits!.Take((int)size), budget);
            Refine(target, reference, dx, dy, block, contexts, template, false, adaptive); block.Finish();
        }
        else Refine(target, reference, dx, dy, mq!, contexts, template, false, adaptive);
    }

    private HuffmanTable? SymbolCodes(BitReader bits, int symbols)
    {
        Span<HuffmanLine> runCodes = stackalloc HuffmanLine[35];
        for (var i = 0; i < 35; i++) { budget.Record(); runCodes[i] = new HuffmanLine { Low = i, Length = (int)bits.Read(4), Range = 0 }; }
        if (symbols == 0) { bits.Align(); return null; }
        var runs = MakeHuffman(runCodes, false);
        ReserveArray(symbols, 48); var rows = new HuffmanLine[symbols];
        try
        {
            var index = 0;
            while (index < symbols)
            {
                budget.Record();
                var code = runs.Read(bits, budget) ?? throw budget.Malformed();
                var repeats = 1; int length;
                if (code <= 31) length = (int)code;
                else if (code == 32)
                {
                    if (index == 0) throw budget.Malformed(); length = rows[index - 1].Length; repeats = (int)bits.Read(2) + 3;
                }
                else { length = 0; repeats = code == 33 ? (int)bits.Read(3) + 3 : (int)bits.Read(7) + 11; }
                if (repeats > symbols - index) throw budget.Malformed();
                while (repeats-- != 0) { budget.Work(); rows[index] = new HuffmanLine { Low = index, Length = length, Range = 0 }; index++; }
            }
            bits.Align(); return MakeHuffman(rows, false);
        }
        finally { ReleaseTable(runs); rows = []; Release(32L + 48L * symbols); }
    }
}
