namespace OpenNetPdf;

internal sealed partial class JpegDecoder
{
    private void HuffmanTables(int end, int origin)
    {
        if (at == end) throw budget.Malformed(origin);
        Span<int> counts = stackalloc int[16];
        while (at < end)
        {
            budget.Record();
            var descriptor = Byte(); var kind = descriptor >> 4; var id = descriptor & 15;
            if (kind > 1 || id > 3 || end - at < 16) throw budget.Malformed(origin);
            var remaining = 1; var count = 0;
            for (var i = 0; i < 16; i++)
            {
                counts[i] = Byte(); count += counts[i];
                remaining = 2 * remaining - counts[i];
                // A complete tree would include the forbidden all-one padding code.
                if (remaining <= 0) throw budget.Malformed(origin);
            }
            if (count == 0 || count > 256 || count > end - at) throw budget.Malformed(origin);
            var slot = kind * 4 + id;
            var table = tables[slot];
            if (table is null)
            {
                budget.Work(64);
                table = new Huffman(); tables[slot] = table;
                table.Min = Ints(17); table.Max = Ints(17); table.Start = Ints(17); table.Values = Bytes(256);
            }
            var code = 0; var offset = 0;
            for (var bits = 1; bits <= 16; bits++)
            {
                budget.Work(4);
                table.Min[bits] = code;
                table.Max[bits] = counts[bits - 1] == 0 ? -1 : code + counts[bits - 1] - 1;
                table.Start[bits] = offset;
                offset += counts[bits - 1]; code = (code + counts[bits - 1]) << 1;
            }
            for (var i = 0; i < count; i++)
            {
                var value = Byte();
                // Zero-size AC EOB runs 1..14 are legal progressive symbols. Whether
                // one is allowed in the current scan is checked when it is decoded.
                if (kind == 0 ? value > 11 : (value & 15) > 10) throw budget.Malformed(origin);
                table.Values[i] = (byte)value;
            }
            // Keep the scalar path for small streams and tight scratch budgets.
            if (input.Length >= 4096 && budget.Limits.MaxImageCodecScratchBytes >= 65536) BuildPrefixes(table);
        }
    }

    private void BuildPrefixes(Huffman table)
    {
        // Tables can be redefined between progressive scans. Clear unused
        // prefixes too, so a miss always takes the canonical decoder.
        if (table.Prefix.Length == 0) table.Prefix = Ints(256);
        else { budget.Work(256); table.Prefix.AsSpan().Clear(); }
        budget.Work(32);
        for (int bits = 1; bits <= 8; bits++)
        {
            int length = 1 << (8 - bits);
            for (int code = table.Min[bits]; code <= table.Max[bits]; code++)
            {
                budget.Work(length + 5);
                int value = table.Values[table.Start[bits] + code - table.Min[bits]];
                table.Prefix.AsSpan(code * length, length).Fill((bits << 8) | value);
            }
        }
    }

    private int HuffmanValue(Huffman table)
    {
        if (table.Prefix.Length != 0)
        {
            budget.Work(5);
            if (entropyBits == 0) LoadEntropyByte();
            int missing = 8 - entropyBits;
            int prefix = (entropyByte << missing) & 255;
            // Peek only. Never consume a marker, padding or a stuffed FF.
            bool peek = missing != 0 && at < input.Length && input.Span[at] != 255;
            if (peek) prefix |= input.Span[at] >> entropyBits;
            int entry = table.Prefix[prefix];
            int bits = entry >> 8;
            if (bits != 0 && (bits <= entropyBits || peek))
            {
                if (bits > entropyBits)
                {
                    bits -= entropyBits;
                    LoadEntropyByte();
                }
                entropyBits -= bits;
                return entry & 255;
            }
        }
        var code = 0;
        for (var bits = 1; bits <= 16; bits++)
        {
            budget.Work(3);
            code = (code << 1) | Bit();
            if (code >= table.Min[bits] && code <= table.Max[bits])
                return table.Values[table.Start[bits] + code - table.Min[bits]];
        }
        throw budget.Malformed(at);
    }

    private void LoadEntropyByte()
    {
        entropyByte = Byte();
        if (entropyByte == 255 && Byte() != 0) throw budget.Malformed(at - 2);
        entropyBits = 8;
    }

    private int Bit()
    {
        budget.Work(1);
        if (entropyBits == 0) LoadEntropyByte();
        entropyBits--;
        return (entropyByte >> entropyBits) & 1;
    }

    private int Bits(int count)
    {
        var result = 0;
        if (count == 0) return 0;
        budget.Work(count);
        while (count > 0)
        {
            if (entropyBits == 0) LoadEntropyByte();
            int take = Math.Min(count, entropyBits);
            entropyBits -= take;
            result = (result << take) | ((entropyByte >> entropyBits) & ((1 << take) - 1));
            count -= take;
        }
        return result;
    }

