using System.Runtime.CompilerServices;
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
    private readonly byte[] buffer; // Covered by reserved 16 KiB workspace.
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

    // Synchronous file previews never suspend. Detach the thread-local buffer
    // while in use and clear it on both success and failure.
    [ThreadStatic] private static byte[]? availablePreviewBuffer;
    internal PdfLexer(ReaderBudget budget)
    {
        this.budget = budget;
        End = budget.Length;
        if (budget.FilePreview && availablePreviewBuffer is { } bytes)
        {
            availablePreviewBuffer = null;
            buffer = bytes;
        }
        else buffer = new byte[4096];
    }

    internal void ReleasePreviewBuffer()
    {
        Array.Clear(buffer);
        availablePreviewBuffer = buffer;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
            // Fill the last window backwards from EOF so the trailer and its
            // preceding cross-reference rows can share a single read.
            if (budget.OperationName == "Open" && budget.Source.GetType() == typeof(FileStream) &&
                budget.Length - start < buffer.Length) start = Math.Max(0, budget.Length - buffer.Length);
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

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Read(Span<byte> bytes)
    {
        if (position > End - bytes.Length) throw budget.Malformed(position);
        // One classic cross-reference row, wholly inside the current raw buffer.
        // Fall back to byte reads near a budget limit for exact diagnostics.
        if (bytes.Length == 20 && budget.OperationName == "Open" && CanUseBufferedRange(position) &&
            position - bufferStart <= bufferCount - bytes.Length && budget.TryWorkWithinLimits(bytes.Length, position))
        {
            buffer.AsSpan((int)(position - bufferStart), bytes.Length).CopyTo(bytes);
            position += bytes.Length;
            return;
        }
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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal Token Next()
    {
        var token = NextCore();
        for (var window = SecurityWindow; window is not null; window = window.Previous)
            if (window.TryRead(token.Offset, out _)) return token with { Offset = window.Start };
        return token;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Token NextCore()
    {
        if (pending.TryPop(out var saved)) return saved;
        SkipTrivia();
        var offset = position;
        if (position >= End) return new("", offset);
        budget.Work(1, offset); // Recognized token.
        budget.Storage(64, offset);
        var first = (char)At(position++);
        if (first is '[' or ']' or '(' or ')') return new(PdfSyntaxAtoms.Delimiter(first), offset);
        if (first is '<' or '>')
        {
            if (position < End && At(position) == first) { position++; return new(first == '<' ? "<<" : ">>", offset); }
            return new(PdfSyntaxAtoms.Delimiter(first), offset);
        }
        int capacity = Math.Min(32, budget.Limits.MaxTokenBytes);
        budget.CheckBuffered(offset);
        budget.Storage(64 + capacity * 2L, offset);
        var firstChunk = shortTokenChunk ?? new TokenChunk(new char[capacity]);
        shortTokenChunk = null;
        try { return ReadToken(first, offset, firstChunk); }
        finally
        {
            firstChunk.Characters.AsSpan(0, firstChunk.Count).Clear();
            firstChunk.Count = 0;
            firstChunk.Next = null;
            shortTokenChunk = firstChunk;
        }
    }

    private TokenChunk? shortTokenChunk;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Token ReadToken(char first, long offset, TokenChunk firstChunk)
    {
        var current = firstChunk;
        budget.Work(1, offset);
        current.Characters[current.Count++] = first;
        var length = 1;
        while (position < End)
        {
            int room = Math.Min(current.Characters.Length - current.Count, budget.Limits.MaxTokenBytes - length);
            int copied = CopyBufferedTokenTail(current.Characters.AsSpan(current.Count, room), offset);
            if (copied > 0)
            {
                current.Count += copied;
                length += copied;
                continue;
            }
            if (White(At(position)) || Delimiter(At(position))) break;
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
        budget.CheckBuffered(offset);
        budget.Storage(24 + length * 2L, offset);
        if (firstChunk.Next is null && PdfSyntaxAtoms.TryGet(firstChunk.Characters.AsSpan(0, length), out var known))
        {
            budget.Work(length, offset);
            budget.CheckBuffered(offset);
            return new(known!, offset);
        }
        var text = string.Create(length, (Chunks: firstChunk, Budget: budget, Offset: offset),
            static (destination, state) =>
            {
                var written = 0;
                for (TokenChunk? chunk = state.Chunks; chunk is not null; chunk = chunk.Next)
                {
                    state.Budget.Work(chunk.Count, state.Offset);
                    chunk.Characters.AsSpan(0, chunk.Count).CopyTo(destination.Slice(written, chunk.Count));
                    state.Budget.CheckBuffered(state.Offset);
                    written += chunk.Count;
                }
            });
        return new(text, offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool CanUseBufferedRange(long offset)
        => SecurityWindow is null && budget.SecurityDictionaryStart is null &&
            budget.AssetEncoded is null && budget.ActiveRecoveryScan is null &&
            offset >= bufferStart && offset < bufferStart + bufferCount &&
            (budget.Source.GetType() == typeof(MemoryStream) || budget.Source.GetType() == typeof(FileStream));

    internal int SkipBufferedJpegData(long offset, int remaining)
    {
        if (remaining < 8 || budget.OperationName != "Open" || !CanUseBufferedRange(offset)) return 0;
        int start = (int)(offset - bufferStart);
        int size = Math.Min(1024, Math.Min(remaining, bufferCount - start));
        int marker = buffer.AsSpan(start, size).IndexOf((byte)0xff);
        int count = marker < 0 ? size : marker;
        // Retain both the JPEG byte charge and the source visit. Fall back
        // near a limit so the byte reader reports the precise failing offset.
        return count >= 8 && budget.TryWorkWithinLimits(2L * count, offset) ? count : 0;
    }

    internal int CopyBufferedFontBytes(long offset, Span<byte> destination)
    {
        if (!CanUseBufferedRange(offset)) return 0;
        int start = (int)(offset - bufferStart);
        int count = Math.Min(destination.Length, bufferCount - start);
        // Each raw byte incurs the lease read, lexer visit and destination write.
        if (count < 8 || !budget.TryWorkWithinLimits(3L * count, offset)) return 0;
        buffer.AsSpan(start, count).CopyTo(destination);
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int CopyBufferedTokenTail(Span<char> destination, long origin)
    {
        if (destination.Length < 2 || !CanUseBufferedRange(position)) return 0;
        int start = (int)(position - bufferStart);
        int maximum = (int)Math.Min(End - position, Math.Min(destination.Length, bufferCount - start));
        var data = buffer.AsSpan(start, maximum);
        int count = 0;
        while (count < data.Length && !White(data[count]) && !Delimiter(data[count])) count++;
        // Match the work of the three byte visits and character copy per byte.
        if (count < 2 || !budget.TryWorkWithinLimits(4L * count, origin)) return 0;
        for (int i = 0; i < count; i++) destination[i] = (char)data[i];
        position += count;
        return count;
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
        budget.CheckBuffered(offset);
        budget.Storage(64 + capacity * 2L, offset); // Node/array headers and actual capacity.
        return new(new char[capacity]);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
