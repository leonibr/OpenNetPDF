namespace OpenNetPdf;

internal sealed partial class Jbig2Decoder
{
    private void CodeTable(Segment segment, DataReader reader)
    {
        var flags = reader.Byte(); if ((flags & 128) != 0) throw budget.Malformed(reader.At);
        var prefixBits = ((flags >> 1) & 7) + 1; var rangeBits = ((flags >> 4) & 7) + 1;
        var low = reader.I32(); var high = reader.I32();
        if (low >= high) throw budget.Malformed(reader.At);
        var capacity = (int)Math.Min(budget.Limits.MaxImageCodecRecords,
            ((long)reader.Remaining * 8) / (prefixBits + rangeBits) + 3);
        ReserveArray(capacity, 48); var lines = new HuffmanLine[capacity]; var count = 0;
        try
        {
            var bits = new BitReader(reader.Take(reader.Remaining), budget); long current = low;
            while (current < high)
            {
                budget.Record();
                if (count >= capacity - 2 - (flags & 1)) throw budget.Limit("MaxImageCodecRecords");
                var length = (int)bits.Read(prefixBits); var range = (int)bits.Read(rangeBits);
                lines[count++] = new HuffmanLine { Low = current, Length = length, Range = range };
                current = range >= 32 ? high : current + (1L << range);
            }
            budget.Record();
            lines[count++] = new HuffmanLine { Low = (long)low - 1, Length = (int)bits.Read(prefixBits), Range = -32 };
            budget.Record();
            lines[count++] = new HuffmanLine { Low = high, Length = (int)bits.Read(prefixBits), Range = 32 };
            if ((flags & 1) != 0) { budget.Record(); lines[count++] = new HuffmanLine { Length = (int)bits.Read(prefixBits), Range = -1 }; }
            bits.Finish(); segment.Table = MakeHuffman(lines.AsSpan(0, count), (flags & 1) != 0);
        }
        finally { lines = []; Release(32L + 48L * capacity); }
    }

    private HuffmanTable MakeHuffman(ReadOnlySpan<HuffmanLine> input, bool oob)
    {
        Reserve(128); budget.Work(64); ReserveArray(input.Length, 48); var lines = new HuffmanLine[input.Length];
        var starts = Ints(257); Span<int> histogram = stackalloc int[256]; histogram.Clear();
        Span<int> cursor = stackalloc int[256]; cursor.Clear();
        for (var i = 0; i < input.Length; i++)
        {
            budget.Work(); if (input[i].Length is < 0 or > 255) throw budget.Malformed();
            if (input[i].Length != 0) histogram[input[i].Length]++;
        }
        var total = 0; var code = new Prefix();
        for (var length = 1; length <= 255; length++)
        {
            budget.Work(4); starts[length] = total; cursor[length] = total; total += histogram[length];
        }
        starts[256] = total;
        for (var i = 0; i < input.Length; i++)
        {
            budget.Work(); var line = input[i];
            if (line.Length != 0) lines[cursor[line.Length]++] = line;
        }
        for (var length = 1; length <= 255; length++)
        {
            code = code.Shift(0);
            for (var i = starts[length]; i < starts[length + 1]; i++)
            {
                budget.Work(4);
                if (code.HighestBit() >= length) throw budget.Malformed();
                lines[i].Code = code; code = code.Increment();
            }
        }
        return new HuffmanTable { Lines = lines, Starts = starts, HasOob = oob };
    }

    private HuffmanTable Standard(int number)
    {
        if (standardTables.Length == 0) { ReserveArray(16, 8); standardTables = new HuffmanTable?[16]; }
        if (standardTables[number] is { } cached) return cached;
        var triples = StandardRows(number); var count = triples.Length / 3;
        Span<HuffmanLine> rows = stackalloc HuffmanLine[32];
        for (var i = 0; i < count; i++)
        {
            budget.Work(3); rows[i] = new HuffmanLine { Low = triples[3 * i], Length = triples[3 * i + 1], Range = triples[3 * i + 2] };
        }
        var result = MakeHuffman(rows[..count], number is 2 or 3 or 8 or 9 or 10);
        standardTables[number] = result; return result;
    }

