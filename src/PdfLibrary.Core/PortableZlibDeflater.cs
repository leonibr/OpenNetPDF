using System.Security.Cryptography;

namespace PdfLibrary;

// One final fixed-Huffman block. All mutable storage is included in the existing
// encoder admission: 32 KiB history, 16,384 absolute hash positions and lookahead.
internal sealed class PortableZlibDeflater : IDisposable
{
    private byte[]? history = new byte[32768];
    private long[]? lastPositions = new long[16384];
    private byte[]? lookahead = new byte[258];
    private Action? checkpoint;
    private long position;
    private long nextHashPosition;
    private int lookaheadStart;
    private int lookaheadCount;
    private ulong bits;
    private int bitCount;
    private uint adlerLow = 1;
    private uint adlerHigh;
    private int iterations;
    private int stage;
    private bool finalInput;

    internal PortableZlibDeflater(Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        this.checkpoint = checkpoint;
    }

    internal PortableZlibStatus Process(ReadOnlySpan<byte> input, Span<byte> output, bool finish,
        out int consumed, out int written)
    {
        ObjectDisposedException.ThrowIf(history is null, this);
        if (finalInput && !input.IsEmpty)
            throw new InvalidOperationException("The zlib member already has its final input.");
        consumed = 0;
        written = 0;
        checkpoint!();
        while (true)
        {
            while (bitCount >= 8)
            {
                if (written == output.Length) return PortableZlibStatus.NeedOutput;
                output[written++] = (byte)bits;
                bits >>= 8;
                bitCount -= 8;
                Step();
            }

            if (stage == 0)
            {
                AppendBits(0x78, 8); // RFC 1950: Deflate, 32 KiB, no dictionary.
                AppendBits(0x01, 8);
                AppendBits(3, 3); // BFINAL = 1, BTYPE = fixed Huffman.
                stage = 1;
                continue;
            }
            if (stage == 2)
            {
                var checksum = (adlerHigh << 16) | adlerLow;
                AppendBits(checksum >> 24, 8);
                AppendBits((checksum >> 16) & 255, 8);
                AppendBits((checksum >> 8) & 255, 8);
                AppendBits(checksum & 255, 8);
                stage = 3;
                continue;
            }
            if (stage == 3) return PortableZlibStatus.Finished;

            while (lookaheadCount < 258 && consumed < input.Length)
            {
                _ = checked(position + lookaheadCount + 1L);
                var index = lookaheadStart + lookaheadCount;
                if (index >= 258) index -= 258;
                lookahead![index] = input[consumed++];
                lookaheadCount++;
                Step();
            }
            if (finish && consumed == input.Length) finalInput = true;
            if (lookaheadCount < 258 && !finalInput) return PortableZlibStatus.NeedInput;
            if (lookaheadCount == 0)
            {
                EmitSymbol(256);
                var padding = (8 - (bitCount & 7)) & 7;
                AppendBits(0, padding);
                stage = 2;
                continue;
            }

            // The final two positions of an earlier input partition gain their
            // hash keys only after their following bytes become available. Insert
            // them in absolute order before choosing the next token.
            while (nextHashPosition < position &&
                checked(nextHashPosition + 2) < checked(position + lookaheadCount))
            {
                Insert(nextHashPosition);
                nextHashPosition = checked(nextHashPosition + 1);
                Step();
            }

            var length = 0;
            var distance = 0;
            if (lookaheadCount >= 3)
            {
                var stored = lastPositions![Hash(Look(0), Look(1), Look(2))];
                if (stored != 0)
                {
                    var candidate = checked(stored - 1);
                    var delta = checked(position - candidate);
                    if (delta is > 0 and <= 32768)
                    {
                        distance = (int)delta;
                        while (length < lookaheadCount)
                        {
                            // Once a match overlaps the current position, compare
                            // the already known input byte that the decoder copies.
                            var expected = length < distance
                                ? history![(int)(checked(candidate + length) & 32767)]
                                : Look(length - distance);
                            Step();
                            if (expected != Look(length)) break;
                            length++;
                        }
                    }
                }
            }
            if (length < 3)
            {
                EmitSymbol(Look(0));
                Commit(1);
            }
            else
            {
                EmitLength(length);
                EmitDistance(distance);
                Commit(length);
            }
        }
    }

