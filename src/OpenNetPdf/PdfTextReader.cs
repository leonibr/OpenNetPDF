namespace OpenNetPdf;

// Private raw/forward text consumption, separate from value and vector grammar.
internal interface IObjectTextInput
{
    long TextPosition { get; }
    long TextEnd { get; }
    bool HasSourceOffsets { get; }
    int PeekTextByte();
    int TakeTextByte();
}

internal static class PdfTextReader
{
    // Ordinary source keeps its established counted second pass and allocations.
    internal static int Scan(IObjectTextInput input, ReaderBudget budget, long offset,
        bool hex, byte[]? destination, ForwardBytes? forward = null)
    {
        var start = input.TextPosition - 1;
        var count = 0;
        if (hex)
        {
            var high = -1;
            while (input.TextPosition < input.TextEnd)
            {
                var value = Take();
                if (value == '>') { if (high >= 0) Emit(high << 4); return count; }
                if (value is 0 or 9 or 10 or 12 or 13 or 32) continue;
                var digit = value is >= '0' and <= '9' ? value - '0'
                    : value is >= 'A' and <= 'F' ? value - 'A' + 10
                    : value is >= 'a' and <= 'f' ? value - 'a' + 10 : throw budget.Malformed(Location());
                budget.Work(1, Location());
                if (high < 0) high = digit;
                else { Emit((high << 4) | digit); high = -1; }
            }
        }
        else
        {
            var depth = 1;
            while (input.TextPosition < input.TextEnd)
            {
                var value = Take();
                if (value == '(')
                {
                    if (depth >= Math.Min(64, budget.Limits.MaxDirectNesting)) throw budget.Limit("MaxDirectNesting", offset);
                    depth++;
                }
                else if (value == ')') { if (--depth == 0) return count; }
                else if (value == '\\')
                {
                    if (input.TextPosition >= input.TextEnd) throw budget.Malformed(offset);
                    value = Take();
                    if (value is 10 or 13)
                    {
                        if (value == 13 && input.TextPosition < input.TextEnd && Peek() == 10) Take();
                        continue;
                    }
                    if (value is >= '0' and <= '7')
                    {
                        var octal = value - '0';
                        for (var i = 1; i < 3 && input.TextPosition < input.TextEnd; i++)
                        {
                            var next = Peek(); if (next is not (>= '0' and <= '7')) break;
                            octal = octal * 8 + Take() - '0';
                        }
                        value = octal & 255;
                    }
                    else value = value switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => value };
                }
                else if (value == 13)
                {
                    if (input.TextPosition < input.TextEnd && Peek() == 10) Take();
                    value = 10;
                }
                Emit(value);
            }
        }
        throw budget.Malformed(offset);

        long Location() => input.HasSourceOffsets ? input.TextPosition - 1 : offset;
        void Guard() { if (input.TextPosition - start >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset); }
        int Peek() { Guard(); return input.PeekTextByte(); }
        int Take() { Guard(); var value = input.TakeTextByte(); if (value < 0) throw budget.Malformed(offset); return value; }
        void Emit(int value)
        {
            budget.Work(1, offset);
            if (destination is not null) destination[count] = (byte)value;
            forward?.Add((byte)value);
            count++;
        }
    }

    // Chunk payload never exceeds1024; final selected text is retained separately.
    internal sealed class ForwardBytes(ReaderBudget budget, long origin)
    {
        private sealed class Chunk
        {
            internal byte[] Bytes = [];
            internal int Capacity;
            internal int Count;
            internal Chunk? Next;
        }
        private long origin = origin;
        private Chunk? firstChunk;
        private Chunk? head;
        private Chunk? tail;
        private long admitted;
        private int count;
        internal void SetOrigin(long value) => origin = value;
        internal void Add(byte value)
        {
            budget.AdmitInfoEncodedBytes(1, origin);
            if (tail is null || tail.Count == tail.Capacity)
            {
                var capacity = (int)Math.Min(Math.Min(1024, budget.Limits.MaxTokenBytes - count), budget.InfoEncodedRemaining is { } remaining ? remaining + 1 : 1024);
                budget.Work(1, origin); budget.Storage(64L + capacity, origin); admitted += 64L + capacity;
                var chunk = tail is null ? firstChunk ??= new Chunk() : new Chunk();
                chunk.Bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(capacity);
                chunk.Capacity = capacity;
                if (tail is null) head = chunk; else tail.Next = chunk;
                tail = chunk;
            }
            budget.Work(1, origin); tail.Bytes[tail.Count++] = value; count++;
        }
        internal byte[] Finish() => Finish(codeOnly: false).Bytes!;

        internal (byte[]? Bytes, int Length, int Code) Finish(bool codeOnly)
        {
            budget.Storage(32L + count, origin);
            byte[]? bytes = null; var transferred = false;
            try
            {
                if (!codeOnly) bytes = new byte[count];
                var written = 0;
                var code = 0;
                for (var part = head; part is not null; part = part.Next)
                {
                    budget.Work(part.Count, origin);
                    if (codeOnly)
                    {
                        for (var i = 0; i < part.Count && written + i < 2; i++)
                            code = (code << 8) | part.Bytes[i];
                    }
                    else part.Bytes.AsSpan(0, part.Count).CopyTo(bytes.AsSpan(written));
                    written += part.Count;
                }
                transferred = true; return (bytes, count, code);
            }
            finally
            {
                if (!transferred)
                {
                    if (budget.SecurityPlaintextCleanup && bytes is not null)
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                    budget.ReleaseStorage(32L + count);
                }
            }
        }
        internal void Release()
        {
            for (var part = head; part is not null;)
            {
                var next = part.Next;
                System.Buffers.ArrayPool<byte>.Shared.Return(part.Bytes, clearArray: true);
                part.Bytes = [];
                part.Count = part.Capacity = 0;
                part.Next = null;
                part = next;
            }
            head = null; tail = null; count = 0;
            var storage = admitted; admitted = 0; budget.ReleaseStorage(storage);
        }
    }
}
