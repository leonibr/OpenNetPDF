using System.Buffers;

namespace OpenNetPdf;

// RFC 1950 framing and RFC 1951 decoding. No input or output span survives Process.
internal sealed class PortableZlibInflater : IDisposable
{
    private enum State
    {
        Header, Flags, Block, StoredLength, StoredComplement, StoredBytes,
        DynamicCounts, CodeLengths, Lengths, Repeat, Symbol, Literal,
        LengthExtra, Distance, DistanceExtra, Match, Trailer, Finished
    }

    private sealed class Alphabet
    {
        internal readonly ushort[] Counts = new ushort[16];
        internal readonly ushort[] Symbols;
        internal bool Empty;
        internal Alphabet(int capacity) => Symbols = new ushort[capacity];
        internal void Clear() { Array.Clear(Counts); Array.Clear(Symbols); Empty = true; }
    }

    private sealed class DecoderTables
    {
        internal readonly byte[] Lengths = new byte[320];
        internal readonly ushort[] Offsets = new ushort[16];
        internal readonly Alphabet Literals = new(288), Distances = new(32), Codes = new(19);

        internal void Clear()
        {
            Array.Clear(Lengths);
            Array.Clear(Offsets);
            Literals.Clear(); Distances.Clear(); Codes.Clear();
        }
    }

    // An inflater is returned only when its stream has detached it. Process
    // may dispose its scratch early on failure while the stream still owns it.
    private static readonly PortableZlibInflater?[] available = new PortableZlibInflater?[8];
    private byte[] history = [];
    private readonly DecoderTables tables = new();
    private byte[] lengths => tables.Lengths;
    private ushort[] offsets => tables.Offsets;
    private Alphabet literals => tables.Literals;
    private Alphabet distances => tables.Distances;
    private Alphabet codes => tables.Codes;
    private Action? checkpoint;
    private State state;
    private uint bits, adlerLow = 1, adlerHigh, trailer;
    private int bitCount, iterations, cmf, window, historyPosition, historyCount;
    private bool finalBlock, disposed;
    private int stored, literalCount, distanceCount, codeCount, lengthPosition;
    private int repeatSymbol, repeatValue, pendingLiteral, matchLength, matchDistance, extra;
    private int symbolCode, symbolFirst, symbolIndex, symbolLength = 1, trailerBytes;

    private PortableZlibInflater() { }

    internal PortableZlibInflater(Action checkpoint) => Initialize(checkpoint);

    internal static PortableZlibInflater Rent(Action checkpoint)
    {
        PortableZlibInflater? inflater = null;
        for (var i = 0; i < available.Length && inflater is null; i++)
            inflater = Interlocked.Exchange(ref available[i], null);
        inflater ??= new PortableZlibInflater();
        inflater.Initialize(checkpoint);
        return inflater;
    }

    private void Initialize(Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        history = ArrayPool<byte>.Shared.Rent(32768);
        this.checkpoint = checkpoint;
        disposed = false;
    }

    internal void Return()
    {
        Dispose();
        for (var i = 0; i < available.Length; i++)
            if (Interlocked.CompareExchange(ref available[i], this, null) is null) break;
    }