    private void ReleaseTable(HuffmanTable table)
    {
        var bytes = 128L + 32 + 48L * table.Lines.Length + 32 + 4L * table.Starts.Length;
        table.Lines = []; table.Starts = []; Release(bytes);
    }

    private sealed class HuffmanTable
    {
        internal HuffmanLine[] Lines = [];
        internal int[] Starts = [];
        internal bool HasOob;
        internal long? Read(BitReader bits, ImageCodecBudget budget)
        {
            var code = new Prefix();
            for (var length = 1; length <= 255; length++)
            {
                code = code.Shift((int)bits.Read(1));
                var low = Starts[length]; var high = Starts[length + 1];
                while (low < high)
                {
                    budget.Work(4); var middle = low + (high - low) / 2; var line = Lines[middle];
                    var comparison = line.Code.Compare(code);
                    if (comparison < 0) low = middle + 1;
                    else if (comparison > 0) high = middle;
                    else
                    {
                        if (line.Range == -1) return null;
                        var offset = bits.ReadLong(Math.Abs(line.Range));
                        try { return checked(line.Range < 0 ? line.Low - offset : line.Low + offset); }
                        catch (OverflowException) { throw budget.Malformed(); }
                    }
                }
            }
            throw budget.Malformed();
        }
    }
    private struct HuffmanLine
    {
        internal Prefix Code;
        internal long Low;
        internal int Length, Range;
    }
    private readonly struct Prefix(ulong a = 0, ulong b = 0, ulong c = 0, ulong d = 0)
    {
        private readonly ulong a = a, b = b, c = c, d = d;
        internal Prefix Shift(int bit) => new((a << 1) | (b >> 63), (b << 1) | (c >> 63), (c << 1) | (d >> 63), (d << 1) | (uint)bit);
        internal Prefix Increment()
        {
            var nd = unchecked(d + 1); var nc = unchecked(c + (nd == 0 ? 1UL : 0));
            var nb = unchecked(b + (nd == 0 && nc == 0 ? 1UL : 0));
            return new(unchecked(a + (nd == 0 && nc == 0 && nb == 0 ? 1UL : 0)), nb, nc, nd);
        }
        internal int Compare(Prefix value)
        { var v = a.CompareTo(value.a); if (v != 0) return v; v = b.CompareTo(value.b); if (v != 0) return v; v = c.CompareTo(value.c); return v != 0 ? v : d.CompareTo(value.d); }
        internal int HighestBit()
        {
            if (a != 0) return 255 - System.Numerics.BitOperations.LeadingZeroCount(a);
            if (b != 0) return 191 - System.Numerics.BitOperations.LeadingZeroCount(b);
            if (c != 0) return 127 - System.Numerics.BitOperations.LeadingZeroCount(c);
            return d == 0 ? -1 : 63 - System.Numerics.BitOperations.LeadingZeroCount(d);
        }
    }

    private sealed class BitReader(ReadOnlyMemory<byte> data, ImageCodecBudget budget)
    {
        private long bit;
        internal int BytePosition => checked((int)((bit + 7) / 8));
        internal ulong Read(int length)
        {
            if (length < 0 || length > 32 || length > (long)data.Length * 8 - bit) throw budget.Malformed(bit / 8);
            ulong result = 0;
            for (var i = 0; i < length; i++)
            { budget.Work(); result = (result << 1) | (uint)((data.Span[(int)(bit >> 3)] >> (7 - (int)(bit & 7))) & 1); bit++; }
            return result;
        }
        internal void Align() { budget.Work(); bit = (bit + 7) & ~7L; }
        internal long ReadLong(int length)
        {
            long result = 0;
            for (var i = 0; i < length; i++)
            {
                if (result > (long.MaxValue >> 1)) throw budget.Malformed(bit / 8);
                result = (result << 1) | (long)Read(1);
            }
            return result;
        }
        internal ReadOnlyMemory<byte> Take(int length)
        {
            Align(); var position = (int)(bit / 8);
            if (length < 0 || length > data.Length - position) throw budget.Malformed(position);
            bit += (long)length * 8; return data.Slice(position, length);
        }
        internal void Finish() { Align(); if (bit != (long)data.Length * 8) throw budget.Malformed(bit / 8); }
    }