    private int SignedBits(int count)
    {
        if (count == 0) return 0;
        var value = Bits(count);
        return value < 1 << (count - 1) ? value - ((1 << count) - 1) : value;
    }

    private void Padding()
    {
        budget.Work(1);
        if (entropyBits != 0 && (entropyByte & ((1 << entropyBits) - 1)) != (1 << entropyBits) - 1)
            throw budget.Malformed(at - 1);
        entropyBits = 0;
    }

    private void BeforeMcu()
    {
        budget.Check();
        if (restartInterval == 0 || intervalMcus != restartInterval) return;
        if (eobRun != 0) throw budget.Malformed(at);
        Padding();
        var origin = at;
        if (Marker() != 208 + restartNumber) throw budget.Malformed(origin);
        restartNumber = (restartNumber + 1) & 7; intervalMcus = 0;
        for (var i = 0; i < scanCount; i++) { budget.Work(1); components[scanComponents[i]]!.Predictor = 0; }
    }

    private void AfterMcu()
    {
        budget.Work(1); intervalMcus++; scanMcu++;
    }

    private void FinishEntropy()
    {
        if (scanMcu != totalScanMcus || eobRun != 0) throw budget.Malformed(at);
        Padding();
        // No scan for a convenient marker. The next unread byte must begin the
        // next syntactic marker; extra entropy bytes and extra restarts are errors.
        if (at >= input.Length || input.Span[at] != 255) throw budget.Malformed(at);
    }

    private void DecodeRetainedScan()
    {
        if (scanCount == 1)
        {
            var c = components[scanComponents[0]]!;
            for (var y = 0; y < c.BlockRows; y++)
                for (var x = 0; x < c.BlockColumns; x++)
                {
                    BeforeMcu();
                    var offset = checked((y * c.PaddedColumns + x) * 64);
                    DecodeBlock(c, c.Coefficients.AsSpan(offset, 64), 0);
                    AfterMcu();
                }
        }
        else
        {
            for (var my = 0; my < mcuRows; my++)
                for (var mx = 0; mx < mcuColumns; mx++)
                {
                    BeforeMcu();
                    for (var i = 0; i < scanCount; i++)
                    {
                        var c = components[scanComponents[i]]!;
                        for (var vy = 0; vy < c.V; vy++)
                            for (var hx = 0; hx < c.H; hx++)
                            {
                                var offset = checked(((my * c.V + vy) * c.PaddedColumns + mx * c.H + hx) * 64);
                                DecodeBlock(c, c.Coefficients.AsSpan(offset, 64), i);
                            }
                    }
                    AfterMcu();
                }
        }
    }

    private void DecodeStreamingStrip(int strip)
    {
        Span<int> block = stackalloc int[64];
        if (scanCount == 1)
        {
            var c = components[scanComponents[0]]!;
            for (var vy = 0; vy < c.V && strip * c.V + vy < c.BlockRows; vy++)
                for (var x = 0; x < c.BlockColumns; x++)
                {
                    BeforeMcu();
                    DecodeStreamingBlock(c, block, 0, x, vy);
                    AfterMcu();
                }
        }
        else
        {
            for (var mx = 0; mx < mcuColumns; mx++)
            {
                BeforeMcu();
                for (var i = 0; i < scanCount; i++)
                {
                    var c = components[scanComponents[i]]!;
                    for (var vy = 0; vy < c.V; vy++)
                        for (var hx = 0; hx < c.H; hx++)
                        {
                            DecodeStreamingBlock(c, block, i, mx * c.H + hx, vy);
                        }
                }
                AfterMcu();
            }
        }
    }

    private void DecodeStreamingBlock(Component c, Span<int> block, int selector, int x, int y)
    {
        // Sequential entropy decoding writes coefficients without reading them.
        // Omitted blocks still update predictors and undergo all syntax checks.
        if (grid is not null)
        {
            budget.Work(6);
            if (c.Columns[x] == 0 || c.Rows[stripIndex * c.V + y] == 0)
            {
                DecodeBlock(c, block, selector);
                return;
            }
        }
        budget.Work(64);
        block.Clear();
        DecodeBlock(c, block, selector);
        InverseDct(block, c, x * 8, y * 8);
    }

