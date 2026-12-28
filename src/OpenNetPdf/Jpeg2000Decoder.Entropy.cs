namespace OpenNetPdf;

internal sealed partial class Jpeg2000Decoder
{
    // ITU T.800 Table C.2. These constant spans are immutable assembly data.
    private static ReadOnlySpan<ushort> Qe => [
        0x5601,0x3401,0x1801,0x0AC1,0x0521,0x0221,0x5601,0x5401,
        0x4801,0x3801,0x3001,0x2401,0x1C01,0x1601,0x5601,0x5401,
        0x5101,0x4801,0x3801,0x3401,0x3001,0x2801,0x2401,0x2201,
        0x1C01,0x1801,0x1601,0x1401,0x1201,0x1101,0x0AC1,0x09C1,
        0x08A1,0x0521,0x0441,0x02A1,0x0221,0x0141,0x0111,0x0085,
        0x0049,0x0025,0x0015,0x0009,0x0005,0x0001,0x5601];
    private static ReadOnlySpan<byte> NextMps => [
        1,2,3,4,5,38,7,8,9,10,11,12,13,29,15,16,17,18,19,20,21,22,23,24,
        25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,45,45,46];
    private static ReadOnlySpan<byte> NextLps => [
        1,6,9,12,29,33,6,14,14,14,17,18,20,21,14,14,15,16,17,18,19,19,20,21,
        22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,46];

    private struct SegmentInput
    {
        private readonly Jpeg2000Decoder owner;
        private readonly CodeSegment segment;
        private int piece, start;
        internal SegmentInput(Jpeg2000Decoder owner, CodeSegment segment)
        { this.owner = owner; this.segment = segment; piece = start = 0; }
        internal int At(int position)
        {
            owner.budget.Work();
            if (position >= segment.Length) return 255; // D.4.1 normative extension.
            if (position < start) { piece = start = 0; }
            while (piece < segment.Pieces.Count)
            {
                owner.budget.Work();
                var bytes = segment.Pieces.Items[piece];
                if (position - start < bytes.Length) return bytes.Span[position - start];
                start += bytes.Length; piece++;
            }
            throw owner.Bad();
        }
    }

    private struct Arithmetic
    {
        private readonly Jpeg2000Decoder owner;
        private readonly CodeSegment segment;
        private SegmentInput input;
        private uint interval, codeValue;
        private int bitCount, position;
        private readonly bool predictable;
        private TerminationEncoder termination;
        internal bool UsedExtension { get; private set; }
        internal Arithmetic(Jpeg2000Decoder owner, CodeSegment segment, bool predictable)
        {
            this.owner = owner; this.segment = segment;
            this.predictable = predictable; termination = new TerminationEncoder(owner, segment);
            UsedExtension = segment.Length == 0;
            input = new SegmentInput(owner, segment);
            interval = 0x8000; position = 0; bitCount = 0;
            codeValue = (uint)input.At(0) << 16;
            InputByte();
            codeValue = unchecked(codeValue << 7); bitCount -= 7;
        }
        internal int Decode(byte[] contexts, int context)
        {
            owner.budget.Work();
            var packed = contexts[context];
            var state = packed >> 1; var mps = packed & 1;
            var originalMps = mps;
            var qe = (uint)Qe[state];
            interval -= qe;
            int result;
            if ((codeValue >> 16) < qe)
            {
                if (interval < qe)
                { result = mps; contexts[context] = (byte)((NextMps[state] << 1) | mps); }
                else
                {
                    result = 1 - mps;
                    if (state is 0 or 6 or 14) mps ^= 1;
                    contexts[context] = (byte)((NextLps[state] << 1) | mps);
                }
                interval = qe;
            }
            else
            {
                codeValue -= qe << 16;
                if ((interval & 0x8000) != 0)
                { if (predictable) termination.Encode(qe, originalMps, mps); return mps; }
                if (interval < qe)
                {
                    result = 1 - mps;
                    if (state is 0 or 6 or 14) mps ^= 1;
                    contexts[context] = (byte)((NextLps[state] << 1) | mps);
                }
                else
                { result = mps; contexts[context] = (byte)((NextMps[state] << 1) | mps); }
            }
            do
            {
                owner.budget.Work();
                if (bitCount == 0) InputByte();
                interval <<= 1; codeValue = unchecked(codeValue << 1); bitCount--;
            } while ((interval & 0x8000) == 0);
            if (predictable) termination.Encode(qe, originalMps, result);
            return result;
        }
        internal void Finish()
        { if (predictable) termination.Finish(); }
        private void InputByte()
        {
            if (position + 1 >= segment.Length) UsedExtension = true;
            var current = input.At(position);
            var next = input.At(position + 1);
            if (current == 255)
            {
                if (next > 0x8F)
                {
                    if (position + 1 < segment.Length) throw owner.Bad();
                    codeValue = unchecked(codeValue + 0xFF00); bitCount = 8;
                }
                else
                { position++; codeValue = unchecked(codeValue + ((uint)next << 9)); bitCount = 7; }
            }
            else
            { position++; codeValue = unchecked(codeValue + ((uint)next << 8)); bitCount = 8; }
        }
    }

