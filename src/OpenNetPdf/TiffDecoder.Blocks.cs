namespace OpenNetPdf;

internal sealed partial class TiffDecoder
{
    private sealed class Block : IDisposable
    {
        private ReadOnlyMemory<byte> data;
        private readonly ImageCodecBudget budget;
        private readonly int compression, rowBytes, rows;
        private int at, readRows, codeBits = 9, next = 258, previous = -1, top;
        private long bit;
        private bool ended, extra;
        private byte first;
        private ushort[] prefix = [];
        private byte[] suffix = [], stack = [];
        private CcittDecoder? fax;
        private ImageCodecBudget? faxBudget;
        private long storage;
        internal bool IsFax => compression is 2 or 3 or 4;
        internal Block(ReadOnlyMemory<byte> data, int width, int rows, int packedRowBytes,
            TiffDecoder owner)
        {
            budget = owner.budget; this.data = data; compression = owner.compression;
            rowBytes = packedRowBytes; this.rows = rows;
            budget.Reserve(512); storage = 512;
            try
            {
                if (compression == 5)
                {
                    const int bytes = 64 * 3 + 4096 * 4;
                    budget.Reserve(bytes); storage += bytes; budget.Work(4096 * 4);
                    prefix = new ushort[4096]; suffix = new byte[4096]; stack = new byte[4096];
                    if (Code() != 256) throw budget.Malformed();
                }
                if (IsFax)
                {
                    var parameters = new CcittDecodeParameters(width, rows,
                        K: compression == 4 ? -1 : compression == 3 && (owner.t4 & 1) != 0 ? 1 : 0,
                        EndOfLine: compression == 3, EndOfBlock: compression == 4,
                        TiffModifiedHuffman: compression == 2, ReverseFillOrder: owner.fillOrder == 2,
                        TiffEolByteAlign: compression == 3 && (owner.t4 & 4) != 0);
                    faxBudget = budget.WithoutProduction();
                    fax = CcittDecoder.Open(data, parameters, faxBudget);
                }
            }
            catch { Dispose(); throw; }
        }
        internal void Row(Span<byte> output)
        {
            budget.Check(); if (readRows >= rows) throw budget.Malformed();
            if (fax is not null)
            { if (!fax.ReadRow(output)) throw budget.Malformed(); readRows++; return; }
            output = output[..rowBytes];
            if (compression == 1)
            {
                if (rowBytes > data.Length - at) throw budget.Malformed(at);
                for (var i = 0; i < rowBytes; i++) { budget.Work(); output[i] = data.Span[at++]; }
            }
            else if (compression == 32773)
            {
                var position = 0;
                while (position < rowBytes)
                {
                    budget.Work(); var control = unchecked((sbyte)Byte());
                    if (control == -128) continue;
                    var count = control >= 0 ? control + 1 : 1 - control;
                    if (count > rowBytes - position) throw budget.Malformed(at);
                    if (control >= 0)
                        for (var i = 0; i < count; i++) { budget.Work(); output[position++] = Byte(); }
                    else
                    {
                        var value = Byte();
                        for (var i = 0; i < count; i++) { budget.Work(); output[position++] = value; }
                    }
                }
            }
            else
                for (var i = 0; i < rowBytes; i++)
                { budget.Work(); var value = LzwByte(); if (value < 0) throw budget.Malformed(); output[i] = (byte)value; }
            readRows++;
        }
        private byte Byte()
        { budget.Work(); if (at == data.Length) throw budget.Malformed(at); return data.Span[at++]; }
        private int Code()
        {
            if (codeBits > (long)data.Length * 8 - bit) throw budget.Malformed(bit / 8);
            var value = 0;
            for (var i = 0; i < codeBits; i++, bit++)
            { budget.Work(); value = (value << 1) | ((data.Span[(int)(bit >> 3)] >> (7 - (int)(bit & 7))) & 1); }
            return value;
        }
        private int LzwByte()
        {
            while (true)
            {
                budget.Work();
                if (top != 0) return stack[--top];
                if (extra) { extra = false; return first; }
                if (ended) return -1;
                var code = Code();
                if (code == 256) { next = 258; codeBits = 9; previous = -1; continue; }
                if (code == 257) { ended = true; return -1; }
                if (previous == -1)
                {
                    if (code > 255) throw budget.Malformed();
                    previous = code; return code;
                }
                if (code > next || next >= 4096) throw budget.Malformed();
                var current = code == next ? previous : code;
                extra = code == next;
                while (current >= 258)
                {
                    budget.Work();
                    if (current >= next || top >= stack.Length - 1) throw budget.Malformed();
                    stack[top++] = suffix[current]; current = prefix[current];
                }
                if (current > 255) throw budget.Malformed();
                first = (byte)current; stack[top++] = first;
                prefix[next] = (ushort)previous; suffix[next++] = first; previous = code;
                // TIFF6 section13 decoder advances after storing510/1022/2046.
                if (codeBits < 12 && next == (1 << codeBits) - 1) codeBits++;
            }
        }
        internal void Complete()
        {
            if (readRows != rows) throw budget.Malformed();
            if (fax is not null) { fax.Complete(); return; }
            if (compression == 5)
            {
                if (LzwByte() != -1 || (bit + 7) / 8 != data.Length) throw budget.Malformed();
            }
            else
            {
                if (compression == 32773)
                    while (at < data.Length) if (Byte() != 128) throw budget.Malformed(at - 1);
                if (at != data.Length) throw budget.Malformed(at);
            }
        }
        public void Dispose()
        {
            try { fax?.Dispose(); }
            finally
            {
                fax = null;
                try { faxBudget?.Dispose(); }
                finally
                {
                    faxBudget = null; data = default; prefix = []; suffix = []; stack = [];
                    var bytes = storage; storage = 0; if (bytes != 0) budget.Release(bytes);
                }
            }
        }
    }
}
