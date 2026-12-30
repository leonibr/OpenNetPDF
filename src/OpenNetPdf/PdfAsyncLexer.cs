using System.Buffers;

namespace OpenNetPdf;

// One bounded random-access buffer; no synchronous source read or parser replay.
internal sealed class PdfAsyncLexer : IAsyncValueTokens
{
    private readonly ReaderBudget budget;
    private byte[]? buffer;
    private readonly Stack<PdfLexer.Token> pending = new(3);
    private long bufferStart = -1;
    private int bufferCount;
    private bool replayBuffers;
    // Only the reader holding the session guard can borrow this raw input block.
    internal PdfAsyncLexer? PageSource { private get; set; }

    // Replay alternates between frame boundaries and the content cursor. Split
    // the existing rental only when this access pattern actually occurs.
    internal void UseReplayBuffers()
    {
        if (replayBuffers) return;
        replayBuffers = true;
        bufferCount = Math.Min(bufferCount, 2048);
    }
    private long previousStart = -1;
    private int previousCount, slot;
    private bool filling;
    private long position;
    internal PdfSecurityStreamWindow? SecurityWindow;
    internal long End { get; set; }
    internal long Position
    {
        get => position;
        set { if (value < 0 || value > budget.Length) throw budget.Malformed(value); position = value; pending.Clear(); }
    }
    internal PdfAsyncLexer(ReaderBudget budget)
    {
        this.budget = budget;
        End = budget.Length;
        buffer = ArrayPool<byte>.Shared.Rent(4096);
    }
    long IAsyncValueTokens.Position => Position;
    long IAsyncValueTokens.Origin => Position;
    ValueTask<PdfLexer.Token> IAsyncValueTokens.NextAsync() => NextAsync();
    ValueTask<PdfLexer.Token> IAsyncValueTokens.PeekAsync() => PeekAsync();
    void IAsyncValueTokens.Push(PdfLexer.Token token) => Push(token);
    ValueTask<byte[]> IAsyncValueTokens.ReadTextAsync(long offset, bool hex) => ReadTextAsync(offset, hex);
    internal void Clear()
    {
        if (buffer is { } retired)
        {
            buffer = null;
            ArrayPool<byte>.Shared.Return(retired, clearArray: true);
        }
        PageSource = null;
        pending.Clear(); bufferStart = -1; bufferCount = 0;
    }

    internal ValueTask<int> AtAsync(long offset)
    {
        if (offset < 0 || offset >= budget.Length) return ValueTask.FromResult(-1);
        budget.SecurityEncodedOffset(offset);
        for (var window = SecurityWindow; window is not null; window = window.Previous)
            if (window.TryRead(offset, out var plain)) { budget.Work(1, window.Start); return ValueTask.FromResult(plain); }
        budget.AssetEncoded?.Invoke(1);
        budget.ScanByte(offset);
        budget.Work(1, offset);
        if (offset >= bufferStart && offset < bufferStart + bufferCount)
            return ValueTask.FromResult((int)buffer![slot + (int)(offset - bufferStart)]);
        if (filling) throw new InvalidOperationException("Overlapping source refill.");
        budget.Storage(2560, offset); // 2048 refill plus512 live helper continuation.
        filling = true;
        return RefillAsync(offset);
    }

    // Bulk readers reuse admitted bytes from a normal source refill. Observers
    // and caller-defined streams stay on the individual byte path.
    private bool CanUseBufferedRange(long offset)
        => SecurityWindow is null && budget.SecurityDictionaryStart is null &&
            budget.AssetEncoded is null && budget.ActiveRecoveryScan is null &&
            offset >= bufferStart && offset < bufferStart + bufferCount &&
            (budget.Source.GetType() == typeof(MemoryStream) || budget.Source.GetType() == typeof(FileStream));

    internal int CopyMeteredBufferedBytes(long offset, Span<byte> destination, int workPerByte = 2)
    {
        if (!CanUseBufferedRange(offset)) return 0;
        int start = (int)(offset - bufferStart);
        int count = Math.Min(destination.Length, bufferCount - start);
        if (count < 8) return 0;
        if (!budget.TryWorkWithinLimits((long)workPerByte * count, offset)) return 0;
        buffer!.AsSpan(slot + start, count).CopyTo(destination);
        return count;
    }

