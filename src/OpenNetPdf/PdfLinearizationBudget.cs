namespace OpenNetPdf;

// Subordinate accounting, never a replacement/reset of the enclosing Save allowance.
internal sealed class PdfLinearizationBudget(PdfLinearizationSettings settings, string operation,
    Action<long> parentWork, Action<long> parentReserve, Action<long> parentRelease,
    Action parentCheck, CancellationToken cancellationToken)
{
    internal readonly PdfLinearizationSettings Settings = settings;
    internal readonly CancellationToken Token = cancellationToken;
    private long work, storage;
    internal void Check() { Token.ThrowIfCancellationRequested(); parentCheck(); }
    internal void Work(long amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount > Settings.Work - work) throw Limit("MaxLinearizationWork");
        work += amount;
        while (amount != 0)
        {
            var chunk = Math.Min(amount, 1024); Check(); parentWork(chunk); amount -= chunk;
        }
    }
    internal void Reserve(long amount, bool wipe = false)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount > Settings.Storage - storage) throw Limit("MaxLinearizationAccountedStorageBytes");
        if (wipe) Work(amount); // Cleanup is unconditional and must not call quota/cancellation later.
        Check(); parentReserve(amount); storage += amount;
    }
    internal void Release(long amount) { storage -= amount; parentRelease(amount); }
    internal PdfException Limit(string limit) => new("ResourceLimitExceeded", operation, featureId: "PDF-080", limitName: limit);
    internal PdfException Unsupported(string reason)
    {
        var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-061");
        error.Data["PdfLibrary.LinearizationReason"] = reason; return error;
    }
    internal uint UInt32(long value)
    {
        if (value < 0 || value > uint.MaxValue) throw Unsupported("I54-offset-profile");
        return (uint)value;
    }
}
