namespace PdfLibrary;

internal sealed partial class TiffDecoder
{
    private Block?[] active = [];
    private byte[] packed = [], sourceRow = [], normalized = [];
    private int sourceY, outputY, band = -1, activeHeight;
    private bool tiled;

    int IImageRowDecoder.Width => Width;
    int IImageRowDecoder.Height => Height;
    int IImageRowDecoder.Components => Components;
    int IImageRowDecoder.Precision => Precision;
    bool IImageRowDecoder.HasAlpha => HasAlpha;
    bool IImageRowDecoder.ReadRow(Span<byte> row) => ReadRow(row);
    void IImageRowDecoder.Complete() => Complete();

    private byte[] Buffer(long size)
    {
        if (size < 0 || size > Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes");
        Reserve(64 + size); budget.Work(size); return new byte[(int)size];
    }
    private void PrepareRows()
    {
        tiled = Find(324).Tag != 0;
        var rowChannels = planar == 2 ? 1 : samples;
        var packedBytes = compression is 2 or 3 or 4 ? blockWidth : ((long)blockWidth * rowChannels * bits + 7) / 8;
        if (packedBytes > budget.Limits.MaxImageRowBytes || (long)sourceWidth * Unit > budget.Limits.MaxImageRowBytes)
            throw budget.Limit("MaxImageRowBytes");
        packed = Buffer(packedBytes); sourceRow = Buffer((long)sourceWidth * Unit);
        var cursors = checked(across * (planar == 2 ? samples : 1));
        Reserve(64L + (long)IntPtr.Size * cursors); budget.Work(cursors); active = new Block?[cursors];
        if (orientation >= 3)
        {
            // Bottom-first and transposed input cannot be emitted top-first from
            // a single forward codec traversal. Only those cases retain pixels.
            normalized = Buffer((long)Width * Height * Unit);
            while (sourceY < sourceHeight)
            {
                var y = sourceY; ReadSourceRow();
                for (var x = 0; x < sourceWidth; x++)
                {
                    budget.Work(Unit);
                    var (dx, dy) = orientation switch
                    {
                        3 => (sourceWidth - 1 - x, sourceHeight - 1 - y),
                        4 => (x, sourceHeight - 1 - y),
                        5 => (y, x),
                        6 => (sourceHeight - 1 - y, x),
                        7 => (sourceHeight - 1 - y, sourceWidth - 1 - x),
                        _ => (y, sourceWidth - 1 - x)
                    };
                    sourceRow.AsSpan(x * Unit, Unit).CopyTo(normalized.AsSpan((dy * Width + dx) * Unit, Unit));
                }
            }
        }
    }

    private void StartBand(int index)
    {
        FinishBand(); band = index;
        activeHeight = tiled ? blockHeight : Math.Min(blockHeight, sourceHeight - index * blockHeight);
        var planes = planar == 2 ? samples : 1;
        for (var plane = 0; plane < planes; plane++)
        for (var column = 0; column < across; column++)
        {
            budget.Work();
            var blockIndex = ((long)plane * down + index) * across + column;
            var offset = Value(offsets, blockIndex); var length = Value(counts, blockIndex);
            var memory = input.Slice(Range(offset, length), (int)length);
            active[plane * across + column] = new Block(memory, blockWidth, activeHeight, packed.Length, this);
        }
    }
    private void FinishBand()
    {
        if (band < 0) return;
        // Edge tiles contain complete padded rows, even below the image.
        var used = Math.Min(activeHeight, sourceHeight - band * blockHeight);
        foreach (var block in active)
        {
            if (block is null) continue;
            for (var y = used; y < activeHeight; y++) { budget.Work(); block.Row(packed); }
            block.Complete();
        }
        for (var i = 0; i < active.Length; i++) { active[i]?.Dispose(); active[i] = null; }
        band = -1;
    }

    private void ReadSourceRow()
    {
        if (sourceY >= sourceHeight) throw new InvalidOperationException("No TIFF rows remain.");
        var nextBand = sourceY / blockHeight;
        if (band != nextBand) StartBand(nextBand);
        var planes = planar == 2 ? samples : 1;
        var rowChannels = planar == 2 ? 1 : samples;
        Span<int> previous = stackalloc int[4];
        var maximum = (1 << bits) - 1;
        for (var plane = 0; plane < planes; plane++)
        for (var column = 0; column < across; column++)
        {
            budget.Work(); previous.Clear(); var block = active[plane * across + column]!;
            block.Row(packed); var validWidth = Math.Min(blockWidth, sourceWidth - column * blockWidth);
            for (var x = 0; x < blockWidth; x++)
            for (var channel = 0; channel < rowChannels; channel++)
            {
                budget.Work();
                var value = block.IsFax ? packed[x] : Sample((long)x * rowChannels + channel);
                if (predictor == 2) { value = (value + previous[channel]) & maximum; previous[channel] = value; }
                if (x >= validWidth) continue;
                var targetX = column * blockWidth + x;
                if (orientation == 2) targetX = sourceWidth - 1 - targetX;
                var targetChannel = planar == 2 ? plane : channel;
                if (photometric == 3)
                {
                    var colors = 1 << bits;
                    for (var color = 0; color < 3; color++) Store(targetX, color, (int)Value(palette, color * colors + value));
                }
                else
                {
                    if (targetChannel == 0 && photometric <= 1)
                    {
                        if (block.IsFax ? photometric == 1 : photometric == 0) value = maximum - value;
                    }
                    StoreValue(sourceRow, targetX, targetChannel, value);
                }
            }
        }
        sourceY++;
        if (sourceY == sourceHeight || sourceY % blockHeight == 0) FinishBand();

        void Store(int x, int channel, int value)
        {
            StoreValue(sourceRow, x, channel, value);
        }
    }

    private void StoreValue(Span<byte> row, int x, int channel, int value, bool chargeProduced = true)
    {
        var bytes = Precision > 8 ? 2 : 1;
        var at = x * Unit + channel * bytes;
        budget.Work(bytes);
        if (bytes == 2) { row[at] = (byte)(value >> 8); row[at + 1] = (byte)value; }
        else row[at] = (byte)value;
        if (chargeProduced) budget.Produced(bytes);
    }
    private int Sample(long index)
    {
        if (bits == 16)
        {
            var at = checked((int)index * 2);
            var first = PackedByte(at); var second = PackedByte(at + 1);
            return little ? first | (second << 8) : (first << 8) | second;
        }
        var position = index * bits; var value = 0;
        for (var i = 0; i < bits; i++, position++)
        { budget.Work(); value = (value << 1) | ((PackedByte((int)(position >> 3)) >> (7 - (int)(position & 7))) & 1); }
        return value;
    }
    private int PackedByte(int at)
    {
        var value = (int)packed[at];
        if (fillOrder == 1) return value;
        value = ((value & 0x55) << 1) | ((value >> 1) & 0x55);
        value = ((value & 0x33) << 2) | ((value >> 2) & 0x33);
        return ((value & 15) << 4) | (value >> 4);
    }
    internal bool ReadRow(Span<byte> row)
    {
        ObjectDisposedException.ThrowIf(disposed, this); budget.Check();
        var length = Width * Unit;
        if (row.Length < length) throw new ArgumentException("The destination row is too short.", nameof(row));
        if (outputY == Height) return false;
        if (orientation >= 3)
        { CopyRow(normalized.AsSpan(outputY * length, length), row); }
        else
        { ReadSourceRow(); CopyRow(sourceRow.AsSpan(0, length), row); }
        outputY++; return true;
    }
    private void CopyRow(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        for (var at = 0; at < source.Length;)
        {
            var count = Math.Min(1024, source.Length - at); budget.Work(count);
            source.Slice(at, count).CopyTo(destination.Slice(at, count)); at += count;
        }
    }
    internal void Complete()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (outputY != Height) throw new InvalidOperationException("All TIFF rows must be consumed before completion.");
        FinishBand(); budget.Check();
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        foreach (var block in active) block?.Dispose();
        active = []; packed = []; sourceRow = []; normalized = []; fields = []; input = default;
        var bytes = storage; storage = 0; if (bytes != 0) budget.Release(bytes);
    }
}
