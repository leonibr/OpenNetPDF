using System.Diagnostics;

namespace PdfLibrary;

internal sealed class SanitizationBudget(PdfSanitizationLimits limits, TimeSpan deadline,
    bool asynchronous, CancellationToken token, PdfSanitizationPolicy policies) : IPdfSanitizationOperation, IDisposable
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage, decoded, rewritten, references;
    private Action<long>? sourceWork;
    private PdfSanitizationSourceSnapshot? sourceSnapshot;

    public string Operation => asynchronous ? "SanitizeAsync" : "Sanitize";
    public CancellationToken Token => token;
    public TimeSpan Deadline => deadline;
    public int MaximumPages => limits.MaxPages;
    public int MaximumObjects => limits.MaxObjects;
    public int MaximumDepth => limits.MaxDepth;
    public int MaximumAttachments => limits.MaxAttachments;
    public long MaximumDecodedBytes => limits.MaxDecodedBytes;
    public long MaximumOutputBytes => limits.MaxOutputBytes;
    public long MaximumRewrittenBytes => limits.MaxRewrittenBytes;
    public long MaximumInvocations => limits.MaxReferences;
    public long StorageAvailable => limits.MaxAccountedStorageBytes - storage;
    public long MaximumSanitizationReferences => limits.MaxReferences;
    public bool RemoveDocumentMetadata => (policies & PdfSanitizationPolicy.DocumentMetadata) != 0;
    public bool RemoveAttachmentsAndPortfolio => (policies & PdfSanitizationPolicy.AttachmentsAndPortfolio) != 0;
    public bool RemoveActionsAndScripts => (policies & PdfSanitizationPolicy.ActionsAndScripts) != 0;
    public bool RemoveHiddenContent => (policies & PdfSanitizationPolicy.HiddenContent) != 0;
    public bool HasAnnotationXmpMetadataOwners => sourceSnapshot?.AnnotationXmpMetadataOwnerOccurrences > 0;
    internal PdfSanitizationSourceSnapshot SourceSnapshot
        => sourceSnapshot ?? throw new InvalidOperationException("Sanitization metadata snapshot is missing.");
    internal long MaxMetadataBytes => limits.MaxMetadataBytes;
    internal int MaxReferences => limits.MaxReferences;
    internal long MaxOutputBytes => limits.MaxOutputBytes;
    internal long MaxRewrittenBytes => limits.MaxRewrittenBytes;
    internal long MaxScratchBytes => limits.MaxScratchBytes;

    public void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline");
        sourceWork?.Invoke(0);
    }

    public void Work(long amount)
    {
        if (amount < 0) throw new InvalidOperationException("Invalid sanitization work.");
        Check();
        if (amount > limits.MaxWork - work) throw Limit("MaxWork");
        sourceWork?.Invoke(amount);
        work += amount;
        for (long left = amount; left > 0; left -= Math.Min(1024, left)) Check();
    }

    public void Reserve(long amount)
    {
        Work(1);
        if (amount < 0 || amount > limits.MaxAccountedStorageBytes - storage)
            throw Limit("MaxAccountedStorageBytes");
        storage += amount;
    }

    public void Release(long amount)
    {
        if (amount < 0 || amount > storage) throw new InvalidOperationException("Invalid sanitization storage release.");
        storage -= amount;
    }

    public void Decoded(long amount)
    {
        if (amount < 0 || amount > limits.MaxDecodedBytes - decoded) throw Limit("MaxDecodedBytes");
        Work(amount);
        decoded += amount;
    }

    public void Rewritten(long amount)
    {
        if (amount < 0 || amount > limits.MaxRewrittenBytes - rewritten) throw Limit("MaxRewrittenBytes");
        Work(amount);
        rewritten += amount;
    }

    public void Edge(long amount)
    {
        if (amount < 0 || amount > limits.MaxReferences - references) throw Limit("MaxReferences");
        Work(amount);
        references += amount;
    }

    public void ConstrainStorage(long maximum)
    {
        if (maximum < 0) throw Limit("MaxAccountedStorageBytes");
        if (storage > Math.Min(limits.MaxAccountedStorageBytes, maximum))
            throw Limit("MaxAccountedStorageBytes");
    }

    public void SetSourceWork(Action<long>? callback) => sourceWork = callback;

    public PdfException Limit(string name) => new("ResourceLimitExceeded", Operation, name, "PDF-080");

    public PdfException Unsupported(string reason)
    {
        var error = new PdfException("UnsupportedFeature", Operation, featureId: "PDF-054");
        error.Data["PdfLibrary.SanitizationReason"] = reason;
        return error;
    }

    public PdfException UnsupportedSanitization(string reason) => Unsupported(reason);

    internal void Capture(PdfSanitizationSourceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (sourceSnapshot is not null) throw new InvalidOperationException("Sanitization metadata was captured twice.");
        try
        {
            Reserve(snapshot.Storage);
            sourceSnapshot = snapshot;
        }
        catch
        {
            Array.Clear(snapshot.Identities);
            Array.Clear(snapshot.Attachments.Identities);
            if (snapshot.PreservedXmp is not null) Array.Clear(snapshot.PreservedXmp);
            throw;
        }
    }

    public void Dispose()
    {
        if (sourceSnapshot is not { } snapshot) return;
        Array.Clear(snapshot.Identities);
        Array.Clear(snapshot.Attachments.Identities);
        if (snapshot.PreservedXmp is not null) Array.Clear(snapshot.PreservedXmp);
        sourceSnapshot = null;
        Release(snapshot.Storage);
    }
}