    internal int SkipBufferedJpegData(long origin, long offset, int remaining)
    {
        if (remaining < 8 || !CanUseBufferedRange(offset)) return 0;
        int start = (int)(offset - bufferStart);
        int size = Math.Min(remaining, bufferCount - start);
        int marker = buffer!.AsSpan(slot + start, size).IndexOf((byte)0xff);
        int count = marker < 0 ? size : marker;
        if (count < 8) return 0;
        // Preserve the byte reader's temporary storage and both work charges.
        // Fall back near a work limit to preserve the scalar failing offset.
        budget.Storage(512, origin);
        try { return budget.TryWorkWithinLimits(2L * count, offset) ? count : 0; }
        finally { budget.ReleaseStorage(512); }
    }

    private int CopyBufferedTokenTail(Span<char> destination, long origin)
    {
        if (destination.Length < 2 || !CanUseBufferedRange(position)) return 0;
        int start = (int)(position - bufferStart);
        int maximum = (int)Math.Min(End - position, Math.Min(destination.Length, bufferCount - start));
        var data = buffer!.AsSpan(slot + start, maximum);
        int count = 0;
        while (count < data.Length && !White(data[count]) && !Delimiter(data[count])) count++;
        // Each character incurs three byte visits and one character copy.
        if (count < 2 || !budget.TryWorkWithinLimits(4L * count, origin)) return 0;
        for (int i = 0; i < count; i++) destination[i] = (char)data[i];
        position += count;
        return count;
    }

    private async ValueTask<int> RefillAsync(long offset)
    {
        try
        {
            budget.Check(offset);
            int block = replayBuffers ? 2048 : 4096;
            var start = offset / block * block;
            if (replayBuffers)
            {
                (previousStart, bufferStart) = (bufferStart, previousStart);
                (previousCount, bufferCount) = (bufferCount, previousCount);
                slot = block - slot;
                if (offset >= bufferStart && offset < bufferStart + bufferCount)
                    return buffer![slot + (int)(offset - bufferStart)];
            }
            if (PageSource is { } source && source.bufferStart == start && offset < start + source.bufferCount)
            {
                bufferStart = start;
                bufferCount = Math.Min(block, source.bufferCount);
                source.buffer!.AsSpan(source.slot, bufferCount).CopyTo(buffer!.AsSpan(slot));
                return buffer![slot + (int)(offset - start)];
            }
            bufferStart = -1; bufferCount = 0;
            budget.Source.Seek(start, SeekOrigin.Begin);
            budget.Check(start);
            var desired = (int)Math.Min(block, budget.Length - start);
            var filled = 0;
            while (filled < desired)
            {
                budget.Check(start + filled);
                var count = await budget.Source.ReadAsync(buffer!.AsMemory(slot + filled, desired - filled), budget.Token).ConfigureAwait(false);
                budget.Check(start + filled);
                if (count < 0 || count > desired - filled) throw new IOException("Source returned an invalid read count.");
                if (count == 0) throw budget.Malformed(start + filled);
                filled += count;
            }
            budget.Check(offset);
            bufferStart = start; bufferCount = filled;
            return buffer![slot + (int)(offset - start)];
        }
        finally { filling = false; budget.ReleaseStorage(2560); }
    }

    internal async ValueTask<long> FindBackwardAsync(string marker, long before)
    {
        budget.Storage(512);
        try
        {
            for (var candidate = before - marker.Length; candidate >= 0; candidate--)
            {
                var matches = true;
                for (var i = 0; i < marker.Length; i++)
                    if (await AtAsync(candidate + i).ConfigureAwait(false) != marker[i]) { matches = false; break; }
                if (!matches) continue;
                var lineStart = true;
                for (var previous = candidate - 1; previous >= 0; previous--)
                {
                    var value = await AtAsync(previous).ConfigureAwait(false);
                    if (value is 10 or 13) break;
                    if (!White(value)) { lineStart = false; break; }
                }
                if (lineStart) return candidate;
            }
            throw budget.Malformed();
        }
        finally { budget.ReleaseStorage(512); }
    }

