using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

// RFC 1950/1951, one independent zlib member per PDF stream. Bounded scratch
// belongs to one writer. No native encoder, input dictionary or shared history.
internal sealed class ManagedReportDeflater
{
    private const int Block = 16384;
    private readonly ushort[] heads = new ushort[8192];
    private readonly ushort[] previous = new ushort[Block];
    private readonly Token[] tokens = new Token[Block];
    private readonly record struct Token(ushort Value, ushort Distance);
    private static ReadOnlySpan<byte> Order => [16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1,15];
    private static ReadOnlySpan<ushort> Lengths => [3,4,5,6,7,8,9,10,11,13,15,17,19,23,27,31,35,43,51,59,67,83,99,115,131,163,195,227,258];
    private static readonly byte[] LengthIndex = MakeLengthIndex();

    private static byte[] MakeLengthIndex()
    {
        var result = new byte[259];
        for (int i = 3, code = 0; i <= 258; i++)
        {
            if (code < 28 && i >= Lengths[code + 1]) code++;
            result[i] = (byte)code;
        }
        return result;
    }

    internal void Clear()
    {
        Array.Clear(heads);
        Array.Clear(previous);
        Array.Clear(tokens);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal int Encode(ReadOnlySpan<byte> input, Span<byte> output, int trial, CancellationToken token)
    {
        if (trial is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(trial));
        // Maximum input is the 10,000-page xref table. Reserve expansion space
        // for the last speculative block before falling back to stored bytes.
        if (input.Length > 140049 || output.Length < 150000) throw new ArgumentOutOfRangeException();
        token.ThrowIfCancellationRequested();
        var sink = new Bits(output);
        sink.Put(0x0178, 16);
        uint a = 1, b = 0;
        do
        {
            int size = Math.Min(Block, input.Length);
            var data = input[..size];
            input = input[size..];
            token.ThrowIfCancellationRequested();
            WriteBlock(data, ref sink, input.IsEmpty, trial, token);
            while (!data.IsEmpty)
            {
                int step = Math.Min(5552, data.Length);
                foreach (byte value in data[..step]) { a += value; b += a; }
                a %= 65521;
                b %= 65521;
                data = data[step..];
            }
        } while (!input.IsEmpty);
        return sink.Finish(b << 16 | a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Hash(ReadOnlySpan<byte> data, int i)
    {
        // Only the three bytes of the original key participate in the hash.
        // The final key has no fourth byte to load.
        uint key = i + 3 < data.Length
            ? BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) & 0xFFFFFFu
            : (uint)(data[i] | data[i+1] << 8 | data[i+2] << 16);
        return (int)(unchecked(key * 2654435761u) >> 19);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int Match(ReadOnlySpan<byte> data, int i, int depth, out int distance)
    {
        distance = 0;
        int limit = Math.Min(258, data.Length - i);
        if (limit < 3) return 0;
        int best = 2;
        int candidate = heads[Hash(data, i)] - 1;
        while (candidate >= 0 && depth-- > 0)
        {
            if (data[candidate + best] == data[i + best])
            {
                int length = data.Slice(candidate, limit).CommonPrefixLength(data.Slice(i, limit));
                if (length > best)
                {
                    best = length;
                    distance = i - candidate;
                    if (length == limit) break;
                }
            }
            candidate = previous[candidate] - 1;
        }
        return distance == 0 ? 0 : best;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int DistanceCode(int d)
    {
        int n = d - 1;
        if (n < 4) return n;
        int k = BitOperations.Log2((uint)n);
        return 2 * k + ((n >> (k - 1)) & 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void WriteBlock(ReadOnlySpan<byte> data, ref Bits sink, bool final, int trial, CancellationToken token)
    {
        Span<int> frequencies = stackalloc int[316];
        frequencies.Clear();
        Array.Clear(heads);
        int depth = trial switch { <= 2 => 1, 3 => 4, <= 6 => 16, 10 => 8, _ => 64 };
        int count = 0;
        for (int i = 0; i < data.Length;)
        {
            if ((count & 255) == 0) token.ThrowIfCancellationRequested();
            int length = Match(data, i, depth, out int distance);
            if (trial >= 5 && length is >= 3 and < 32 &&
                Match(data, i + 1, depth, out _) > length) length = 0;
            if (length == 0)
            {
                frequencies[data[i]]++;
                tokens[count++] = new Token(data[i], 0);
                length = 1;
            }
            else
            {
                frequencies[257 + LengthIndex[length]]++;
                frequencies[286 + DistanceCode(distance)]++;
                tokens[count++] = new Token((ushort)length, (ushort)distance);
            }
            int end = i + length;
            for (int j = i; j < end && j + 2 < data.Length; j++)
            {
                int h = Hash(data, j);
                previous[j] = heads[h];
                heads[h] = (ushort)(j + 1);
            }
            i = end;
        }
        frequencies[256] = 1;
        Span<byte> lengths = stackalloc byte[320];
        Span<ushort> codes = stackalloc ushort[320];
        lengths.Clear();
        int start = sink.TotalBits;
        sink.Put(final ? 1 : 0, 1);
        int offset = 286;
        if (trial < 2 || !Dynamic(frequencies, lengths, codes, ref sink, trial))
        {
            offset = 288;
            sink.Put(1, 2);
            lengths[..144].Fill(8);
            lengths[144..256].Fill(9);
            lengths[256..280].Fill(7);
            lengths[280..288].Fill(8);
            lengths[288..].Fill(5);
            Canonical(lengths[..288], codes);
            Canonical(lengths[288..], codes[288..]);
        }
        foreach (var item in tokens.AsSpan(0, count))
        {
            int value = item.Value;
            if (item.Distance == 0)
            {
                sink.Put(codes[value], lengths[value]);
                continue;
            }
            int index = LengthIndex[value];
            sink.Put(codes[257 + index], lengths[257 + index]);
            if (index is >= 8 and < 28) sink.Put(value - Lengths[index], (index >> 2) - 1);
            int dc = DistanceCode(item.Distance);
            sink.Put(codes[offset + dc], lengths[offset + dc]);
            if (dc >= 4)
            {
                int bits = (dc >> 1) - 1;
                sink.Put((item.Distance - 1) & ((1 << bits) - 1), bits);
            }
        }
        sink.Put(codes[256], lengths[256]);
        if (sink.TotalBits - start > (data.Length + 5) * 8) sink.Store(start, final, data);
    }

    // Build a deterministic Huffman tree. Fall back to a fixed block if the
    // natural depths exceed DEFLATE's limit. No partial header has been emitted.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool Tree(ReadOnlySpan<int> frequency, Span<byte> lengths, int limit)
    {
        // Low ten bits hold a symbol or branch index. Replace each consumed
        // branch with a parent link and then walk backwards to recover depths.
        Span<int> nodes = stackalloc int[576];
        Span<int> queue = stackalloc int[288];
        int count = 0;
        lengths.Clear();
        for (int i = 0; i < frequency.Length; i++)
            if (frequency[i] != 0) queue[count++] = (frequency[i] << 10) | i;
        if (count == 0) queue[count++] = 1024;
        if (count == 1) queue[count++] = 1024 | ((queue[0] & 1023) == 0 ? 1 : 0);
        // Native AOT creates a comparison delegate for each default sort.
        // Cache a non-capturing comparison across all three trees per block.
        queue[..count].Sort(static (x, y) => x.CompareTo(y));
        int leaf = 0, branch = frequency.Length, next = branch;
        while (count - leaf + next - branch > 1)
        {
            int left = Take(queue[..count], nodes, ref leaf, ref branch, next);
            int right = Take(queue[..count], nodes, ref leaf, ref branch, next);
            nodes[left & 1023] = nodes[right & 1023] = next;
            nodes[next] = (left & ~1023) + (right & ~1023) + next;
            next++;
        }
        nodes[next - 1] = 0;
        for (int i = next - 2; i >= frequency.Length; i--) nodes[i] = nodes[nodes[i]] + 1;
        foreach (int item in queue[..count])
        {
            int symbol = item & 1023;
            int depth = nodes[nodes[symbol]] + 1;
            if (depth > limit) return false;
            lengths[symbol] = (byte)depth;
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Take(ReadOnlySpan<int> leaves, ReadOnlySpan<int> nodes, ref int leaf, ref int branch, int next)
        => leaf < leaves.Length && (branch == next || leaves[leaf] <= nodes[branch]) ? leaves[leaf++] : nodes[branch++];

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Canonical(ReadOnlySpan<byte> lengths, Span<ushort> codes)
    {
        Span<int> next = stackalloc int[16];
        next.Clear();
        foreach (byte length in lengths) next[length]++;
        int code = 0;
        for (int i = 1; i < 16; i++)
        {
            int count = next[i];
            next[i] = code;
            code = (code + count) << 1;
        }
        for (int i = 0; i < lengths.Length; i++)
        {
            int len = lengths[i];
            if (len == 0) continue;
            int bits = next[len]++, reversed = 0;
            for (int j = 0; j < len; j++) { reversed = (reversed << 1) | (bits & 1); bits >>= 1; }
            codes[i] = (ushort)reversed;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool Dynamic(scoped ReadOnlySpan<int> freq, scoped Span<byte> lengths,
        scoped Span<ushort> codes, ref Bits sink, int trial)
    {
        if (!Tree(freq[..286], lengths[..286], 15) || !Tree(freq[286..], lengths[286..316], 15)) return false;
        int literals = 286, distances = 30;
        while (literals > 257 && lengths[literals - 1] == 0) literals--;
        while (distances > 1 && lengths[285 + distances] == 0) distances--;
        Span<byte> joined = stackalloc byte[316];
        lengths[..literals].CopyTo(joined);
        lengths.Slice(286, distances).CopyTo(joined[literals..]);
        Span<int> histogram = stackalloc int[19];
        histogram.Clear();
        Span<ushort> runs = stackalloc ushort[316];
        int n = 0;
        for (int i = 0; i < literals + distances;)
        {
            int value = joined[i], repeat = 1;
            while (i + repeat < literals + distances && joined[i + repeat] == value) repeat++;
            i += repeat;
            if (value != 0)
            {
                runs[n++] = (ushort)value;
                repeat--;
            }
            while (repeat > 0)
            {
                int run = 1, symbol = value, extra = 0;
                if (value == 0 && repeat >= 11) { run = Math.Min(138, repeat); symbol = 18; extra = run - 11; }
                else if (value == 0 && repeat >= 3) { run = repeat; symbol = 17; extra = run - 3; }
                else if (trial >= 6 && value != 0 && repeat >= 3) { run = Math.Min(6, repeat); symbol = 16; extra = run - 3; }
                runs[n++] = (ushort)(symbol | (extra << 8));
                repeat -= run;
            }
        }
        foreach (ushort run in runs[..n]) histogram[run & 255]++;
        Span<byte> sizes = stackalloc byte[19];
        Span<ushort> header = stackalloc ushort[19];
        if (!Tree(histogram, sizes, 7)) return false;
        Canonical(sizes, header);
        Canonical(lengths[..literals], codes);
        Canonical(lengths.Slice(286, distances), codes[286..]);
        int entries = 19;
        while (entries > 4 && sizes[Order[entries - 1]] == 0) entries--;
        sink.Put(2, 2);
        sink.Put(literals - 257, 5);
        sink.Put(distances - 1, 5);
        sink.Put(entries - 4, 4);
        foreach (byte code in Order[..entries]) sink.Put(sizes[code], 3);
        foreach (ushort run in runs[..n])
        {
            int symbol = run & 255;
            sink.Put(header[symbol], sizes[symbol]);
            if (symbol >= 16) sink.Put(run >> 8, symbol == 16 ? 2 : symbol == 17 ? 3 : 7);
        }
        return true;
    }

    private ref struct Bits(Span<byte> output)
    {
        private readonly Span<byte> destination = output;
        private int position, pending;
        private uint buffer;
        internal readonly int TotalBits => position * 8 + pending;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Put(int value, int count)
        {
            buffer |= (uint)value << pending;
            pending += count;
            while (pending >= 8)
            {
                destination[position++] = (byte)buffer;
                buffer >>= 8;
                pending -= 8;
            }
        }

        internal void Store(int start, bool final, scoped ReadOnlySpan<byte> data)
        {
            int index = start / 8, shift = start % 8;
            uint prefix = index == position ? buffer : destination[index];
            position = index;
            pending = shift;
            buffer = prefix & ((1u << shift) - 1);
            Put(final ? 1 : 0, 3);
            if (pending != 0) Put(0, 8 - pending);
            Put(data.Length, 16);
            Put(65535 - data.Length, 16);
            data.CopyTo(destination[position..]);
            position += data.Length;
        }

        internal int Finish(uint adler)
        {
            if (pending != 0) Put(0, 8 - pending);
            BinaryPrimitives.WriteUInt32BigEndian(destination[position..], adler);
            return position + 4;
        }
    }
}
