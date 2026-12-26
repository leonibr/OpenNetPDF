using System.Diagnostics;

namespace OpenNetPdf;

// Credential validation completes before source queries. Its counters
// subsequently join the same reader operation rather than restarting.
internal sealed class PdfSecurityOpening : IDisposable
{
    private readonly PdfOpenOptions limits;
    private readonly CancellationToken token;
    private readonly string operation;
    private ReaderBudget? attached;
    private long work, storage;
    internal long Started { get; } = Stopwatch.GetTimestamp();
    internal bool ExplicitPassword { get; }
    internal PdfSecurityPreparedPassword Password { get; private set; } = null!;

    private PdfSecurityOpening(PdfOpenOptions limits, CancellationToken token, string operation, bool explicitPassword)
        => (this.limits, this.token, this.operation, ExplicitPassword) = (limits, token, operation, explicitPassword);

    internal static PdfSecurityOpening Create(PdfOpenOptions input, PdfOpenOptions limits,
        CancellationToken token, string operation)
    {
        var result = new PdfSecurityOpening(limits, token, operation, input.Password.HasValue);
        try
        {
            result.Password = PdfSecurityPassword.Prepare(input.Password.GetValueOrDefault().Span,
                limits.MaxPasswordCodeUnits, new(result.Work, result.Reserve, result.Release,
                    result.Check, result.Limit));
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    internal static PdfSecurityOpening CreateForSource(PdfOpenOptions input, PdfOpenOptions limits,
        CancellationToken token, string operation, Stream source)
    {
        try { return Create(input, limits, token, operation); }
        catch (OperationCanceledException error)
        {
            if (!limits.LeaveOpen)
            {
                try { source.Dispose(); }
                catch
                {
                    try { error.Data["PdfLibrary.CleanupFailed"] = true; }
                    catch { }
                }
            }
            throw;
        }
    }

    private PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    private void Check()
    {
        if (attached is { } owner) { owner.Check(); return; }
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(Started) >= limits.Deadline) throw Limit("Deadline");
    }
    private void Work(long amount)
    {
        if (attached is { } owner) { owner.Work(amount); return; }
        Check();
        if (amount > limits.MaxWorkPerOperation - work) throw Limit("MaxWorkPerOperation");
        if (amount > limits.MaxLifetimeWork - work) throw Limit("MaxLifetimeWork");
        work += amount;
    }
    private void Reserve(long amount)
    {
        if (attached is { } owner) { owner.Storage(amount); return; }
        Check();
        if (amount > limits.MaxAccountedStorageBytes - storage) throw Limit("MaxAccountedStorageBytes");
        storage += amount;
    }
    private void Release(long amount)
    {
        if (attached is { } owner) owner.ReleaseStorage(amount);
        else storage -= amount;
    }
    internal void Attach(ReaderBudget owner)
    {
        if (attached is not null) throw new InvalidOperationException("Credential workspace is already attached.");
        owner.Work(work); owner.Storage(storage);
        attached = owner;
    }
    public void Dispose() { Password?.Dispose(); Password = null!; }
}