    // D.4.2 predictable termination is checked by replaying the normative
    // encoder registers against decoded decisions. Only one delayed byte is
    // needed for carry propagation; there is no encoded candidate buffer.
    private struct TerminationEncoder
    {
        private readonly Jpeg2000Decoder owner;
        private readonly CodeSegment segment;
        private SegmentInput input;
        private uint interval, codeValue;
        private int bitCount, delayed, position;
        internal TerminationEncoder(Jpeg2000Decoder owner, CodeSegment segment)
        {
            this.owner = owner; this.segment = segment; input = new SegmentInput(owner, segment);
            interval = 0x8000; codeValue = 0; bitCount = 12; delayed = 0; position = -1;
        }
        internal void Encode(uint qe, int mps, int decision)
        {
            owner.budget.Work();
            interval -= qe;
            if (decision == mps)
            {
                if ((interval & 0x8000) != 0) { codeValue = unchecked(codeValue + qe); return; }
                if (interval < qe) interval = qe;
                else codeValue = unchecked(codeValue + qe);
            }
            else
            {
                if (interval < qe) codeValue = unchecked(codeValue + qe);
                else interval = qe;
            }
            do
            {
                owner.budget.Work();
                interval <<= 1; codeValue = unchecked(codeValue << 1);
                if (--bitCount == 0) OutputByte();
            } while ((interval & 0x8000) == 0);
        }
        private void OutputByte()
        {
            owner.budget.Work();
            var stuffed = delayed == 255;
            if (!stuffed && codeValue >= 0x08000000)
            {
                delayed++;
                if (delayed == 255) { stuffed = true; codeValue &= 0x07FFFFFF; }
            }
            if (position >= 0)
            {
                if (position >= segment.Length || input.At(position) != delayed) throw owner.Bad();
            }
            position++;
            delayed = (int)(codeValue >> (stuffed ? 20 : 19)) & 255;
            codeValue &= stuffed ? 0x000FFFFFU : 0x0007FFFFU;
            bitCount = stuffed ? 7 : 8;
        }
        internal void Finish()
        {
            var pending = 12 - bitCount;
            while (pending > 0)
            {
                owner.budget.Work();
                codeValue = unchecked(codeValue << bitCount); bitCount = 0;
                OutputByte(); pending -= bitCount;
            }
            if (delayed != 255) OutputByte();
            if (position != segment.Length) throw owner.Bad();
        }
    }

    private struct RawBits
    {
        private readonly Jpeg2000Decoder owner;
        private readonly CodeSegment segment;
        private SegmentInput input;
        private int position, value, remaining;
        private bool previousFf;
        internal RawBits(Jpeg2000Decoder owner, CodeSegment segment)
        {
            this.owner = owner; this.segment = segment; input = new SegmentInput(owner, segment);
            position = value = remaining = 0; previousFf = false;
        }
        internal int Bit()
        {
            owner.budget.Work();
            if (remaining == 0)
            {
                value = input.At(position++);
                remaining = previousFf ? 7 : 8;
                if (previousFf && position <= segment.Length && (value & 128) != 0) throw owner.Bad();
                previousFf = value == 255;
            }
            return (value >> --remaining) & 1;
        }
        internal void Finish(bool predictable)
        {
            if (!predictable) return;
            if (position > segment.Length) throw owner.Bad();
            var expected = 0;
            while (remaining != 0)
            {
                owner.budget.Work();
                if (((value >> --remaining) & 1) != expected) throw owner.Bad();
                expected ^= 1;
            }
            if (previousFf)
            {
                if (position >= segment.Length) throw owner.Bad();
                value = input.At(position++);
                // A stuffed zero then alternating unused bits begins with zero.
                if (value != 0x2A) throw owner.Bad();
            }
            if (position != segment.Length) throw owner.Bad();
        }
    }

    private void ResetContexts(byte[] contexts)
    {
        budget.Work(contexts.Length);
        contexts.AsSpan().Clear(); contexts[0] = 4 << 1;
        contexts[17] = 3 << 1; contexts[18] = 46 << 1;
    }

