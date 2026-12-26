namespace OpenNetPdf;

internal interface IAsyncValueTokens
{
    long Position { get; }
    long Origin { get; }
    ValueTask<PdfLexer.Token> NextAsync();
    ValueTask<PdfLexer.Token> PeekAsync();
    void Push(PdfLexer.Token token);
    ValueTask<byte[]> ReadTextAsync(long offset, bool hex);
}

internal sealed partial class BlankPageParser
{
    private AsyncObjectBody? activeObjectBody;
    private interface IAsyncDecodedInput { ValueTask<int> ReadAsync(); }
    private readonly record struct AsyncByteStamp(Reference? Reference, int Occurrence, long Anchor, bool Raw,long DecodedPosition=0);
    private interface IAsyncProvenanceInput : IAsyncDecodedInput { AsyncByteStamp LastByte { get; } }
    // Four scalar stamps and three pending stamps, including source-local
    // decoded positions, fit the independently admitted384.
    private sealed class AsyncContentProvenance
    {
        internal AsyncByteStamp Cached, Consumed, TokenStart, StringStart;
        internal readonly AsyncByteStamp[] Pending = new AsyncByteStamp[3];
        internal bool StringActive, Mixed, TokenActive, TokenMixed;
        internal void Clear()
        { Cached = Consumed = TokenStart = StringStart = default; System.Array.Clear(Pending); StringActive = Mixed = TokenActive = TokenMixed = false; }
    }
    private sealed class AsyncObjectBody(BlankPageParser parser) : IAsyncDecodedInput
    {
        private BlankPageParser? owner = parser;
        internal AsyncRawVectorLease? Lease;
        private long consumed;
        private bool closed;
        ValueTask<int> IAsyncDecodedInput.ReadAsync() => ReadAsync();
        internal async ValueTask<int> ReadAsync()
        {
            var current = owner!; var lease = Lease!;
            AsyncFlate? flate = null; AsyncAsciiHex? hex = null;
            AsyncAscii85? base85 = null; AsyncAsciiChain? chain = null;
            current.budget.Storage(512);
            try
            {
                flate = lease.Flate; hex = lease.Hex; base85 = lease.Base85; chain = lease.Chain;
                if (flate is not null) return await flate.ReadByteAsync().ConfigureAwait(false);
                if (hex is not null) return await hex.ReadByteAsync().ConfigureAwait(false);
                if (base85 is not null) return await base85.ReadByteAsync().ConfigureAwait(false);
                if (chain is not null) return await chain.ReadByteAsync().ConfigureAwait(false);
                if (consumed == lease.Length) return -1;
                var value = await current.asyncLexer!.AtAsync(lease.Start + consumed).ConfigureAwait(false);
                if (value < 0) throw current.budget.Malformed(lease.Start);
                current.budget.Work(1, lease.Start); consumed++; return value;
            }
            finally
            {
                flate = null; hex = null; base85 = null; chain = null; lease = null!;
                current.budget.ReleaseStorage(512); current = null!;
            }
        }
        internal async ValueTask FinishAsync()
        {
            var lease = Lease!;
            try
            {
                if (lease.Flate is { } flate)
                {
                    lease.Flate = null;
                    try { await flate.CloseAsync(false).ConfigureAwait(false); }
                    finally { flate = null!; }
                }
                if (lease.Chain is { } chain)
                {
                    lease.Chain = null;
                    try { await chain.CloseAsync(false).ConfigureAwait(false); }
                    finally { chain = null!; }
                }
                lease.CompleteDecoder();
                await lease.SealAsync().ConfigureAwait(false);
                Lease = null;
            }
            finally { lease = null!; }
        }
        internal async ValueTask CloseAsync(bool abandoning, Exception? primary = null)
        {
            if (closed) return;
            closed = true;
            var current = owner!; owner = null; var lease = Lease; Lease = null;
            try { if (lease is not null) await lease.CloseAsync(abandoning, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally { lease = null; current.budget.ReleaseStorage(128); current.budget.ReleaseStorage(2048); current = null!; }
        }
    }

    // Scalar cursor/three-token lookahead/chunk owners live in adapter4096.
    private sealed class AsyncObjectTokens(ReaderBudget budget, IAsyncDecodedInput body, long origin,
        bool contentProvenance = false) : IAsyncValueTokens
    {
        private IAsyncDecodedInput? body = body;
        private bool replayFrozen;
        private AsyncContentProvenance? provenance = contentProvenance ? new() : null;
        private readonly Stack<PdfLexer.Token> pending = new(3);
        private int cached = -2;
        public long Position { get; private set; }
        public long Origin => provenance?.TokenStart.Anchor ?? origin;
        private long DiagnosticOrigin => provenance?.TokenStart.Anchor ?? origin;
        internal long End = long.MaxValue;
        internal void Clear() { pending.Clear(); cached = -2; body = null; provenance?.Clear(); provenance = null; }
        internal AsyncByteStamp TokenStamp => provenance?.TokenStart ?? default;
        internal bool HasContentProvenance => provenance is not null;
        internal bool TokenHasRawOffsets => provenance?.TokenStart.Raw ?? false;
        internal TextSource? TextProvenance()
        {
            if (provenance is not { } state) return null;
            budget.Storage(64, state.StringStart.Anchor);
            return new(state.Mixed ? null : state.StringStart.Reference?.Object,
                state.Mixed ? null : state.StringStart.Reference?.Generation,
                state.Mixed ? null : state.StringStart.Anchor, state.Mixed);
        }
        private PdfLexer.Token Token(string text)
        {
            if (provenance is not { } state) return new(text, origin);
            if (state.TokenMixed) state.TokenStart = state.TokenStart with { Raw = false };
            state.TokenActive = false;
            return new(text, state.TokenStart.Anchor, state.TokenStart.Reference?.Object, state.TokenStart.Reference?.Generation);
        }
        internal bool ReadsFrom(IAsyncDecodedInput input) => ReferenceEquals(body, input);
        internal void FreezeReplay() { if (replayFrozen) throw budget.Malformed(DiagnosticOrigin); replayFrozen = true; }
        internal void ResumeReplay(long position)
        { if (!replayFrozen || Position != position) throw budget.Malformed(DiagnosticOrigin); replayFrozen = false; }
        private void CheckReplay() { if (replayFrozen) throw budget.Malformed(DiagnosticOrigin); }
        private static bool White(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool Delimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
        internal async ValueTask<int> PeekByteAsync(bool beyondBoundary = false)
        {
            CheckReplay();
            budget.Storage(512, DiagnosticOrigin);
            try
            {
                budget.Work(1, DiagnosticOrigin);
                if (!beyondBoundary && Position >= End) return -1;
                if (cached == -2)
                {
                    cached = await body!.ReadAsync().ConfigureAwait(false);
                    if (cached >= 0 && provenance is { } state) state.Cached = ((IAsyncProvenanceInput)body).LastByte;
                }
                return cached;
            }
            finally { budget.ReleaseStorage(512); }
        }
        internal async ValueTask<int> TakeAsync()
        {
            budget.Storage(512, DiagnosticOrigin);
            try
            {
                var value = await PeekByteAsync().ConfigureAwait(false);
                if (value >= 0)
                {
                    if (Position == long.MaxValue) throw budget.Malformed(DiagnosticOrigin);
                    if (provenance is { } state)
                    {
                        state.Consumed = state.Cached;
                        if (state.TokenActive && state.Consumed.Occurrence != state.TokenStart.Occurrence) state.TokenMixed = true;
                        if (state.StringActive && state.Consumed.Occurrence != state.StringStart.Occurrence) state.Mixed = true;
                    }
                    Position++; cached = -2;
                }
                return value;
            }
            finally { budget.ReleaseStorage(512); }
        }
        internal async ValueTask SkipUnparsedObjectBytesAsync(long end)
        {
            while (Position < end)
            {
                CheckReplay();
                if (cached == -2 && body is AsyncObjectBody { Lease.Flate: { } flate })
                {
                    int count = flate.SkipBufferedObjectBytes(end - Position);
                    if (count > 0)
                    {
                        Position += count;
                        continue;
                    }
                }
                if (await TakeAsync().ConfigureAwait(false) < 0) return;
            }
        }

        public void Push(PdfLexer.Token token)
            => PushWithStamp(token, TokenStamp);
        internal void PushWithStamp(PdfLexer.Token token, AsyncByteStamp stamp)
        {
            CheckReplay();
            if (pending.Count >= 3) throw budget.Malformed(DiagnosticOrigin);
            if (provenance is { } state) state.Pending[pending.Count] = stamp;
            pending.Push(token);
        }
        public async ValueTask<PdfLexer.Token> PeekAsync()
        {
            budget.Storage(512, DiagnosticOrigin);
            try { var token = await NextAsync().ConfigureAwait(false); Push(token); return token; }
            finally { budget.ReleaseStorage(512); }
        }
        private sealed class Chunk(int capacity)
        {
            internal char[] Characters = new char[capacity];
            internal int Count;
            internal Chunk? Next;
        }
        private Chunk? shortTokenChunk;
        private Chunk Allocate(int capacity)
        {
            budget.Storage(80L + 2L * capacity, DiagnosticOrigin); return new(capacity);
        }
        public async ValueTask<PdfLexer.Token> NextAsync()
        {
            CheckReplay();
            budget.Storage(512, DiagnosticOrigin);
            Chunk? head = null, tail = null;
            try
            {
                budget.Work(1, DiagnosticOrigin);
                if (pending.TryPop(out var saved))
                {
                    if (provenance is { } state) { state.TokenStart = state.Pending[pending.Count]; state.Pending[pending.Count] = default; }
                    return saved;
                }
                while (true)
                {
                    while (White(await PeekByteAsync().ConfigureAwait(false))) await TakeAsync().ConfigureAwait(false);
                    if (await PeekByteAsync().ConfigureAwait(false) != '%') break;
                    while (await PeekByteAsync().ConfigureAwait(false) is >= 0 and not (10 or 13)) await TakeAsync().ConfigureAwait(false);
                }
                if (await PeekByteAsync().ConfigureAwait(false) < 0) return new("", origin);
                budget.Storage(64, DiagnosticOrigin);
                var first = await TakeAsync().ConfigureAwait(false);
                if (provenance is { } source)
                { source.TokenStart = source.Consumed; source.TokenActive = true; source.TokenMixed = false; }
                if (first is '[' or ']' or '(' or ')') return Token(PdfSyntaxAtoms.Delimiter(first));
                if (first is '<' or '>')
                {
                    if (await PeekByteAsync().ConfigureAwait(false) == first)
                    { await TakeAsync().ConfigureAwait(false); return Token(first == '<' ? "<<" : ">>"); }
                    return Token(PdfSyntaxAtoms.Delimiter(first));
                }
                var capacity = Math.Min(32, budget.Limits.MaxTokenBytes);
                budget.Storage(80L + capacity * 2L, DiagnosticOrigin);
                head = shortTokenChunk ?? new Chunk(capacity);
                shortTokenChunk = null;
                tail = head;
                tail.Characters[tail.Count++] = (char)first; var length = 1;
                while (true)
                {
                    var next = await PeekByteAsync().ConfigureAwait(false);
                    if (next < 0 || White(next) || Delimiter(next)) break;
                    if (length >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", DiagnosticOrigin);
                    if (tail.Count == tail.Characters.Length)
                    { tail.Next = Allocate(Math.Min(1024, budget.Limits.MaxTokenBytes - length)); tail = tail.Next; }
                    budget.Work(1, DiagnosticOrigin); tail.Characters[tail.Count++] = (char)await TakeAsync().ConfigureAwait(false); length++;
                }
                if (Position == End)
                {
                    var next = await PeekByteAsync(beyondBoundary: true).ConfigureAwait(false);
                    if (next >= 0 && !White(next) && !Delimiter(next)) throw budget.Malformed(DiagnosticOrigin);
                }
                budget.Storage(24L + 2L * length, DiagnosticOrigin);
                if (head.Next is null && PdfSyntaxAtoms.TryGet(head.Characters.AsSpan(0, length), out var known))
                {
                    budget.Work(length, DiagnosticOrigin);
                    return Token(known!);
                }
                var text = string.Create(length, (Head: head, Budget: budget, Origin: DiagnosticOrigin), static (target, state) =>
                {
                    var written = 0;
                    for (var part = state.Head; part is not null; part = part.Next)
                    {
                        state.Budget.Work(part.Count, state.Origin);
                        part.Characters.AsSpan(0, part.Count).CopyTo(target.Slice(written, part.Count)); written += part.Count;
                    }
                });
                return Token(text);
            }
            finally
            {
                if (provenance is { } source) source.TokenActive = false;
                if (head is not null)
                {
                    head.Characters.AsSpan(0, head.Count).Clear();
                    head.Count = 0;
                    head.Next = null;
                    shortTokenChunk = head;
                }
                head = tail = null;
                budget.ReleaseStorage(512);
            }
        }
        private PdfTextReader.ForwardBytes? textBuffer;

        public async ValueTask<byte[]> ReadTextAsync(long offset, bool hex)
        {
            var (bytes, _, _) = await ReadTextCoreAsync(hex, codeOnly: false).ConfigureAwait(false);
            return bytes!;
        }

        internal async ValueTask<(byte[]? Bytes, int Length, int Code)> ReadTextCoreAsync(bool hex, bool codeOnly)
        {
            budget.Storage(512, DiagnosticOrigin);
            PdfTextReader.ForwardBytes? output = null;
            try
            {
                if (provenance is { } state)
                { state.StringStart = state.TokenStart; state.Mixed = false; state.StringActive = true; }
                output = textBuffer ?? new PdfTextReader.ForwardBytes(budget, DiagnosticOrigin);
                textBuffer = null;
                output.SetOrigin(DiagnosticOrigin);
                var start = Position - 1; var depth = 1; var high = -1;
                while (true)
                {
                    var value = await TextTakeAsync(start).ConfigureAwait(false);
                    if (hex)
                    {
                        if (value == '>') { if (high >= 0) Emit(high << 4); return output.Finish(codeOnly); }
                        if (White(value)) continue;
                        var digit = value is >= '0' and <= '9' ? value - '0' : value is >= 'A' and <= 'F' ? value - 'A' + 10
                            : value is >= 'a' and <= 'f' ? value - 'a' + 10 : throw budget.Malformed(DiagnosticOrigin);
                        budget.Work(1, DiagnosticOrigin);
                        if (high < 0) high = digit; else { Emit((high << 4) | digit); high = -1; }
                        continue;
                    }
                    if (value == '(')
                    { if (depth >= Math.Min(64, budget.Limits.MaxDirectNesting)) throw budget.Limit("MaxDirectNesting", DiagnosticOrigin); depth++; }
                    else if (value == ')') { if (--depth == 0) return output.Finish(codeOnly); }
                    else if (value == 92)
                    {
                        value = await TextTakeAsync(start).ConfigureAwait(false);
                        if (value is 10 or 13)
                        {
                            if (value == 13 && await TextPeekAsync(start).ConfigureAwait(false) == 10) await TextTakeAsync(start).ConfigureAwait(false);
                            continue;
                        }
                        if (value is >= '0' and <= '7')
                        {
                            var octal = value - '0';
                            for (var i = 1; i < 3; i++)
                            {
                                var next = await TextPeekAsync(start).ConfigureAwait(false);
                                if (next is not (>= '0' and <= '7')) break;
                                octal = octal * 8 + await TextTakeAsync(start).ConfigureAwait(false) - '0';
                            }
                            value = octal & 255;
                        }
                        else value = value switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => value };
                    }
                    else if (value == 13)
                    {
                        if (await TextPeekAsync(start).ConfigureAwait(false) == 10) await TextTakeAsync(start).ConfigureAwait(false);
                        value = 10;
                    }
                    Emit(value);
                }
                void Emit(int value) { budget.Work(1, DiagnosticOrigin); output.Add((byte)value); }
            }
            finally
            {
                if (provenance is { } state) state.StringActive = false;
                try
                {
                    if (output is not null)
                    {
                        output.Release();
                        textBuffer = output;
                    }
                }
                finally { output = null; budget.ReleaseStorage(512); }
            }
        }
        private ValueTask<int> TextPeekAsync(long start)
        {
            if (Position - start >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", DiagnosticOrigin);
            return PeekByteAsync();
        }
        private async ValueTask<int> TextTakeAsync(long start)
        {
            budget.Storage(512, DiagnosticOrigin);
            try
            {
                if (Position - start >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", DiagnosticOrigin);
                var value = await TakeAsync().ConfigureAwait(false);
                if (value < 0) throw budget.Malformed(DiagnosticOrigin); return value;
            }
            finally { budget.ReleaseStorage(512); }
        }
    }
}
