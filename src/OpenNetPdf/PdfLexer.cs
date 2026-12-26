namespace OpenNetPdf;

internal sealed class PdfLexer : IVectorTokenCursor, IObjectTextInput
{
    long IObjectTextInput.TextPosition => position;
    long IObjectTextInput.TextEnd => End;
    int IObjectTextInput.PeekTextByte() => At(position);
    int IObjectTextInput.TakeTextByte() => At(position++);
    PdfLexer.Token IVectorTokenCursor.Next() => Next();
    public bool HasSourceOffsets => SecurityWindow is null;
    internal readonly record struct Token(string Text, long Offset, long? SourceObject = null, int? SourceGeneration = null);
    private readonly ReaderBudget budget;
    private readonly byte[] buffer = new byte[4096]; // Covered by reserved 16 KiB workspace.
    private long bufferStart = -1;
    private int bufferCount;
    private long position;
    internal PdfSecurityStreamWindow? SecurityWindow;
    private readonly Stack<Token> pending = new(3); // Fixed lookahead within workspace.
    private sealed class TokenChunk(char[] characters)
    {
        internal char[] Characters { get; } = characters;
        internal int Count;
        internal TokenChunk? Next;
    }
    internal long End { get; set; }
    internal long Position
    {
        get => position;
        set { if (value < 0 || value > budget.Length) throw budget.Malformed(value); position = value; pending.Clear(); }
    }

    internal PdfLexer(ReaderBudget budget) { this.budget = budget; End = budget.Length; }

    internal int At(long offset)
    {
        if (offset < 0 || offset >= budget.Length) return -1;
        budget.SecurityEncodedOffset(offset);
        for (var window = SecurityWindow; window is not null; window = window.Previous)
            if (window.TryRead(offset, out var plain)) { budget.Work(1, window.Start); return plain; }
        budget.AssetEncoded?.Invoke(1);
        budget.ScanByte(offset);
        budget.Work(1, offset);
        if (offset < bufferStart || offset >= bufferStart + bufferCount)
        {
            budget.Check(offset);
            var start = offset / buffer.Length * buffer.Length;
            bufferCount = 0;
            budget.Source.Seek(start, SeekOrigin.Begin);
            var desired = (int)Math.Min(buffer.Length, budget.Length - start);
            var filled = 0;
            while (filled < desired)
            {
                var readOffset = start + filled;
                budget.Check(readOffset);
                var count = budget.Source.Read(buffer, filled, desired - filled);
                budget.Check(readOffset);
                if (count < 0 || count > desired - filled) throw new IOException("Source returned an invalid read count.");
                if (count == 0) throw budget.Malformed(readOffset);
                filled += count;
            }
            budget.Check(offset);
            bufferStart = start;
            bufferCount = filled;
        }
        return buffer[(int)(offset - bufferStart)];
    }

    internal long FindBackward(string marker, long before)
    {
        for (var candidate = before - marker.Length; candidate >= 0; candidate--)
        {
            var matches = true;
            for (var i = 0; i < marker.Length; i++)
                if (At(candidate + i) != marker[i]) { matches = false; break; }
            if (!matches) continue;
            var atLineStart = true;
            for (var previous = candidate - 1; previous >= 0; previous--)
            {
                var value = At(previous);
                if (value is 10 or 13) break;
                if (!White(value)) { atLineStart = false; break; }
            }
            if (atLineStart) return candidate;
        }
        throw budget.Malformed(); // A missing marker has no known source-byte location.
    }

    internal void Read(Span<byte> bytes)
    {
        if (position > End - bytes.Length) throw budget.Malformed(position);
        foreach (ref var value in bytes) value = (byte)At(position++);
    }

    internal void LineEnd()
    {
        if (pending.Count != 0) throw budget.Malformed(position);
        while (position < End && At(position) is 32 or 9) position++;
        var first = position < End ? At(position++) : -1;
        if (first is not (10 or 13)) throw budget.Malformed(position);
        if (first == 13 && position < End && At(position) == 10) position++;
    }

    internal Token Peek() { var token = Next(); Push(token); return token; }
    internal void Push(Token token) => pending.Push(token);
    internal Token Next()
    {
        var token = NextCore();
        for (var window = SecurityWindow; window is not null; window = window.Previous)
            if (window.TryRead(token.Offset, out _)) return token with { Offset = window.Start };
        return token;
    }
    private Token NextCore()
    {
        if (pending.TryPop(out var saved)) return saved;
        SkipTrivia();
        var offset = position;
        if (position >= End) return new("", offset);
        budget.Work(1, offset); // Recognized token.
        budget.Storage(64, offset);
        var first = (char)At(position++);
        if (first is '[' or ']' or '(' or ')') return new(first.ToString(), offset);
        if (first is '<' or '>')
        {
            if (position < End && At(position) == first) { position++; return new(new string(first, 2), offset); }
            return new(first.ToString(), offset);
        }
        var firstChunk = AllocateChunk(Math.Min(32, budget.Limits.MaxTokenBytes), offset);
        var current = firstChunk;
        budget.Work(1, offset);
        current.Characters[current.Count++] = first;
        var length = 1;
        while (position < End && !White(At(position)) && !Delimiter(At(position)))
        {
            if (length >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset);
            if (current.Count == current.Characters.Length)
            {
                current.Next = AllocateChunk(Math.Min(1024, budget.Limits.MaxTokenBytes - length), offset);
                current = current.Next;
            }
            var character = (char)At(position++);
            budget.Work(1, offset);
            current.Characters[current.Count++] = character;
            length++;
        }
        budget.Check(offset);
        budget.Storage(24 + length * 2L, offset);
        var text = string.Create(length, (Chunks: firstChunk, Budget: budget, Offset: offset),
            static (destination, state) =>
            {
                var written = 0;
                for (TokenChunk? chunk = state.Chunks; chunk is not null; chunk = chunk.Next)
                {
                    state.Budget.Work(chunk.Count, state.Offset);
                    chunk.Characters.AsSpan(0, chunk.Count).CopyTo(destination.Slice(written, chunk.Count));
                    state.Budget.Check(state.Offset);
                    written += chunk.Count;
                }
            });
        return new(text, offset);
    }

    internal byte[] ReadLiteralText(long offset) => ReadText(offset, hex: false);
    internal byte[] ReadHexText(long offset) => ReadText(offset, hex: true);
    private byte[] ReadText(long offset, bool hex)
    {
        var start = position;
        var count = PdfTextReader.Scan(this, budget, offset, hex, null);
        budget.AdmitInfoEncodedBytes(count, offset);
        budget.Storage(32L + count, offset);
        byte[]? bytes = null; var transferred = false;
        try
        {
            bytes = new byte[count]; position = start;
            PdfTextReader.Scan(this, budget, offset, hex, bytes);
            transferred = true; return bytes;
        }
        finally
        {
            if (!transferred)
            {
                if (budget.SecurityPlaintextCleanup && bytes is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                budget.ReleaseStorage(32L + count);
            }
        }
    }

    private TokenChunk AllocateChunk(int capacity, long offset)
    {
        budget.Check(offset);
        budget.Storage(64 + capacity * 2L, offset); // Node/array headers and actual capacity.
        return new(new char[capacity]);
    }

    private void SkipTrivia()
    {
        while (position < End)
        {
            var value = At(position);
            if (White(value)) { position++; continue; }
            if (value != '%') break;
            while (position < End && At(position) is not (10 or 13)) position++;
        }
    }
    private static bool White(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
}
