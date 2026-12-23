using System.Buffers.Binary;

namespace PdfLibrary;

// One zlib stream split across bounded IDAT chunks. Stored blocks avoid an
// opaque compressor workspace, at the deliberate cost of larger PNG files.
internal sealed class PngStoredEncoder : IDisposable
{
    internal const int BlockBytes = 32_768;
    internal const int DataCapacity = BlockBytes + 11;
    internal const int HeaderBytes = 12;
    internal const long StorageBytes = 1_024L + 64 + DataCapacity + 64 + HeaderBytes;
    // Conservative bounded allowance for the concurrently live asynchronous
    // page/encoder/chunk/write continuations; no extra pixel array is allocated.
    internal const long AsyncContextStorage = 4_096;
    private readonly Stream destination;
    private readonly PngWritePlan plan;
    private readonly PngWriteBudget budget;
    private byte[] pixels, data = [], header = [];
    private int row, rowPosition;
    private uint adlerFirst = 1, adlerSecond;
    private uint rgbPixel;
    private bool reserved, disposed;

    internal PngStoredEncoder(Stream destination, byte[] pixels, PngWritePlan plan, PngWriteBudget budget)
    {
        this.destination = destination; this.pixels = pixels; this.plan = plan; this.budget = budget;
        budget.Work(DataCapacity + HeaderBytes); budget.Reserve(plan.RequiredStorage); reserved = true;
        try { data = new byte[DataCapacity]; header = new byte[HeaderBytes]; }
        catch { Dispose(); throw; }
    }
    internal async ValueTask<PdfPngWriteReport> WriteAsync(bool asynchronous)
    {
        budget.Work(512);
        header[0] = 137; header[1] = 80; header[2] = 78; header[3] = 71;
        header[4] = 13; header[5] = 10; header[6] = 26; header[7] = 10;
        await WriteBufferAsync(header, 0, 8, asynchronous).ConfigureAwait(false);
        UInt32(data, 0, (uint)plan.Width); UInt32(data, 4, (uint)plan.Height);
        data[8] = 8; data[9] = plan.PixelMode == PdfPngPixelMode.Rgb8 ? (byte)2 : (byte)6;
        data[10] = 0; data[11] = 0; data[12] = 0;
        await ChunkAsync(0x49484452, 0, 13, asynchronous).ConfigureAwait(false); // IHDR
        data[0] = 0; await ChunkAsync(0x73524742, 0, 1, asynchronous).ConfigureAwait(false); // sRGB
        UInt32(data, 0, plan.PixelsPerMetre); UInt32(data, 4, plan.PixelsPerMetre);
        data[8] = 1; await ChunkAsync(0x70485973, 0, 9, asynchronous).ConfigureAwait(false); // pHYs

        long remaining = plan.RawBytes;
        for (long block = 0; block < plan.BlockCount; block++)
        {
            budget.Check(); var count = (int)Math.Min(BlockBytes, remaining);
            var at = 0;
            if (block == 0) { data[at++] = 0x78; data[at++] = 0x01; }
            var final = block + 1 == plan.BlockCount;
            data[at++] = final ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at, 2), (ushort)count); at += 2;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at, 2), unchecked((ushort)~count)); at += 2;
            FillFilteredRows(at, count); Adler(at, count); at += count;
            if (final) { UInt32(data, at, (adlerSecond << 16) | adlerFirst); at += 4; }
            await ChunkAsync(0x49444154, 0, at, asynchronous).ConfigureAwait(false); remaining -= count; // IDAT
        }
        await ChunkAsync(0x49454e44, 0, 0, asynchronous).ConfigureAwait(false); // IEND
        if (budget.BytesWritten != plan.OutputBytes || remaining != 0 || row != plan.Height || rowPosition != 0)
            throw new InvalidOperationException("PNG output accounting is inconsistent.");
        budget.Work(16); budget.Check();
        return new(budget.BytesWritten, plan.Width, plan.Height, plan.PixelMode,
            plan.PixelsPerMetre, plan.DpiRounded);
    }
    private void FillFilteredRows(int offset, int count)
    {
        var end = offset + count;
        while (offset < end)
        {
            if (rowPosition == 0)
            { budget.Work(1); data[offset++] = 0; rowPosition = 1; continue; }
            if (plan.PixelMode == PdfPngPixelMode.Rgb8)
            {
                var channel = (rowPosition - 1) % 3;
                if (channel == 0) ReadRgbPixel((rowPosition - 1) / 3);
                budget.Work(1); data[offset++] = (byte)((rgbPixel >> (8 * channel)) & 255u); rowPosition++;
                if (rowPosition == plan.OutputStride + 1) { row++; rowPosition = 0; }
                continue;
            }
            var length = Math.Min(1024, Math.Min(plan.Stride - (rowPosition - 1), end - offset));
            budget.Work(length);
            Array.Copy(pixels, row * plan.Stride + rowPosition - 1, data, offset, length);
            offset += length; rowPosition += length;
            if (rowPosition == plan.Stride + 1) { row++; rowPosition = 0; }
        }
    }
    private void ReadRgbPixel(int column)
    {
        budget.Work(plan.Matte is null ? 8 : 24);
        var at = row * plan.Stride + column * 4;
        uint red = pixels[at], green = pixels[at + 1], blue = pixels[at + 2];
        if (plan.Matte is { } matte)
        {
            var alpha = (uint)pixels[at + 3]; var inverse = 255u - alpha;
            red = (red * alpha + matte.R * inverse + 127u) / 255u;
            green = (green * alpha + matte.G * inverse + 127u) / 255u;
            blue = (blue * alpha + matte.B * inverse + 127u) / 255u;
        }
        rgbPixel = red | (green << 8) | (blue << 16);
    }
    private void Adler(int offset, int count)
    {
        var end = offset + count;
        while (offset < end)
        {
            var length = Math.Min(256, end - offset); budget.Work(4L * length);
            var stop = offset + length;
            while (offset < stop) { adlerFirst += data[offset++]; adlerSecond += adlerFirst; }
            adlerFirst %= 65521; adlerSecond %= 65521;
        }
    }
    private async ValueTask ChunkAsync(uint type, int offset, int count, bool asynchronous)
    {
        budget.Work(64); UInt32(header, 0, (uint)count); UInt32(header, 4, type);
        var crc = Crc(0xffffffff, header, 4, 4);
        crc = Crc(crc, data, offset, count); UInt32(header, 8, ~crc);
        await WriteBufferAsync(header, 0, 8, asynchronous).ConfigureAwait(false);
        await WriteBufferAsync(data, offset, count, asynchronous).ConfigureAwait(false);
        await WriteBufferAsync(header, 8, 4, asynchronous).ConfigureAwait(false);
    }
    private uint Crc(uint value, byte[] input, int offset, int count)
    {
        var end = offset + count;
        while (offset < end)
        {
            var length = Math.Min(64, end - offset); budget.Work(16L * length);
            var stop = offset + length;
            while (offset < stop)
            {
                value ^= input[offset++];
                for (var bit = 0; bit < 8; bit++) value = (value >> 1) ^ (0xedb88320u & unchecked(0u - (value & 1)));
            }
        }
        return value;
    }
    private async ValueTask WriteBufferAsync(byte[] bytes, int offset, int count, bool asynchronous)
    {
        var end = offset + count;
        while (offset < end)
        {
            var length = Math.Min(1024, end - offset); budget.Work(length); budget.Output(length);
            if (asynchronous)
                await destination.WriteAsync(bytes.AsMemory(offset, length), budget.Token).ConfigureAwait(false);
            else
                // The array overload avoids Stream's potentially renting Span adapter.
                destination.Write(bytes, offset, length);
            budget.Written(length); offset += length;
        }
    }
    private static void UInt32(byte[] target, int offset, uint value)
        => BinaryPrimitives.WriteUInt32BigEndian(target.AsSpan(offset, 4), value);
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        Array.Clear(data); Array.Clear(header); data = header = []; pixels = []; rgbPixel = 0;
        if (reserved) { reserved = false; budget.Release(plan.RequiredStorage); }
    }
}
