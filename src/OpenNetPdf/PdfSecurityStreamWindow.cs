namespace OpenNetPdf;

// A codec-scoped byte role. Original physical framing stays with the caller;
// this window substitutes only the already-framed payload bytes, never source
// syntax or the file/revision coordinate space.
internal sealed class PdfSecurityStreamWindow(long start, PdfSecurityBytes plaintext,
    PdfSecurityStreamWindow? previous, ReaderBudget budget) : IDisposable
{
    private bool disposed;
    internal long Start { get; } = start;
    internal int Length => plaintext.Length;
    internal PdfSecurityStreamWindow? Previous { get; } = previous;
    internal bool TryRead(long offset, out int value)
    {
        if (offset >= Start && offset - Start < Length)
        { value = plaintext.At((int)(offset - Start)); return true; }
        value = -1; return false;
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { plaintext.Dispose(); }
        finally { budget.ReleaseStorage(64); }
    }
}
