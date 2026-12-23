namespace PdfLibrary;

// A real reader and a real writer share protocol/provider code while retaining
// their own operation, offset and aggregate accounting. Owners fund this adapter.
internal sealed class PdfSecurityCryptoBudget
{
    private readonly ReaderBudget? reader;
    private readonly PdfSecurityWork accounting;
    internal string OperationName { get; }
    internal int MaxPasswordHashRounds { get; }

    internal PdfSecurityCryptoBudget(ReaderBudget reader)
    {
        this.reader = reader;
        OperationName = reader.OperationName;
        MaxPasswordHashRounds = reader.Limits.MaxPasswordHashRounds;
    }

    internal PdfSecurityCryptoBudget(PdfSecurityWork accounting, string operation, int hashRounds)
    {
        this.accounting = accounting;
        OperationName = operation;
        MaxPasswordHashRounds = hashRounds;
    }

    internal void Work(long amount, long? origin = null)
    { if (reader is { } owner) owner.Work(amount, origin); else accounting.Work(amount); }
    internal void Storage(long amount, long? origin = null)
    { if (reader is { } owner) owner.Storage(amount, origin); else accounting.Reserve(amount); }
    internal void ReleaseStorage(long amount)
    { if (reader is { } owner) owner.ReleaseStorage(amount); else accounting.Release(amount); }
    internal void Check(long? origin = null)
    { if (reader is { } owner) owner.Check(origin); else accounting.Check(); }
    internal PdfException Limit(string name, long? origin = null)
        => reader is { } owner ? owner.Limit(name, origin) : accounting.Limit(name);
}
