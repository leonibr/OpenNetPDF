namespace OpenNetPdf;

// CoreCLR x64 instance fields/header <=96 admitted bytes; fixed scalar tuple/output.
internal sealed class Ascii85ContentCursor : DecodedVectorTokenCursor, IDisposable
{
    private readonly PdfLexer lexer;
    private readonly long length;
    private long lifetimeRemaining;
    private long consumed, accepted;
    private uint pending;
    private int pendingCount, cached = -1;
    private bool complete;
    private bool exactEnd;
    internal override long Accepted => accepted;
    internal override void SetLifetimeAllowance(long allowance) => lifetimeRemaining = allowance;
    internal Ascii85ContentCursor(ReaderBudget budget, PdfLexer lexer, long origin, long length, long lifetimeRemaining)
        : base(budget, origin)
    { this.lexer = lexer; this.length = length; this.lifetimeRemaining = lifetimeRemaining; }

    private int Input()
    {
        budget.Work(1, origin);
        if (consumed == length) return -1;
        var value = lexer.At(origin + consumed); consumed++; return value;
    }
    protected override int Peek()
    {
        budget.Work(1, origin);
        if (cached >= 0) return cached;
        if (pendingCount > 0) return Output();
        if (complete) return -1;
        ulong tuple = 0;
        var digits = 0;
        while (true)
        {
            var c = Input();
            budget.Work(1, origin);
            if (c < 0) throw budget.Malformed(origin);
            if (White(c)) continue;
            if (c == '~')
            {
                do { c = Input(); budget.Work(1, origin); } while (White(c));
                if (c != '>' || digits == 1) throw budget.Malformed(origin);
                if (digits != 0)
                {
                    var outputCount = digits - 1;
                    while (digits < 5) { budget.Work(1, origin); tuple = tuple * 85 + 84; digits++; }
                    budget.Work(1, origin);
                    if (tuple > uint.MaxValue) throw budget.Malformed(origin);
                    pending = (uint)tuple; pendingCount = outputCount;
                    budget.AttachmentProduced(accepted + pendingCount, true, origin);
                }
                while (true)
                {
                    var trailing = Input(); budget.Work(1, origin);
                    if (trailing < 0) break;
                    if (!White(trailing)) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
                }
                complete = true; return pendingCount == 0 ? -1 : Output();
            }
            if (c == 'z')
            {
                if (digits != 0) throw budget.Malformed(origin);
                budget.Work(1, origin); pending = 0; pendingCount = 4;
                budget.AttachmentProduced(accepted + pendingCount, true, origin);
                return Output();
            }
            if (c is < '!' or > 'u') throw budget.Malformed(origin);
            budget.Work(1, origin);
            tuple = tuple * 85 + (uint)(c - '!'); digits++;
            if (digits == 5)
            {
                budget.Work(1, origin);
                if (tuple > uint.MaxValue) throw budget.Malformed(origin);
                pending = (uint)tuple; pendingCount = 4;
                budget.AttachmentProduced(accepted + pendingCount, true, origin);
                return Output();
            }
        }
    }
    private int Output()
    {
        budget.AttachmentProduced(accepted + pendingCount, true, origin);
        budget.Work(1, origin);
        if (exactEnd) throw budget.Malformed(origin);
        if (accepted == budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
        if (accepted == lifetimeRemaining) throw budget.Limit("MaxLifetimeContentBytes", origin);
        budget.AcceptDecoded(1, origin);
        accepted++; pendingCount--;
        cached = (int)(pending >> 24); pending <<= 8;
        return cached;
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
        var value = Peek(); if (value >= 0) { budget.Work(1, origin); cached = -1; } return value;
    }
    public void Dispose() { pendingCount = 0; cached = -1; complete = true; }
}