    private void DecodeBlock(Component c, Span<int> block, int selector)
    {
        budget.Work(1);
        if (spectralStart == 0)
        {
            if (highBit == 0)
            {
                var size = HuffmanValue(tables[scanDc[selector]]!);
                if (size > 11) throw budget.Malformed(at);
                var prediction = (long)c.Predictor + SignedBits(size);
                // 8-bit DCT DC categories have eleven amplitude bits. An unbounded
                // predictor is neither an additional precision profile nor wraparound.
                if (prediction is < -2047 or > 2047) throw budget.Malformed(at);
                c.Predictor = (int)prediction;
                block[0] = c.Predictor * (1 << lowBit);
            }
            else
            {
                // DC point transformation is arithmetic shift, hence refinement is
                // a two's-complement low bit (also for a negative DC coefficient).
                block[0] |= Bit() << lowBit;
            }
            if (spectralEnd == 0) return;
        }
        if (!IsProgressive) SequentialAc(block, tables[4 + scanAc[selector]]!);
        else if (highBit == 0) InitialAc(block, tables[4 + scanAc[selector]]!);
        else RefineAc(block, tables[4 + scanAc[selector]]!);
    }

    private void SequentialAc(Span<int> block, Huffman table)
    {
        var k = 1;
        while (k <= 63)
        {
            var symbol = HuffmanValue(table); var run = symbol >> 4; var size = symbol & 15;
            budget.Work(1);
            if (size == 0)
            {
                if (run == 0) return;
                if (run != 15 || k + 16 > 64) throw budget.Malformed(at);
                k += 16;
            }
            else
            {
                if (size > 10 || k + run > 63) throw budget.Malformed(at);
                k += run;
                block[ZigZag[k++]] = SignedBits(size);
            }
        }
    }

    private void InitialAc(Span<int> block, Huffman table)
    {
        if (eobRun != 0) { budget.Work(1); eobRun--; return; }
        var k = spectralStart;
        while (k <= spectralEnd)
        {
            var symbol = HuffmanValue(table); var run = symbol >> 4; var size = symbol & 15;
            budget.Work(1);
            if (size == 0)
            {
                if (run == 15)
                {
                    if (k + 16 > spectralEnd + 1) throw budget.Malformed(at);
                    k += 16;
                    continue;
                }
                eobRun = (1 << run) + Bits(run) - 1;
                CheckEobRun();
                return;
            }
            if (size > 10 || k + run > spectralEnd) throw budget.Malformed(at);
            k += run;
            block[ZigZag[k++]] = SignedBits(size) * (1 << lowBit);
        }
    }

    private void RefineAc(Span<int> block, Huffman table)
    {
        var k = spectralStart;
        if (eobRun == 0)
        {
            while (k <= spectralEnd)
            {
                var symbol = HuffmanValue(table); var run = symbol >> 4; var size = symbol & 15;
                budget.Work(1);
                var newlyNonzero = 0;
                if (size != 0)
                {
                    if (size != 1) throw budget.Malformed(at);
                    newlyNonzero = Bit() == 0 ? -(1 << lowBit) : 1 << lowBit;
                }
                else if (run != 15)
                {
                    // Includes this block; consume its correction bits below.
                    eobRun = (1 << run) + Bits(run);
                    break;
                }
                else run = 16;

                while (k <= spectralEnd)
                {
                    budget.Work(1);
                    ref var value = ref block[ZigZag[k]];
                    if (value != 0) Correct(ref value);
                    else
                    {
                        if (run == 0) break;
                        run--;
                    }
                    k++;
                    // ZRL consumes exactly sixteen zero coefficients. Do not read
                    // correction bits following that run until the next symbol.
                    if (newlyNonzero == 0 && run == 0) break;
                }
                if (run != 0 || (newlyNonzero != 0 && k > spectralEnd)) throw budget.Malformed(at);
                if (newlyNonzero != 0) block[ZigZag[k++]] = newlyNonzero;
            }
        }
        if (eobRun != 0)
        {
            for (; k <= spectralEnd; k++)
            {
                budget.Work(1);
                ref var value = ref block[ZigZag[k]];
                if (value != 0) Correct(ref value);
            }
            eobRun--; CheckEobRun();
        }
    }

    private void Correct(ref int value)
    {
        var step = 1 << lowBit;
        budget.Work(2);
        var bit = Bit();
        // A repeated correction at one bit-plane is impossible after history validation.
        if ((Math.Abs(value) & step) != 0) throw budget.Malformed(at);
        if (bit != 0) value += value < 0 ? -step : step;
    }

    private void CheckEobRun()
    {
        budget.Work(1);
        var left = totalScanMcus - scanMcu - 1;
        if (restartInterval != 0) left = Math.Min(left, restartInterval - intervalMcus - 1);
        if (eobRun < 0 || eobRun > left) throw budget.Malformed(at);
    }

    private sealed class Huffman
    {
        internal int[] Prefix = [], Min = [], Max = [], Start = [];
        internal byte[] Values = [];
    }
}
