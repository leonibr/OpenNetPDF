namespace OpenNetPdf;

internal sealed partial class Jbig2Decoder
{
    // ITU T.88 Annex E: packed context state is index*2 + MPS.
    private sealed class Arithmetic
    {
        private readonly ReadOnlyMemory<byte> data;
        private readonly ImageCodecBudget budget;
        private uint code, interval;
        private int pointer, bits;
        internal Arithmetic(ReadOnlyMemory<byte> data, ImageCodecBudget budget)
        {
            this.data = data; this.budget = budget; budget.Work(32);
            if (data.Length < 2) throw budget.Malformed();
            code = (uint)data.Span[0] << 16; ByteIn(); code <<= 7; bits -= 7; interval = 0x8000;
        }
        internal int Decode(byte[] contexts, int context)
        {
            budget.Work(5);
            if ((uint)context >= (uint)contexts.Length) throw budget.Malformed(pointer);
            var state = contexts[context]; var index = state >> 1; var mps = state & 1;
            var qe = (uint)Qe[index]; interval -= qe;
            int value;
            if ((code >> 16) < qe)
            {
                if (interval < qe) { value = mps; contexts[context] = (byte)(NextMps[index] * 2 + mps); }
                else
                {
                    value = 1 - mps;
                    contexts[context] = (byte)(NextLps[index] * 2 + (Switch[index] == 0 ? mps : 1 - mps));
                }
                interval = qe;
            }
            else
            {
                code -= qe << 16;
                if ((interval & 0x8000) != 0) return mps;
                if (interval < qe)
                {
                    value = 1 - mps;
                    contexts[context] = (byte)(NextLps[index] * 2 + (Switch[index] == 0 ? mps : 1 - mps));
                }
                else { value = mps; contexts[context] = (byte)(NextMps[index] * 2 + mps); }
            }
            do
            {
                budget.Work(3);
                if (bits == 0) ByteIn();
                interval <<= 1; code <<= 1; bits--;
            } while ((interval & 0x8000) == 0);
            return value;
        }
        private void ByteIn()
        {
            budget.Work(4);
            if (pointer + 1 >= data.Length) throw budget.Malformed(pointer);
            var next = data.Span[pointer + 1];
            if (data.Span[pointer] == 255)
            {
                if (next > 143)
                {
                    if (next != 172) throw budget.Malformed(pointer);
                    code += 0xFF00; bits = 8;
                }
                else { pointer++; code += (uint)next << 9; bits = 7; }
            }
            else { pointer++; code += (uint)next << 8; bits = 8; }
        }
        internal void Finish()
        {
            budget.Work(3);
            // No unspecified resynchronisation/recovery scan: the actual coder
            // must finish at its FF AC marker and exhaust its bounded block.
            if (pointer + 2 != data.Length || data.Span[pointer] != 255 || data.Span[pointer + 1] != 172)
                throw budget.Malformed(pointer);
        }
        internal long? Integer(byte[] contexts, int offset = 0)
        {
            var previous = 1;
            var sign = IntegerBit(contexts, ref previous, offset);
            var category = 0;
            while (category < 5 && IntegerBit(contexts, ref previous, offset) != 0) category++;
            var length = category switch { 0 => 2, 1 => 4, 2 => 6, 3 => 8, 4 => 12, _ => 32 };
            var magnitudeOffset = category switch { 0 => 0, 1 => 4, 2 => 20, 3 => 84, 4 => 340, _ => 4436 };
            long value = 0;
            for (var i = 0; i < length; i++) value = (value << 1) | (uint)IntegerBit(contexts, ref previous, offset);
            value += magnitudeOffset;
            if (sign != 0 && value == 0) return null;
            return sign == 0 ? value : -value;
        }
        private int IntegerBit(byte[] contexts, ref int previous, int offset)
        {
            var value = Decode(contexts, offset + previous);
            previous = previous < 256 ? (previous << 1) | value : (((previous << 1) | value) & 511) | 256;
            return value;
        }
        internal int Identifier(byte[] contexts, int length)
        {
            var previous = 1;
            for (var i = 0; i < length; i++) previous = (previous << 1) | Decode(contexts, previous);
            return previous - (1 << length);
        }
        private static ReadOnlySpan<ushort> Qe =>
        [0x5601,0x3401,0x1801,0x0AC1,0x0521,0x0221,0x5601,0x5401,0x4801,0x3801,
         0x3001,0x2401,0x1C01,0x1601,0x5601,0x5401,0x5101,0x4801,0x3801,0x3401,
         0x3001,0x2801,0x2401,0x2201,0x1C01,0x1801,0x1601,0x1401,0x1201,0x1101,
         0x0AC1,0x09C1,0x08A1,0x0521,0x0441,0x02A1,0x0221,0x0141,0x0111,0x0085,
         0x0049,0x0025,0x0015,0x0009,0x0005,0x0001,0x5601];
        private static ReadOnlySpan<byte> NextMps =>
        [1,2,3,4,5,38,7,8,9,10,11,12,13,29,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,45,45,46];
        private static ReadOnlySpan<byte> NextLps =>
        [1,6,9,12,29,33,6,14,14,14,17,18,20,21,14,14,15,16,17,18,19,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,46];
        private static ReadOnlySpan<byte> Switch =>
        [1,0,0,0,0,0,1,0,0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0];
    }
}
