namespace PdfLibrary;

// Single native-free ASCIIHex stage. CoreCLR x64 fields/header <=96 admitted bytes;
// one cached output byte, no array, input-sized string or decoded spool.
internal sealed class AsciiHexContentCursor : DecodedVectorTokenCursor, IDisposable
{
    private readonly PdfLexer lexer;
    private readonly long length;
    private long lifetimeRemaining;
    private long consumed, accepted;
    private int cached = -1;
    private bool complete;
    private bool exactEnd;
    internal override long Accepted => accepted;
    internal override void SetLifetimeAllowance(long allowance) => lifetimeRemaining = allowance;
    internal AsciiHexContentCursor(ReaderBudget budget, PdfLexer lexer, long origin, long length, long lifetimeRemaining) : base(budget, origin)
    { this.lexer = lexer; this.length = length; this.lifetimeRemaining = lifetimeRemaining; }

    private int Input()
    {
        budget.Work(1, origin);
        if (consumed == length) return -1;
        var value = lexer.At(origin + consumed);
        consumed++;
        return value;
    }
    protected override int Peek()
    {
        budget.Work(1, origin);
        if (cached >= 0) return cached;
        if (complete) return -1;
        var high = -1;
        while (true)
        {
            var c = Input();
            budget.Work(1, origin);
            if (c < 0) throw budget.Malformed(origin);
            if (White(c)) continue;
            if (c == '>')
            {
                while (true)
                {
                    var trailing = Input();
                    budget.Work(1, origin);
                    if (trailing < 0) break;
                    if (!White(trailing)) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
                }
                complete = true;
                if (high < 0) return -1;
                return Output(high << 4);
            }
            budget.Work(1, origin);
            var nibble = c is >= '0' and <= '9' ? c - '0'
                : c is >= 'A' and <= 'F' ? c - 'A' + 10
                : c is >= 'a' and <= 'f' ? c - 'a' + 10 : -1;
            if (nibble < 0) throw budget.Malformed(origin);
            if (high < 0) high = nibble;
            else return Output((high << 4) | nibble);
        }
    }
    private int Output(int value)
    {
        budget.AttachmentProduced(accepted + 1, true, origin);
        budget.Work(1, origin);
        if (exactEnd) throw budget.Malformed(origin);
        if (accepted == budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
        if (accepted == lifetimeRemaining) throw budget.Limit("MaxLifetimeContentBytes", origin);
        budget.AcceptDecoded(1, origin);
        accepted++;
        return cached = value;
    }
    internal void RequireExactEnd()
    {
        budget.Work(1, origin);
        exactEnd = true;
        try { if (Peek() >= 0) throw budget.Malformed(origin); }
        finally { exactEnd = false; }
    }
    protected override int Take()
    {
        var value = Peek();
        if (value >= 0) { budget.Work(1, origin); cached = -1; }
        return value;
    }

    public void Dispose() { cached = -1; complete = true; }
}