    internal async ValueTask ReadAsync(byte[] bytes)
    {
        budget.Storage(512);
        try
        {
            if (position > End - bytes.Length) throw budget.Malformed(position);
            for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)await AtAsync(position++).ConfigureAwait(false);
        }
        finally { bytes = null!; budget.ReleaseStorage(512); }
    }

    internal async ValueTask LineEndAsync()
    {
        budget.Storage(512);
        try
        {
            if (pending.Count != 0) throw budget.Malformed(position);
            while (position < End && await AtAsync(position).ConfigureAwait(false) is 32 or 9) position++;
            var first = position < End ? await AtAsync(position++).ConfigureAwait(false) : -1;
            if (first is not (10 or 13)) throw budget.Malformed(position);
            if (first == 13 && position < End && await AtAsync(position).ConfigureAwait(false) == 10) position++;
        }
        finally { budget.ReleaseStorage(512); }
    }

    internal void Push(PdfLexer.Token token)
    {
        if (pending.Count >= 3) throw budget.Malformed(token.Offset);
        pending.Push(token);
    }
    internal async ValueTask<PdfLexer.Token> PeekAsync()
    {
        budget.Storage(512);
        try { var token = await NextAsync().ConfigureAwait(false); Push(token); return token; }
        finally { budget.ReleaseStorage(512); }
    }
    private sealed class TokenChunk(char[] characters)
    {
        internal readonly char[] Characters = characters;
        internal int Count;
        internal TokenChunk? Next;
    }
    private TokenChunk? shortTokenChunk;
    private TokenChunk AllocateChunk(int capacity, long offset)
    {
        budget.CheckBuffered(offset); budget.Storage(64 + capacity * 2L, offset);
        return new(new char[capacity]);
    }

    internal async ValueTask<PdfLexer.Token> NextAsync()
    {
        budget.Storage(512);
        TokenChunk? firstChunk = null, current = null;
        try
        {
            if (pending.TryPop(out var saved)) return saved;
            await SkipTriviaAsync().ConfigureAwait(false);
            var offset = position;
            if (position >= End) return new("", offset);
            budget.Work(1, offset); budget.Storage(64, offset);
            var first = (char)await AtAsync(position++).ConfigureAwait(false);
            if (first is '[' or ']' or '(' or ')') return new(PdfSyntaxAtoms.Delimiter(first), offset);
            if (first is '<' or '>')
            {
                if (position < End && await AtAsync(position).ConfigureAwait(false) == first)
                { position++; return new(first == '<' ? "<<" : ">>", offset); }
                return new(PdfSyntaxAtoms.Delimiter(first), offset);
            }
            var capacity = Math.Min(32, budget.Limits.MaxTokenBytes);
            budget.CheckBuffered(offset); budget.Storage(64 + capacity * 2L, offset);
            firstChunk = shortTokenChunk ?? new TokenChunk(new char[capacity]);
            shortTokenChunk = null;
            current = firstChunk;
            budget.Work(1, offset); current.Characters[current.Count++] = first;
            var length = 1;
            while (position < End)
            {
                var room = Math.Min(current.Characters.Length - current.Count, budget.Limits.MaxTokenBytes - length);
                var copied = CopyBufferedTokenTail(current.Characters.AsSpan(current.Count, room), offset);
                if (copied > 0)
                {
                    current.Count += copied;
                    length += copied;
                    continue;
                }
                var next = await AtAsync(position).ConfigureAwait(false);
                if (White(next)) break;
                // Preserve the second byte-visit of the current token delimiter test.
                if (Delimiter(await AtAsync(position).ConfigureAwait(false))) break;
                if (length >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset);
                if (current.Count == current.Characters.Length)
                { current.Next = AllocateChunk(Math.Min(1024, budget.Limits.MaxTokenBytes - length), offset); current = current.Next; }
                var character = (char)await AtAsync(position++).ConfigureAwait(false);
                budget.Work(1, offset); current.Characters[current.Count++] = character; length++;
            }
            budget.CheckBuffered(offset); budget.Storage(24 + length * 2L, offset);
            if (firstChunk.Next is null && PdfSyntaxAtoms.TryGet(firstChunk.Characters.AsSpan(0, length), out var known))
            {
                budget.Work(length, offset);
                budget.CheckBuffered(offset);
                return new(known!, offset);
            }
            var text = string.Create(length, (Chunks: firstChunk, Budget: budget, Offset: offset), static (destination, state) =>
            {
                var written = 0;
                for (var chunk = state.Chunks; chunk is not null; chunk = chunk.Next)
                {
                    state.Budget.Work(chunk.Count, state.Offset);
                    chunk.Characters.AsSpan(0, chunk.Count).CopyTo(destination.Slice(written, chunk.Count));
                    state.Budget.CheckBuffered(state.Offset); written += chunk.Count;
                }
            });
            return new(text, offset);
        }
        finally
        {
            if (firstChunk is not null)
            {
                firstChunk.Characters.AsSpan(0, firstChunk.Count).Clear();
                firstChunk.Count = 0;
                firstChunk.Next = null;
                shortTokenChunk = firstChunk;
            }
            firstChunk = current = null;
            budget.ReleaseStorage(512);
        }
    }

    private async ValueTask SkipTriviaAsync()
    {
        budget.Storage(512);
        try
        {
            while (position < End)
            {
                var value = await AtAsync(position).ConfigureAwait(false);
                if (White(value)) { position++; continue; }
                if (value != '%') break;
                while (position < End && await AtAsync(position).ConfigureAwait(false) is not (10 or 13)) position++;
            }
        }
        finally { budget.ReleaseStorage(512); }
    }

    internal async ValueTask<byte[]> ReadTextAsync(long offset, bool hex)
    {
        budget.Storage(512);
        byte[]? bytes = null;
        long ownedStorage = 0; var transferred = false;
        try
        {
            var start = position;
            var count = await ScanTextAsync(offset, hex, null).ConfigureAwait(false);
            budget.AdmitInfoEncodedBytes(count, offset);
            budget.Storage(32L + count, offset); ownedStorage = 32L + count; bytes = new byte[count];
            position = start;
            var copied = await ScanTextAsync(offset, hex, bytes).ConfigureAwait(false);
            if (copied != count) throw budget.Malformed(offset);
            transferred = true; return bytes;
        }
        finally
        {
            if (!transferred)
            {
                if (budget.SecurityPlaintextCleanup && bytes is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                budget.ReleaseStorage(ownedStorage);
            }
            bytes = null; budget.ReleaseStorage(512);
        }
    }

    private ValueTask<int> TakeTextAsync(long start, long offset)
    {
        if (position - start >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset);
        return AtAsync(position++);
    }
    private ValueTask<int> PeekTextAsync(long start, long offset)
    {
        if (position - start >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset);
        return AtAsync(position);
    }
    private async ValueTask<int> ScanTextAsync(long offset, bool hex, byte[]? destination)
    {
        budget.Storage(512);
        try
        {
            var start = position - 1; var count = 0; var depth = 1; var high = -1;
            while (position < End)
            {
                var value = await TakeTextAsync(start, offset).ConfigureAwait(false);
                if (value < 0) throw budget.Malformed(offset);
                if (hex)
                {
                    if (value == '>') { if (high >= 0) count = EmitTextValue(high << 4, offset, destination, count); return count; }
                    if (White(value)) continue;
                    var digit = value is >= '0' and <= '9' ? value - '0' : value is >= 'A' and <= 'F' ? value - 'A' + 10
                        : value is >= 'a' and <= 'f' ? value - 'a' + 10 : throw budget.Malformed(position - 1);
                    budget.Work(1, position - 1);
                    if (high < 0) high = digit; else { count = EmitTextValue((high << 4) | digit, offset, destination, count); high = -1; }
                    continue;
                }
                if (value == '(')
                { if (depth >= Math.Min(64, budget.Limits.MaxDirectNesting)) throw budget.Limit("MaxDirectNesting", offset); depth++; }
                else if (value == ')') { if (--depth == 0) return count; }
                else if (value == '\\')
                {
                    if (position >= End) throw budget.Malformed(offset);
                    value = await TakeTextAsync(start, offset).ConfigureAwait(false);
                    if (value < 0) throw budget.Malformed(offset);
                    if (value is 10 or 13)
                    {
                        if (value == 13 && position < End && await PeekTextAsync(start, offset).ConfigureAwait(false) == 10)
                            await TakeTextAsync(start, offset).ConfigureAwait(false);
                        continue;
                    }
                    if (value is >= '0' and <= '7')
                    {
                        var octal = value - '0';
                        for (var i = 1; i < 3 && position < End; i++)
                        {
                            var next = await PeekTextAsync(start, offset).ConfigureAwait(false);
                            if (next is not (>= '0' and <= '7')) break;
                            octal = octal * 8 + await TakeTextAsync(start, offset).ConfigureAwait(false) - '0';
                        }
                        value = octal & 255;
                    }
                    else value = value switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => value };
                }
                else if (value == 13)
                {
                    if (position < End && await PeekTextAsync(start, offset).ConfigureAwait(false) == 10)
                        await TakeTextAsync(start, offset).ConfigureAwait(false);
                    value = 10;
                }
                count = EmitTextValue(value, offset, destination, count);
            }
            throw budget.Malformed(offset);
        }
        finally { destination = null; budget.ReleaseStorage(512); }
    }
    private int EmitTextValue(int value, long offset, byte[]? destination, int count)
    {
        budget.Work(1, offset);
        if (destination is not null)
        { if (count >= destination.Length) throw budget.Malformed(offset); destination[count] = (byte)value; }
        return checked(count + 1);
    }
    private static bool White(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
}
