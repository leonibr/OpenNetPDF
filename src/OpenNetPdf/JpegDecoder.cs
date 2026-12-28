namespace OpenNetPdf;

// Original managed implementation of ITU T.81 Annexes B, C, F and G.
// Caller owns encoded input and its storage charge for the complete cursor lifetime.
// No caller I/O occurs here. ReadRow writes canonical Gray8/RGB8 samples.
// Only the rasterizer can request a compact subset of a row.
internal sealed partial class JpegDecoder : IImageRowDecoder
{
    private readonly ImageCodecBudget budget;
    private ReadOnlyMemory<byte> input;
    private readonly int? requestedTransform;
    private Component?[] components = [];
    private Huffman?[] tables = [];
    private int[] quantization = [];
    private bool[] quantizationDefined = [];
    private int[] scanComponents = [];
    private int[] scanDc = [];
    private int[] scanAc = [];
    private long storage;
    private int at, markerCount, scans, maxH, maxV, mcuColumns, mcuRows;
    private int scanCount, spectralStart, spectralEnd, highBit, lowBit;
    private int restartInterval, restartNumber, intervalMcus, eobRun;
    private int entropyByte, entropyBits, scanMcu, totalScanMcus;
    private int row, loadedStrip = -1, transform, adobe = -1;
    private bool frame, jfif, complete, streaming, retained, disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Components { get; private set; }
    public int Precision => 8;
    public bool HasAlpha => false;
    internal bool IsProgressive { get; private set; }
    internal int ColorTransform => transform;
    internal int RowBytes => checked(Width * Components);

    private JpegDecoder(ReadOnlyMemory<byte> input, ImageCodecBudget budget, int? colorTransform)
    {
        this.input = input; this.budget = budget; requestedTransform = colorTransform;
    }

    internal static JpegDecoder Open(ReadOnlyMemory<byte> input, ImageCodecBudget budget,
        int? colorTransform = null)
    {
        budget.Check();
        if (colorTransform is not null and not 0 and not 1) throw budget.Malformed(0);
        if (input.Length > budget.Limits.MaxImageEncodedBytes) throw budget.Limit("MaxImageEncodedBytes", 0);
        // Cursor, bounded component/table objects, and the largest nested stack scratch.
        budget.Reserve(4096);
        JpegDecoder? decoder = null;
        try
        {
            budget.Work(256);
            decoder = new(input, budget, colorTransform) { storage = 4096 };
            decoder.components = decoder.AllocateComponents();
            decoder.tables = decoder.AllocateTables();
            decoder.quantization = decoder.Ints(256);
            decoder.quantizationDefined = decoder.Bools(4);
            decoder.scanComponents = decoder.Ints(3);
            decoder.scanDc = decoder.Ints(3);
            decoder.scanAc = decoder.Ints(3);
            if (decoder.Byte() != 255 || decoder.Byte() != 216) throw budget.Malformed(0);
            decoder.CountMarker(0);
            decoder.Parse();
            return decoder;
        }
        catch (Exception primary)
        {
            try
            {
                if (decoder is null) budget.Release(4096);
                else decoder.Dispose();
            }
            catch (Exception)
            {
                try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
            }
            throw;
        }
    }

    private PdfRenderSampleGrid? grid;
    private int stripIndex;

    internal void SelectSamples(PdfRenderSampleGrid selected)
    {
        grid = selected;
        for (int i = 0; i < Components; i++)
        {
            var c = components[i]!;
            c.Columns = Masks(selected.Columns, c.PaddedColumns, c.H, maxH);
            c.Rows = Masks(selected.Rows, c.PaddedRows, c.V, maxV);
        }

        byte[] Masks(int[] map, int blocks, int factor, int maximum)
        {
            var masks = Bytes(blocks);
            for (int i = 0; i < map.Length; i++)
            {
                if ((i & 127) == 0) budget.Work(6 * Math.Min(128, map.Length - i));
                if (map[i] == 0) continue;
                int sample = i * factor / maximum;
                masks[sample >> 3] |= (byte)(1 << (sample & 7));
            }
            return masks;
        }
    }