    private void DecodeBlock(Tile tile, Component component, Block block)
    {
        if (!block.Included || block.Segments.Count == 0) return;
        var size = checked(block.Width * block.Height);
        var values = Array<long>(size, 8);
        var states = Array<byte>(size, 1);
        var lowest = Array<short>(size, 2);
        var contexts = Array<byte>(19, 1);
        var scratch = checked(32L * 4 + size * 11L + 19);
        Exception? primary = null;
        try
        {
            ResetContexts(contexts);
            var plane = block.Band.Bits + component.Roi - block.ZeroPlanes - 1;
            foreach (var segment in block.Segments.Items.AsSpan(0, block.Segments.Count))
            {
                budget.Work();
                // Reject marker emulation anywhere in a declared codeword, even
                // when the decoder needs fewer bytes than its termination tail.
                var raw = (component.Style.Flags & 1) != 0 && segment.FirstPass >= 10 && segment.FirstPass % 3 != 0;
                var previous = -1;
                foreach (var piece in segment.Pieces.Items.AsSpan(0, segment.Pieces.Count))
                    foreach (var value in piece.Span)
                    {
                        budget.Work();
                        if (previous == 255 && value > (raw ? 0x7F : 0x8F)) throw Bad();
                        previous = value;
                    }
                var arithmetic = raw ? default : new Arithmetic(this, segment, (component.Style.Flags & 16) != 0 && !segment.Truncated);
                var rawBits = new RawBits(this, segment);
                for (var relative = 0; relative < segment.Passes; relative++)
                {
                    var pass = segment.FirstPass + relative;
                    var kind = pass % 3;
                    if (plane < 0) throw Bad();
                    DecodePass(block, component, plane, kind, raw, ref arithmetic, ref rawBits, contexts, states, values, lowest);
                    if (kind == 0)
                    {
                        if ((component.Style.Flags & 32) != 0)
                        {
                            var symbol = 0;
                            for (var i = 0; i < 4; i++) symbol = (symbol << 1) | arithmetic.Decode(contexts, 18);
                            if (symbol != 10 && (!segment.Truncated || !arithmetic.UsedExtension)) throw Bad();
                        }
                        for (var start = 0; start < size;)
                        {
                            var end = start + Math.Min(256, size - start); budget.Work(end - start);
                            for (var i = start; i < end; i++) states[i] &= unchecked((byte)~(8 | 16));
                            start = end;
                        }
                        plane--;
                    }
                    if ((component.Style.Flags & 2) != 0) ResetContexts(contexts);
                }
                if (raw) rawBits.Finish((component.Style.Flags & 16) != 0 && !segment.Truncated);
                else arithmetic.Finish();
            }
            var stride = checked((int)(tile.X1 - tile.X0));
            for (var y = 0; y < block.Height; y++)
                for (var x = 0; x < block.Width; x++)
                {
                    budget.Work();
                    var index = y * block.Width + x;
                    if ((states[index] & 1) == 0) continue;
                    var magnitude = values[index];
                    var missing = lowest[index];
                    // r=1/2 is the deterministic reconstruction point permitted
                    // by E.1.1/E.1.2; complete reversible coefficients are exact.
                    var reconstructed = magnitude + Math.ScaleB(0.5, missing);
                    var negative = (states[index] & 2) != 0;
                    var destination = checked((block.Y + y) * stride + block.X + x);
                    if (component.Integers is not null)
                    {
                        var integer = FixedInteger.From(magnitude);
                        if (missing > 0) integer += FixedInteger.From(1L << (missing - 1));
                        component.Integers[destination] = negative ? -integer : integer;
                    }
                    else component.Reals![destination] = (negative ? -reconstructed : reconstructed) * block.Band.Step;
                }
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            values = null!; states = null!; lowest = null!; contexts = null!;
            Refund(scratch, primary);
        }
    }