    private byte Look(int offset)
    {
        var index = lookaheadStart + offset;
        if (index >= 258) index -= 258;
        return lookahead![index];
    }

    private byte KnownByte(long absolute) => absolute < position
        ? history![(int)(absolute & 32767)]
        : Look(checked((int)(absolute - position)));

    private static int Hash(byte first, byte second, byte third) =>
        ((first * 251 + second) * 251 + third) & 16383;

    private void Insert(long absolute)
    {
        var key = Hash(KnownByte(absolute), KnownByte(checked(absolute + 1)),
            KnownByte(checked(absolute + 2)));
        lastPositions![key] = checked(absolute + 1); // Zero denotes an unused slot.
        Step();
    }

    private void Commit(int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (lookaheadCount >= 3)
            {
                Insert(position);
                nextHashPosition = checked(position + 1);
            }
            var value = Look(0);
            history![(int)(position & 32767)] = value;
            adlerLow += value;
            if (adlerLow >= 65521) adlerLow -= 65521;
            adlerHigh += adlerLow;
            if (adlerHigh >= 65521) adlerHigh -= 65521;
            lookahead![lookaheadStart] = 0;
            if (++lookaheadStart == 258) lookaheadStart = 0;
            lookaheadCount--;
            position = checked(position + 1);
            Step();
        }
    }

    private void EmitLength(int length)
    {
        if (length == 258) { EmitSymbol(285); return; }
        var basis = 3;
        for (var symbol = 257; symbol < 285; symbol++)
        {
            var extra = symbol <= 264 ? 0 : (symbol - 261) / 4;
            var width = 1 << extra;
            Step();
            if (length < basis + width)
            {
                EmitSymbol(symbol);
                AppendBits((uint)(length - basis), extra);
                return;
            }
            basis += width;
        }
        throw new InvalidOperationException("Invalid zlib match length.");
    }

    private void EmitDistance(int distance)
    {
        var basis = 1;
        for (var symbol = 0; symbol < 30; symbol++)
        {
            var extra = symbol < 4 ? 0 : symbol / 2 - 1;
            var width = 1 << extra;
            Step();
            if (distance < basis + width)
            {
                AppendBits(Reverse((uint)symbol, 5), 5);
                AppendBits((uint)(distance - basis), extra);
                return;
            }
            basis += width;
        }
        throw new InvalidOperationException("Invalid zlib match distance.");
    }

    private void EmitSymbol(int symbol)
    {
        uint code;
        int count;
        if (symbol <= 143) { code = (uint)(0x30 + symbol); count = 8; }
        else if (symbol <= 255) { code = (uint)(0x190 + symbol - 144); count = 9; }
        else if (symbol <= 279) { code = (uint)(symbol - 256); count = 7; }
        else { code = (uint)(0xc0 + symbol - 280); count = 8; }
        AppendBits(Reverse(code, count), count);
    }

    private uint Reverse(uint value, int count)
    {
        uint result = 0;
        for (var i = 0; i < count; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
            Step();
        }
        return result;
    }

    private void AppendBits(uint value, int count)
    {
        bits |= (ulong)value << bitCount;
        bitCount += count;
        Step();
    }

    private void Step()
    {
        if (++iterations < 1024) return;
        iterations = 0;
        checkpoint!();
    }

    public void Dispose()
    {
        if (history is { } oldHistory) CryptographicOperations.ZeroMemory(oldHistory);
        if (lookahead is { } oldLookahead) CryptographicOperations.ZeroMemory(oldLookahead);
        if (lastPositions is { } oldPositions) Array.Clear(oldPositions);
        history = null;
        lookahead = null;
        lastPositions = null;
        checkpoint = null;
        position = nextHashPosition = 0;
        lookaheadStart = lookaheadCount = bitCount = iterations = stage = 0;
        bits = 0;
        adlerLow = adlerHigh = 0;
        finalInput = false;
    }
}