    internal PortableZlibStatus Process(ReadOnlySpan<byte> input, Span<byte> output,
        out int consumed, out int written)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        consumed = written = 0;
        try
        {
            checkpoint!();
            while (true)
            {
                Tick();
                int value;
                switch (state)
                {
                    case State.Header:
                        if (!Take(8, input, ref consumed, out cmf)) return PortableZlibStatus.NeedInput;
                        if ((cmf & 15) != 8 || (cmf >> 4) > 7) throw Invalid();
                        window = 1 << ((cmf >> 4) + 8);
                        state = State.Flags;
                        break;
                    case State.Flags:
                        if (!Take(8, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        if (((cmf << 8) + value) % 31 != 0 || (value & 32) != 0) throw Invalid();
                        state = State.Block;
                        break;
                    case State.Block:
                        if (!Take(3, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        finalBlock = (value & 1) != 0;
                        switch (value >> 1)
                        {
                            case 0: Align(); state = State.StoredLength; break;
                            case 1: FixedTables(); state = State.Symbol; break;
                            case 2: state = State.DynamicCounts; break;
                            default: throw Invalid();
                        }
                        break;
                    case State.StoredLength:
                        if (!Take(16, input, ref consumed, out stored)) return PortableZlibStatus.NeedInput;
                        state = State.StoredComplement;
                        break;
                    case State.StoredComplement:
                        if (!Take(16, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        if ((stored ^ value) != 65535) throw Invalid();
                        state = State.StoredBytes;
                        break;
                    case State.StoredBytes:
                        if (stored == 0) { EndBlock(); break; }
                        if (written == output.Length) return PortableZlibStatus.NeedOutput;
                        if (!Take(8, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        Emit((byte)value, output, ref written);
                        stored--;
                        break;
                    case State.DynamicCounts:
                        if (!Take(14, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        literalCount = 257 + (value & 31);
                        distanceCount = 1 + ((value >> 5) & 31);
                        codeCount = 4 + (value >> 10);
                        if (literalCount > 286) throw Invalid();
                        Array.Clear(lengths);
                        lengthPosition = 0;
                        state = State.CodeLengths;
                        break;
                    case State.CodeLengths:
                        if (lengthPosition == codeCount)
                        {
                            Build(codes, lengths.AsSpan(0, 19), allowSingle: false, allowEmpty: false);
                            Array.Clear(lengths);
                            lengthPosition = 0;
                            state = State.Lengths;
                            break;
                        }
                        if (!Take(3, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        lengths[CodeOrder(lengthPosition++)] = (byte)value;
                        break;
                    case State.Lengths:
                        if (lengthPosition == literalCount + distanceCount)
                        {
                            if (lengths[256] == 0) throw Invalid();
                            Build(literals, lengths.AsSpan(0, literalCount), allowSingle: true, allowEmpty: false);
                            Build(distances, lengths.AsSpan(literalCount, distanceCount), allowSingle: true, allowEmpty: true);
                            state = State.Symbol;
                            break;
                        }
                        if (!Decode(codes, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        if (value < 16) lengths[lengthPosition++] = (byte)value;
                        else
                        {
                            if (value == 16 && lengthPosition == 0) throw Invalid();
                            repeatSymbol = value;
                            repeatValue = value == 16 ? lengths[lengthPosition - 1] : 0;
                            state = State.Repeat;
                        }
                        break;
                    case State.Repeat:
                        extra = repeatSymbol == 16 ? 2 : repeatSymbol == 17 ? 3 : 7;
                        if (!Take(extra, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        value += repeatSymbol == 18 ? 11 : 3;
                        if (value > literalCount + distanceCount - lengthPosition) throw Invalid();
                        while (value-- > 0) { Tick(); lengths[lengthPosition++] = (byte)repeatValue; }
                        state = State.Lengths;
                        break;
                    case State.Symbol:
                        if (!Decode(literals, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        if (value < 256) { pendingLiteral = value; state = State.Literal; }
                        else if (value == 256) EndBlock();
                        else
                        {
                            if (value > 285) throw Invalid();
                            Length(value, out matchLength, out extra);
                            state = State.LengthExtra;
                        }
                        break;
                    case State.Literal:
                        if (written == output.Length) return PortableZlibStatus.NeedOutput;
                        Emit((byte)pendingLiteral, output, ref written);
                        state = State.Symbol;
                        break;
                    case State.LengthExtra:
                        if (!Take(extra, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        matchLength += value;
                        state = State.Distance;
                        break;
                    case State.Distance:
                        if (distances.Empty) throw Invalid();
                        if (!Decode(distances, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        if (value > 29) throw Invalid();
                        extra = value < 4 ? 0 : (value >> 1) - 1;
                        matchDistance = value < 4 ? value + 1 : ((2 + (value & 1)) << extra) + 1;
                        state = State.DistanceExtra;
                        break;
                    case State.DistanceExtra:
                        if (!Take(extra, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        matchDistance += value;
                        if (matchDistance > window || matchDistance > historyCount) throw Invalid();
                        state = State.Match;
                        break;
                    case State.Match:
                        if (matchLength == 0) { state = State.Symbol; break; }
                        if (written == output.Length) return PortableZlibStatus.NeedOutput;
                        Emit(history[(historyPosition - matchDistance) & 32767], output, ref written);
                        matchLength--;
                        break;
                    case State.Trailer:
                        if (trailerBytes == 4)
                        {
                            if (trailer != ((adlerHigh << 16) | adlerLow)) throw Invalid();
                            state = State.Finished;
                            break;
                        }
                        if (!Take(8, input, ref consumed, out value)) return PortableZlibStatus.NeedInput;
                        trailer = (trailer << 8) | (uint)value;
                        trailerBytes++;
                        break;
                    case State.Finished:
                        return PortableZlibStatus.Finished;
                    default: throw Invalid();
                }
            }
        }
        catch { Dispose(); throw; }
    }

    private bool Take(int count, ReadOnlySpan<byte> input, ref int consumed, out int value)
    {
        while (bitCount < count)
        {
            if (consumed == input.Length) { value = 0; return false; }
            Tick();
            bits |= (uint)input[consumed++] << bitCount;
            bitCount += 8;
        }
        value = (int)(bits & ((1u << count) - 1));
        bits >>= count;
        bitCount -= count;
        return true;
    }

    private bool Decode(Alphabet alphabet, ReadOnlySpan<byte> input, ref int consumed, out int value)
    {
        while (symbolLength <= 15)
        {
            Tick();
            if (!Take(1, input, ref consumed, out var bit)) { value = 0; return false; }
            symbolCode |= bit;
            var count = alphabet.Counts[symbolLength];
            if (symbolCode >= symbolFirst && symbolCode - symbolFirst < count)
            {
                value = alphabet.Symbols[symbolIndex + symbolCode - symbolFirst];
                symbolCode = symbolFirst = symbolIndex = 0;
                symbolLength = 1;
                return true;
            }
            symbolIndex += count;
            symbolFirst = (symbolFirst + count) << 1;
            symbolCode <<= 1;
            symbolLength++;
        }
        throw Invalid();
    }

    private void Build(Alphabet alphabet, ReadOnlySpan<byte> vector, bool allowSingle, bool allowEmpty)
    {
        alphabet.Clear();
        var symbols = 0;
        var maximum = 0;
        for (var i = 0; i < vector.Length; i++)
        {
            Tick();
            var length = vector[i];
            if (length > 15) throw Invalid();
            if (length == 0) continue;
            alphabet.Counts[length]++;
            symbols++;
            maximum = Math.Max(maximum, length);
        }
        if (symbols == 0)
        {
            if (!allowEmpty) throw Invalid();
            return;
        }
        var available = 1;
        offsets[0] = offsets[1] = 0;
        for (var length = 1; length <= 15; length++)
        {
            Tick();
            available = (available << 1) - alphabet.Counts[length];
            if (available < 0) throw Invalid();
            if (length < 15) offsets[length + 1] = (ushort)(offsets[length] + alphabet.Counts[length]);
        }
        if (available != 0 && !(allowSingle && symbols == 1 && maximum == 1)) throw Invalid();
        for (var symbol = 0; symbol < vector.Length; symbol++)
        {
            Tick();
            var length = vector[symbol];
            if (length != 0) alphabet.Symbols[offsets[length]++] = (ushort)symbol;
        }
        alphabet.Empty = false;
    }

    private void FixedTables()
    {
        for (var i = 0; i < 288; i++)
        {
            Tick();
            lengths[i] = (byte)(i <= 143 ? 8 : i <= 255 ? 9 : i <= 279 ? 7 : 8);
        }
        Build(literals, lengths.AsSpan(0, 288), allowSingle: false, allowEmpty: false);
        for (var i = 0; i < 32; i++) { Tick(); lengths[i] = 5; }
        Build(distances, lengths.AsSpan(0, 32), allowSingle: false, allowEmpty: false);
    }

    private void Emit(byte value, Span<byte> output, ref int written)
    {
        Tick();
        output[written++] = value;
        history[historyPosition] = value;
        historyPosition = (historyPosition + 1) & 32767;
        if (historyCount < 32768) historyCount++;
        adlerLow += value;
        if (adlerLow >= 65521) adlerLow -= 65521;
        adlerHigh += adlerLow;
        if (adlerHigh >= 65521) adlerHigh -= 65521;
    }

    private void EndBlock()
    {
        if (finalBlock) { Align(); state = State.Trailer; }
        else state = State.Block;
    }

    private void Align()
    {
        var discard = bitCount & 7;
        bits >>= discard;
        bitCount -= discard;
    }

    private static void Length(int symbol, out int length, out int extraBits)
    {
        if (symbol <= 264) { length = symbol - 254; extraBits = 0; }
        else if (symbol == 285) { length = 258; extraBits = 0; }
        else
        {
            var group = (symbol - 265) >> 2;
            extraBits = group + 1;
            length = ((4 + ((symbol - 265) & 3)) << extraBits) + 3;
        }
    }

    private static int CodeOrder(int index) => index switch
    {
        0 => 16, 1 => 17, 2 => 18, 3 => 0, 4 => 8, 5 => 7, 6 => 9,
        7 => 6, 8 => 10, 9 => 5, 10 => 11, 11 => 4, 12 => 12,
        13 => 3, 14 => 13, 15 => 2, 16 => 14, 17 => 1, _ => 15
    };

    private void Tick()
    {
        if (++iterations < 1024) return;
        iterations = 0;
        checkpoint!();
    }

    private static InvalidDataException Invalid() => new("Invalid zlib data.");

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ArrayPool<byte>.Shared.Return(history, clearArray: true);
        history = [];
        tables.Clear();
        checkpoint = null;
        state = State.Header;
        bits = adlerHigh = trailer = 0;
        adlerLow = 1;
        bitCount = iterations = cmf = window = historyPosition = historyCount = 0;
        finalBlock = false;
        stored = literalCount = distanceCount = codeCount = lengthPosition = 0;
        repeatSymbol = repeatValue = pendingLiteral = matchLength = matchDistance = extra = 0;
        symbolCode = symbolFirst = symbolIndex = trailerBytes = 0;
        symbolLength = 1;
    }
}