    // Annex B tables: triples (base, prefix length, range bits). Negative range
    // -32 is the subtractive lower range; -1 is the OOB line.
    private static ReadOnlySpan<int> StandardRows(int number) => number switch
    {
        1 => [0,1,4,16,2,8,272,3,16,65808,3,32],
        2 => [0,1,0,1,2,0,2,3,0,3,4,3,11,5,6,75,6,32,0,6,-1],
        3 => [-256,8,8,0,1,0,1,2,0,2,3,0,3,4,3,11,5,6,-257,8,-32,75,7,32,0,6,-1],
        4 => [1,1,0,2,2,0,3,3,0,4,4,3,12,5,6,76,5,32],
        5 => [-255,7,8,1,1,0,2,2,0,3,3,0,4,4,3,12,5,6,-256,7,-32,76,6,32],
        6 => [-2048,5,10,-1024,4,9,-512,4,8,-256,4,7,-128,5,6,-64,5,5,-32,4,5,0,2,7,128,3,7,256,3,8,512,4,9,1024,4,10,-2049,6,-32,2048,6,32],
        7 => [-1024,4,9,-512,3,8,-256,4,7,-128,5,6,-64,5,5,-32,4,5,0,4,5,32,5,5,64,5,6,128,4,7,256,3,8,512,3,9,1024,3,10,-1025,5,-32,2048,5,32],
        8 => [-15,8,3,-7,9,1,-5,8,1,-3,9,0,-2,7,0,-1,4,0,0,2,1,2,5,0,3,6,0,4,3,4,20,6,1,22,4,4,38,4,5,70,5,6,134,5,7,262,6,7,390,7,8,646,6,10,-16,9,-32,1670,9,32,0,2,-1],
        9 => [-31,8,4,-15,9,2,-11,8,2,-7,9,1,-5,7,1,-3,4,1,-1,3,1,1,3,1,3,5,1,5,6,1,7,3,5,39,6,2,43,4,5,75,4,6,139,5,7,267,5,8,523,6,8,779,7,9,1291,6,11,-32,9,-32,3339,9,32,0,2,-1],
        10 => [-21,7,4,-5,8,0,-4,7,0,-3,5,0,-2,2,2,2,5,0,3,6,0,4,7,0,5,8,0,6,2,6,70,5,5,102,6,5,134,6,6,198,6,7,326,6,8,582,6,9,1094,6,10,2118,7,11,-22,8,-32,4166,8,32,0,2,-1],
        11 => [1,1,0,2,2,1,4,4,0,5,4,1,7,5,1,9,5,2,13,6,2,17,7,2,21,7,3,29,7,4,45,7,5,77,7,6,141,7,32],
        12 => [1,1,0,2,2,0,3,3,1,5,5,0,6,5,1,8,6,1,10,7,0,11,7,1,13,7,2,17,7,3,25,7,4,41,8,5,73,8,32],
        13 => [1,1,0,2,3,0,3,4,0,4,5,0,5,4,1,7,3,3,15,6,1,17,6,2,21,6,3,29,6,4,45,6,5,77,7,6,141,7,32],
        14 => [-2,3,0,-1,3,0,0,1,0,1,3,0,2,3,0],
        15 => [-24,7,4,-8,6,2,-4,5,1,-2,4,0,-1,3,0,0,1,0,1,3,0,2,4,0,3,5,1,5,6,2,9,7,4,-25,7,-32,25,7,32],
        _ => throw new ArgumentOutOfRangeException(nameof(number))
    };
}