    private void DecodePass(Block block, Component component, int plane, int kind, bool raw,
        ref Arithmetic arithmetic, ref RawBits rawBits, byte[] contexts, byte[] states, long[] values, short[] lowest)
    {
        var causal = (component.Style.Flags & 8) != 0;
        for (var stripe = 0; stripe < block.Height; stripe += 4)
            for (var x = 0; x < block.Width; x++)
            {
                budget.Work();
                var end = Math.Min(stripe + 4, block.Height);
                var first = stripe;
                if (kind == 0 && end - stripe == 4)
                {
                    var aggregate = true;
                    for (var y = stripe; y < end; y++)
                    {
                        var index = y * block.Width + x;
                        if ((states[index] & (1 | 8)) != 0 || SignificanceContext(block, states, x, y, causal) != 0) aggregate = false;
                    }
                    if (aggregate)
                    {
                        if (arithmetic.Decode(contexts, 17) == 0) continue;
                        first += (arithmetic.Decode(contexts, 18) << 1) | arithmetic.Decode(contexts, 18);
                        SetSignificant(block, component, states, values, lowest, x, first, plane, false,
                            ref arithmetic, ref rawBits, contexts, causal);
                        first++;
                    }
                }
                for (var y = first; y < end; y++)
                {
                    budget.Work();
                    var index = y * block.Width + x;
                    var significant = (states[index] & 1) != 0;
                    if (kind == 2)
                    {
                        if (!significant || (states[index] & 16) != 0) continue;
                        var context = (states[index] & 4) != 0 ? 16 : SignificanceContext(block, states, x, y, causal) == 0 ? 14 : 15;
                        var bit = raw ? rawBits.Bit() : arithmetic.Decode(contexts, context);
                        AddMagnitude(component, states, values, lowest, index, plane, bit);
                        states[index] |= 4;
                    }
                    else
                    {
                        if (significant || (kind == 0 && (states[index] & 8) != 0)) continue;
                        var context = SignificanceContext(block, states, x, y, causal);
                        if (kind == 1 && context == 0) continue;
                        if (kind == 1) states[index] |= 8;
                        var bit = raw ? rawBits.Bit() : arithmetic.Decode(contexts, context);
                        if (bit != 0) SetSignificant(block, component, states, values, lowest, x, y, plane, raw,
                            ref arithmetic, ref rawBits, contexts, causal);
                    }
                }
            }
    }

    private void SetSignificant(Block block, Component component, byte[] states, long[] values, short[] lowest,
        int x, int y, int plane, bool raw, ref Arithmetic arithmetic, ref RawBits rawBits, byte[] contexts, bool causal)
    {
        var index = y * block.Width + x;
        var h = SignedNeighbor(block, states, x - 1, y) + SignedNeighbor(block, states, x + 1, y);
        var v = SignedNeighbor(block, states, x, y - 1) + (causal && (y & 3) == 3 ? 0 : SignedNeighbor(block, states, x, y + 1));
        h = Math.Clamp(h, -1, 1); v = Math.Clamp(v, -1, 1);
        var xor = 0;
        if (h < 0 || (h == 0 && v < 0)) { h = -h; v = -v; xor = 1; }
        var context = h == 0 ? (v == 0 ? 9 : 10) : v < 0 ? 11 : v == 0 ? 12 : 13;
        var sign = raw ? rawBits.Bit() : arithmetic.Decode(contexts, context) ^ xor;
        states[index] |= (byte)(1 | 16 | (sign == 0 ? 0 : 2) | (plane >= component.Roi ? 32 : 0));
        AddMagnitude(component, states, values, lowest, index, plane, 1);
    }

    private void AddMagnitude(Component component, byte[] states, long[] values, short[] lowest, int index, int encodedPlane, int bit)
    {
        var plane = encodedPlane - ((states[index] & 32) != 0 ? component.Roi : 0);
        if (plane > 36) throw Bad();
        if (plane >= 0 && bit != 0) values[index] |= 1L << plane;
        lowest[index] = (short)Math.Max(0, plane);
    }

    private int Neighbor(Block block, byte[] states, int x, int y)
    {
        budget.Work();
        return x < 0 || y < 0 || x >= block.Width || y >= block.Height ? 0 : states[y * block.Width + x] & 1;
    }
    private int SignedNeighbor(Block block, byte[] states, int x, int y)
    {
        budget.Work();
        if (x < 0 || y < 0 || x >= block.Width || y >= block.Height) return 0;
        var state = states[y * block.Width + x];
        return (state & 1) == 0 ? 0 : (state & 2) == 0 ? 1 : -1;
    }
    private int SignificanceContext(Block block, byte[] states, int x, int y, bool causal)
    {
        var h = Neighbor(block, states, x - 1, y) + Neighbor(block, states, x + 1, y);
        var v = Neighbor(block, states, x, y - 1);
        var d = Neighbor(block, states, x - 1, y - 1) + Neighbor(block, states, x + 1, y - 1);
        if (!causal || (y & 3) != 3)
        {
            v += Neighbor(block, states, x, y + 1);
            d += Neighbor(block, states, x - 1, y + 1) + Neighbor(block, states, x + 1, y + 1);
        }
        if (block.Band.Orientation == 3)
        {
            var n = h + v;
            return d >= 3 ? 8 : d == 2 ? (n == 0 ? 6 : 7) : d == 1 ? (n >= 2 ? 5 : n == 1 ? 4 : 3) : n >= 2 ? 2 : n == 1 ? 1 : 0;
        }
        if (block.Band.Orientation == 1) (h, v) = (v, h);
        return h == 2 ? 8 : h == 1 ? (v != 0 ? 7 : d != 0 ? 6 : 5) : v == 2 ? 4 : v == 1 ? 3 : d >= 2 ? 2 : d == 1 ? 1 : 0;
    }
}
