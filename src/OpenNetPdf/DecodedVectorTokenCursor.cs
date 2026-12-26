namespace OpenNetPdf;

// Shared controlled token assembly over private forward decoded bytes; no extra instance.
internal abstract class DecodedVectorTokenCursor : IVectorTokenCursor
{
    protected readonly ReaderBudget budget;
    protected readonly long origin;
    protected DecodedVectorTokenCursor(ReaderBudget budget, long origin) { this.budget = budget; this.origin = origin; }
    public bool HasSourceOffsets => false;
    protected abstract int Peek();
    protected abstract int Take();
    // Binary consumers retain the same charged consumption/completion path, without tokens.
    private long binaryPosition;
    internal int ReadByte()
    {int value=Take();if(value>=0){if(binaryPosition==long.MaxValue)throw budget.Malformed(origin);binaryPosition++;}return value;}
    internal virtual long SourceDecodedPosition=>binaryPosition;
    internal abstract long Accepted { get; }
    internal abstract void SetLifetimeAllowance(long allowance);
    private long lifetimeDebited;
    internal virtual long DebitAccepted()
    {
        var amount = Accepted - lifetimeDebited;
        lifetimeDebited = Accepted;
        return amount;
    }
    internal virtual (long? Object, int? Generation, long Anchor) Provenance => (null, null, origin);
    protected static bool White(int c) => c is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(int c) => c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
    private sealed class Chunk(char[] characters)
    {
        internal readonly char[] Characters = characters;
        internal int Count;
        internal Chunk? Next;
    }
    private Chunk Allocate(int capacity)
    {
        budget.Check(origin); budget.Storage(80L + capacity * 2L, origin);
        return new Chunk(new char[capacity]);
    }

    public PdfLexer.Token Next()
    {
        while (true)
        {
            while (White(Peek())) Take();
            if (Peek() != '%') break;
            while (Peek() >= 0 && Peek() is not (10 or 13)) Take();
        }
        if (Peek() < 0) return new("", origin);
        budget.Work(1, origin); budget.Storage(64, origin);
        var first = Take();
        if (Delimiter(first)) return new(((char)first).ToString(), origin);
        var head = Allocate(Math.Min(32, budget.Limits.MaxTokenBytes));
        var chunk = head;
        budget.Work(1, origin); chunk.Characters[chunk.Count++] = (char)first;
        var length = 1;
        while (Peek() >= 0 && !White(Peek()) && !Delimiter(Peek()))
        {
            if (length >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", origin);
            if (chunk.Count == chunk.Characters.Length)
            {
                chunk.Next = Allocate(Math.Min(1024, budget.Limits.MaxTokenBytes - length));
                chunk = chunk.Next;
            }
            var value = Take(); budget.Work(1, origin);
            chunk.Characters[chunk.Count++] = (char)value; length++;
        }
        budget.Check(origin); budget.Storage(24L + length * 2L, origin);
        var text = string.Create(length, (head, budget, origin), static (target, state) =>
        {
            var written = 0;
            for (Chunk? part = state.head; part is not null; part = part.Next)
            {
                state.budget.Work(part.Count, state.origin);
                part.Characters.AsSpan(0, part.Count).CopyTo(target[written..]);
                state.budget.Check(state.origin); written += part.Count;
            }
        });
        return new(text, origin);
    }

}