    public bool ReadRow(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Check();
        bool skip = grid is not null && row < Height && grid.Rows[row] == 0;
        int expected = grid is null ? RowBytes : skip ? 0 : grid.Width * Components;
        if (destination.Length != expected) throw new ArgumentException("A complete JPEG row is required.", nameof(destination));
        if (row == Height) { Complete(); return false; }
        var strip = row / (8 * maxV);
        if (loadedStrip != strip)
        {
            stripIndex = strip;
            if (streaming) DecodeStreamingStrip(strip);
            else LoadRetainedStrip(strip);
            loadedStrip = strip;
        }
        // Sparse rendering still consumes every entropy block and charges
        // logical decoded bytes for the full resolution, even for skipped rows.
        if (grid is not null)
        {
            budget.Work(1);
            budget.Produced(RowBytes);
        }
        if (!skip) WriteRow(destination);
        row++;
        if (row == Height) Complete();
        return true;
    }

    private void WriteRow(Span<byte> destination)
    {
        Span<int> offsets = stackalloc int[3];
        budget.Work(3 * Components);
        for (int i = 0; i < Components; i++)
        {
            var c = components[i]!;
            offsets[i] = (row * c.V / maxV - loadedStrip * c.V * 8) * c.Stride;
        }
        // Ordinary full rows preserve per-pixel decoded-byte accounting.
        int perPixel = 1 + 2 * Components + (Components == 3 && transform == 1 ? 9 : 0);
        for (int x = 0; x < Width; x++)
        {
            int target = x;
            if (grid is not null)
            {
                if ((x & 63) == 0) budget.Work(Math.Min(64, Width - x));
                if (grid.Columns[x] == 0) continue;
                target = grid.Columns[x] - 1;
                budget.Work(perPixel);
            }
            else if ((x & 63) == 0) budget.Work(Math.Min(64, Width - x) * perPixel);
            var first = Sample(components[0]!, offsets[0], x);
            if (Components == 1)
            {
                if (grid is null) budget.Produced(1);
                destination[target] = first;
                continue;
            }
            var second = Sample(components[1]!, offsets[1], x);
            var third = Sample(components[2]!, offsets[2], x);
            if (transform == 1)
            {
                // Fixed-point JPEG YCbCr inverse, nearest integer with ties toward +infinity.
                var cb = second - 128; var cr = third - 128;
                var r = first + ((91881 * cr + 32768) >> 16);
                var g = first + ((-22554 * cb - 46802 * cr + 32768) >> 16);
                var b = first + ((116130 * cb + 32768) >> 16);
                if (grid is null) budget.Produced(3);
                destination[3 * target] = Clamp(r); destination[3 * target + 1] = Clamp(g); destination[3 * target + 2] = Clamp(b);
            }
            else
            {
                if (grid is null) budget.Produced(3);
                destination[3 * target] = first; destination[3 * target + 1] = second; destination[3 * target + 2] = third;
            }
        }
    }

    public void Complete()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Check();
        if (row != Height) throw new InvalidOperationException("Read every JPEG row before completing the cursor.");
        if (!complete)
        {
            FinishEntropy();
            streaming = false;
            Parse();
        }
        if (!complete) throw budget.Malformed(at);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        // Drop payload references before returning the owning operation's accounting lease.
        input = default; grid = null; components = []; tables = []; quantization = []; quantizationDefined = [];
        scanComponents = []; scanDc = []; scanAc = [];
        var released = storage; storage = 0;
        budget.Release(released);
    }

    private void Parse()
    {
        while (!complete)
        {
            var origin = at;
            var marker = Marker();
            if (marker == 217)
            {
                if (!frame || scans == 0) throw budget.Malformed(origin);
                for (var i = 0; i < Components; i++)
                {
                    budget.Work(1);
                    if (components[i]!.History[0] < 0) throw budget.Malformed(origin);
                    if (!IsProgressive && !components[i]!.SequentialDone) throw budget.Malformed(origin);
                }
                if (at != input.Length) throw budget.Malformed(at);
                transform = ResolveTransform();
                complete = true;
                return;
            }
            if (marker is 0 or 216 || marker is >= 208 and <= 215) throw budget.Malformed(origin);
            if (marker == 1) throw budget.Unsupported(origin);
            var length = Word();
            if (length < 2 || length - 2 > input.Length - at) throw budget.Malformed(origin);
            var end = at + length - 2;
            switch (marker)
            {
                case 192: case 194: Frame(end, origin, marker == 194); break;
                case 219: Quantization(end, origin); break;
                case 196: HuffmanTables(end, origin); break;
                case 221:
                    if (end - at != 2) throw budget.Malformed(origin);
                    restartInterval = Word(); break;
                case 218:
                    Scan(end, origin);
                    if (!IsProgressive && !retained && scans == 1 && scanCount == Components)
                    {
                        streaming = true;
                        // Adobe metadata may occur after entropy. Resolve it before
                        // publishing any samples without retaining image-sized scratch.
                        ProbeTrailingAdobe();
                        transform = ResolveTransform();
                        return;
                    }
                    EnsureRetained(); DecodeRetainedScan(); FinishEntropy(); break;
                case 224: Application0(end, origin); break;
                case 225: throw budget.Unsupported(origin);
                case 226:
                    if (Prefix(end, "ICC_PROFILE\0"u8)) throw budget.Unsupported(origin);
                    Skip(end); break;
                case 238: Application14(end, origin); break;
                case >= 227 and <= 239: case 254: Skip(end); break;
                default: throw budget.Unsupported(origin);
            }
            if (at != end && marker != 218) throw budget.Malformed(origin);
        }
    }

    private void Frame(int end, int origin, bool progressive)
    {
        if (frame || end - at < 6) throw budget.Malformed(origin);
        var precision = Byte(); Height = Word(); Width = Word(); Components = Byte();
        if (Width == 0 || Components == 0 || end - at != 3 * Components) throw budget.Malformed(origin);
        if (precision != 8 || Components is not 1 and not 3 || Height == 0) throw budget.Unsupported(origin);
        if (Width > budget.Limits.MaxImageDimension || Height > budget.Limits.MaxImageDimension)
            throw budget.Limit("MaxImageDimension", origin);
        if ((long)Width * Height > budget.Limits.MaxImagePixels) throw budget.Limit("MaxImagePixels", origin);
        if ((long)Width * Height * Components > budget.Limits.MaxImageDecodedBytes)
            throw budget.Limit("MaxImageDecodedBytes", origin);
        if (RowBytes > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes", origin);
        IsProgressive = progressive;
        for (var i = 0; i < Components; i++)
        {
            var id = Byte(); var factors = Byte(); var q = Byte();
            var h = factors >> 4; var v = factors & 15;
            if (h is < 1 or > 4 || v is < 1 or > 4 || q > 3) throw budget.Malformed(origin);
            for (var j = 0; j < i; j++) { budget.Work(1); if (components[j]!.Id == id) throw budget.Malformed(origin); }
            if (jfif && id != i + 1) throw budget.Malformed(origin);
            budget.Work(128);
            var component = new Component { Id = id, H = h, V = v, QuantizationId = q };
            components[i] = component;
            component.History = Ints(64);
            for (var k = 0; k < 64; k++) { budget.Work(1); component.History[k] = -1; }
            component.Quantization = Ints(64);
            maxH = Math.Max(maxH, h); maxV = Math.Max(maxV, v);
        }
        mcuColumns = (Width + 8 * maxH - 1) / (8 * maxH);
        mcuRows = (Height + 8 * maxV - 1) / (8 * maxV);
        for (var i = 0; i < Components; i++)
        {
            var c = components[i]!;
            c.SampleWidth = (Width * c.H + maxH - 1) / maxH;
            c.SampleHeight = (Height * c.V + maxV - 1) / maxV;
            c.BlockColumns = (c.SampleWidth + 7) / 8;
            c.BlockRows = (c.SampleHeight + 7) / 8;
            c.PaddedColumns = mcuColumns * c.H;
            c.PaddedRows = mcuRows * c.V;
            c.Stride = c.PaddedColumns * 8;
            if (c.Stride > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes", origin);
            c.Strip = Bytes(checked(c.Stride * c.V * 8));
        }
        frame = true;
    }

    private void Quantization(int end, int origin)
    {
        if (at == end) throw budget.Malformed(origin);
        while (at < end)
        {
            budget.Record();
            var descriptor = Byte(); var precision = descriptor >> 4; var id = descriptor & 15;
            if (precision > 1 || id > 3 || end - at < 64 * (precision + 1)) throw budget.Malformed(origin);
            if (frame && !IsProgressive && precision != 0) throw budget.Unsupported(origin);
            for (var k = 0; k < 64; k++)
            {
                var value = precision == 0 ? Byte() : Word();
                if (value == 0) throw budget.Malformed(origin);
                quantization[id * 64 + ZigZag[k]] = value;
            }
            quantizationDefined[id] = true;
        }
    }

    private void Scan(int end, int origin)
    {
        if (!frame || at == end) throw budget.Malformed(origin);
        if (scans >= budget.Limits.MaxJpegScans) throw budget.Limit("MaxJpegScans", origin);
        scans++;
        scanCount = Byte();
        if (scanCount < 1 || scanCount > Components || end - at != 2 * scanCount + 3) throw budget.Malformed(origin);
        var last = -1; var blocks = 0;
        for (var i = 0; i < scanCount; i++)
        {
            var id = Byte(); var selectors = Byte(); var component = -1;
            for (var j = 0; j < Components; j++) { budget.Work(1); if (components[j]!.Id == id) component = j; }
            if (component <= last || selectors >> 4 > (IsProgressive ? 3 : 1)
                || (selectors & 15) > (IsProgressive ? 3 : 1)) throw budget.Malformed(origin);
            last = component;
            scanComponents[i] = component; scanDc[i] = selectors >> 4; scanAc[i] = selectors & 15;
            blocks += components[component]!.H * components[component]!.V;
        }
        if (scanCount > 1 && blocks > 10) throw budget.Malformed(origin);
        spectralStart = Byte(); spectralEnd = Byte(); var approximation = Byte();
        highBit = approximation >> 4; lowBit = approximation & 15;
        if (!IsProgressive)
        {
            if (spectralStart != 0 || spectralEnd != 63 || approximation != 0) throw budget.Malformed(origin);
        }
        else if (spectralStart > spectralEnd || spectralEnd > 63 || highBit > 13 || lowBit > 13
            || (spectralStart == 0 ? spectralEnd != 0 : scanCount != 1)
            || (highBit != 0 && highBit != lowBit + 1)) throw budget.Malformed(origin);
        for (var i = 0; i < scanCount; i++)
        {
            var c = components[scanComponents[i]]!;
            if (!quantizationDefined[c.QuantizationId]) throw budget.Malformed(origin);
            if (!IsProgressive && c.SequentialDone) throw budget.Malformed(origin);
            if (IsProgressive && spectralStart != 0 && c.History[0] < 0) throw budget.Malformed(origin);
            for (var k = spectralStart; k <= spectralEnd; k++)
            {
                budget.Work(1);
                if (highBit == 0 ? c.History[k] != -1 : c.History[k] != highBit) throw budget.Malformed(origin);
                c.History[k] = lowBit;
            }
            if (spectralStart == 0 && highBit == 0 && tables[scanDc[i]] is null) throw budget.Malformed(origin);
            if (spectralEnd != 0 && tables[4 + scanAc[i]] is null) throw budget.Malformed(origin);
            if (IsProgressive && (spectralStart == 0 ? scanAc[i] != 0 : scanDc[i] != 0)) throw budget.Malformed(origin);
            if (!c.QuantizationLatched)
            {
                for (var k = 0; k < 64; k++)
                {
                    budget.Work(1);
                    c.Quantization[k] = quantization[64 * c.QuantizationId + k];
                    if (!IsProgressive && c.Quantization[k] > 255) throw budget.Unsupported(origin);
                }
                c.QuantizationLatched = true;
            }
            else if (IsProgressive)
            {
                // Tables may be reused after a component's final scan. If that
                // component appears again, its originally latched table must agree.
                for (var k = 0; k < 64; k++)
                {
                    budget.Work(1);
                    if (c.Quantization[k] != quantization[64 * c.QuantizationId + k]) throw budget.Malformed(origin);
                }
            }
            c.Predictor = 0;
            if (!IsProgressive) c.SequentialDone = true;
        }
        entropyBits = 0; entropyByte = 0; eobRun = 0; restartNumber = 0; intervalMcus = 0; scanMcu = 0;
        totalScanMcus = scanCount == 1
            ? checked(components[scanComponents[0]]!.BlockColumns * components[scanComponents[0]]!.BlockRows)
            : checked(mcuColumns * mcuRows);
    }

    private void EnsureRetained()
    {
        if (retained) return;
        for (var i = 0; i < Components; i++)
        {
            var c = components[i]!;
            var count = checked((long)c.PaddedColumns * c.PaddedRows * 64);
            if (count > Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes", at);
            c.Coefficients = Ints((int)count);
        }
        retained = true;
    }

    // Top-left anchored rational expansion, including non-divisors of maxH.
    private byte Sample(Component c, int offset, int x) =>
        c.Strip[offset + x * c.H / maxH];

    private int Byte()
    {
        budget.Work(1);
        if (at >= input.Length) throw budget.Malformed(at);
        return input.Span[at++];
    }
    private int Word() => (Byte() << 8) | Byte();
    private int Marker()
    {
        var origin = at;
        if (Byte() != 255) throw budget.Malformed(origin);
        var marker = Byte();
        while (marker == 255) marker = Byte();
        CountMarker(origin);
        return marker;
    }
    private void CountMarker(int origin)
    {
        if (markerCount >= budget.Limits.MaxImageMarkers) throw budget.Limit("MaxImageMarkers", origin);
        markerCount++; budget.Record();
    }
    private bool Prefix(int end, ReadOnlySpan<byte> prefix)
    {
        if (end - at < prefix.Length) return false;
        for (var i = 0; i < prefix.Length; i++) { budget.Work(1); if (input.Span[at + i] != prefix[i]) return false; }
        return true;
    }
    private void Skip(int end)
    {
        while (at < end) { var count = Math.Min(1024, end - at); budget.Work(count); at += count; }
    }
    private void Application0(int end, int origin)
    {
        if (Prefix(end, "JFXX\0"u8)) throw budget.Unsupported(origin);
        if (!Prefix(end, "JFIF\0"u8)) { Skip(end); return; }
        if (end - at < 14) throw budget.Malformed(origin);
        for (var i = 0; i < 5; i++) _ = Byte();
        var major = Byte(); var minor = Byte(); var units = Byte(); var xd = Word(); var yd = Word();
        var xt = Byte(); var yt = Byte();
        if (units > 2 || xd == 0 || yd == 0 || end - at != 3 * xt * yt || jfif || markerCount != 2)
            throw budget.Malformed(origin);
        if (major != 1 || minor is not (1 or 2)) throw budget.Unsupported(origin);
        jfif = true; Skip(end);
    }
    private void Application14(int end, int origin)
    {
        // Adobe marker has five signature bytes, then a big-endian version (no sixth NUL byte).
        if (!Prefix(end, "Adobe"u8)) { Skip(end); return; }
        if (end - at < 12) throw budget.Malformed(origin);
        for (var i = 0; i < 9; i++) _ = Byte();
        // Adobe TN5116 flags1 marks information essential to decoding; none of
        // its extension semantics is selected. flags0 is advisory and may be skipped.
        if (Word() != 0) throw budget.Unsupported(origin);
        var value = Byte();
        if (value > 1 || (adobe >= 0 && adobe != value)) throw budget.Unsupported(origin);
        adobe = value; Skip(end);
    }

    private int ResolveTransform() => Components == 1 ? 0 : adobe >= 0 ? adobe : requestedTransform ?? 1;

    private void ProbeTrailingAdobe()
    {
        var cursor = at; var markers = markerCount; var inEntropy = true;
        while (true)
        {
            var origin = cursor;
            var value = ProbeByte(ref cursor);
            if (inEntropy && value != 255) continue;
            if (value != 255) throw budget.Malformed(origin);
            var marker = ProbeByte(ref cursor); var fill = false;
            while (marker == 255) { fill = true; marker = ProbeByte(ref cursor); }
            if (inEntropy && marker == 0)
            {
                if (fill) throw budget.Malformed(origin);
                continue;
            }
            if (markers >= budget.Limits.MaxImageMarkers) throw budget.Limit("MaxImageMarkers", origin);
            markers++; budget.Record();
            if (inEntropy && marker is >= 208 and <= 215) continue;
            inEntropy = false;
            if (marker == 217)
            {
                if (cursor != input.Length) throw budget.Malformed(cursor);
                return;
            }
            // This path already selected a complete baseline scan. Another SOS,
            // SOI or restart is not another partially decoded image to fall back to.
            if (marker is 0 or 216 or 218 || marker is >= 208 and <= 215) throw budget.Malformed(origin);
            if (marker == 1) throw budget.Unsupported(origin);
            var length = (ProbeByte(ref cursor) << 8) | ProbeByte(ref cursor);
            if (length < 2 || length - 2 > input.Length - cursor) throw budget.Malformed(origin);
            var end = cursor + length - 2;
            if (marker == 238 && end - cursor >= 5)
            {
                budget.Work(5);
                if (input.Span.Slice(cursor, 5).SequenceEqual("Adobe"u8))
                {
                    if (end - cursor < 12) throw budget.Malformed(origin);
                    budget.Work(3);
                    if (input.Span[cursor + 9] != 0 || input.Span[cursor + 10] != 0) throw budget.Unsupported(origin);
                    var candidate = input.Span[cursor + 11];
                    if (candidate > 1 || (adobe >= 0 && adobe != candidate)) throw budget.Unsupported(origin);
                    adobe = candidate;
                }
            }
            while (cursor < end)
            {
                var count = Math.Min(1024, end - cursor); budget.Work(count); cursor += count;
            }
        }
    }

    private int ProbeByte(ref int cursor)
    {
        budget.Work(1);
        if (cursor >= input.Length) throw budget.Malformed(cursor);
        return input.Span[cursor++];
    }

    private void ReserveArray(int count, int elementBytes)
    {
        if (count < 0 || count > Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes", at);
        var bytes = checked(24L + (long)count * elementBytes);
        budget.Check(); budget.Reserve(bytes); storage = checked(storage + bytes);
        // Initialization is charged with checkpoints before allocation; live capacity is
        // already reserved, including overlap on replacement. No table initializer is free.
        var remaining = count;
        while (remaining > 0) { var step = Math.Min(remaining, 1024); budget.Work(step); remaining -= step; }
    }
    private byte[] Bytes(int count) { ReserveArray(count, 1); return new byte[count]; }
    private int[] Ints(int count) { ReserveArray(count, 4); return new int[count]; }
    private bool[] Bools(int count) { ReserveArray(count, 1); return new bool[count]; }
    private Component?[] AllocateComponents() { ReserveArray(3, 8); return new Component?[3]; }
    private Huffman?[] AllocateTables() { ReserveArray(8, 8); return new Huffman?[8]; }
    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private sealed class Component
    {
        internal int Id, H, V, QuantizationId, SampleWidth, SampleHeight, BlockColumns, BlockRows;
        internal int PaddedColumns, PaddedRows, Stride, Predictor;
        internal bool QuantizationLatched, SequentialDone;
        internal int[] History = [], Quantization = [], Coefficients = [];
        internal byte[] Strip = [], Columns = [], Rows = [];
    }

    private static ReadOnlySpan<byte> ZigZag =>
    [
        0,1,8,16,9,2,3,10,17,24,32,25,18,11,4,5,
        12,19,26,33,40,48,41,34,27,20,13,6,7,14,21,28,
        35,42,49,56,57,50,43,36,29,22,15,23,30,37,44,51,
        58,59,52,45,38,31,39,46,53,60,61,54,47,55,62,63
    ];
}
