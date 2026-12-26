using System.Security.Cryptography;

namespace OpenNetPdf;

// Friend-package acquisition only. No public COS, stream or decryption-context accessor.
internal interface IPdfSignatureIntegrityConsumer
{
    ValueTask InspectAsync(PdfSignatureIntegrityContext context, CancellationToken cancellationToken);
}

internal sealed class PdfSignatureIntegrityCandidate(int index, PdfSignatureInfo info, byte[] contents)
{
    private PdfSignatureIntegrityContext? lifetime;
    private byte[]? ownedReference = contents;
    internal int Index { get; } = index;
    internal PdfSignatureInfo Info { get; } = info;
    internal ReadOnlyMemory<byte> Contents { get { (lifetime ?? throw new ObjectDisposedException(nameof(PdfSignatureIntegrityContext))).Check(); return ownedReference!; } }
    internal void Bind(PdfSignatureIntegrityContext context) => lifetime = context;
    internal void Invalidate() { lifetime = null; ownedReference = null; }
}

internal sealed class PdfSignatureIntegrityContext : IDisposable
{
    private readonly ReaderBudget budget;
    private readonly bool asynchronous;
    private readonly PdfSignatureIntegrityCandidate[] candidates;
    private byte[]? buffer;
    private long reserved;
    private readonly Func<PdfEmbeddedEvidenceRequest, bool, ValueTask<PdfEmbeddedEvidenceAcquisition>> embeddedAcquirer;
    private bool embeddedAcquired;
    internal PdfSignatureInventory Inventory { get; }
    internal IReadOnlyList<PdfSignatureIntegrityCandidate> Candidates { get; }
    internal string Operation => budget.OperationName;
    internal bool Asynchronous => asynchronous;
    internal PdfSignatureIntegrityContext(ReaderBudget budget, bool asynchronous, PdfSignatureInventory inventory,
        PdfSignatureIntegrityCandidate[] candidates,
        Func<PdfEmbeddedEvidenceRequest, bool, ValueTask<PdfEmbeddedEvidenceAcquisition>> embeddedAcquirer)
    {
        this.budget = budget; this.asynchronous = asynchronous; this.candidates = candidates;
        this.embeddedAcquirer = embeddedAcquirer;
        budget.Work(1024); budget.Storage(1280);
        try { buffer = new byte[1024]; }
        catch { budget.ReleaseStorage(1280); throw; }
        Inventory = inventory; Candidates = System.Array.AsReadOnly(candidates);
        foreach (var candidate in candidates) candidate.Bind(this);
    }
    private void Active() { if (buffer is null) throw new ObjectDisposedException(nameof(PdfSignatureIntegrityContext)); }
    internal async ValueTask<PdfEmbeddedEvidenceAcquisition> AcquireEmbeddedEvidenceAsync(PdfEmbeddedEvidenceRequest request)
    {
        Check(); if (embeddedAcquired) throw new InvalidOperationException("Embedded evidence acquisition is operation-local and single use.");
        embeddedAcquired = true;
        var result = await embeddedAcquirer(request, asynchronous).ConfigureAwait(false); Check(); return result;
    }
    internal void Check() { Active(); budget.Check(); }
    internal void Work(long amount)
    {
        Active(); if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        while (amount > 0) { long part = Math.Min(1024, amount); budget.Work(part); amount -= part; }
    }
    internal void Reserve(long bytes)
    {
        Active(); if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        budget.Storage(bytes); reserved = checked(reserved + bytes);
    }
    internal void Release(long bytes)
    {
        Active(); if (bytes < 0 || bytes > reserved) throw new ArgumentOutOfRangeException(nameof(bytes));
        reserved -= bytes; budget.ReleaseStorage(bytes);
    }

    // Only parser-validated, originally supplied pairs are readable. The optional
    // package chooses a digest but cannot request arbitrary source byte offsets.
    internal async ValueTask VisitRangesAsync(int signatureIndex, Func<ReadOnlyMemory<byte>, ValueTask> append)
    {
        ArgumentNullException.ThrowIfNull(append); Check();
        PdfSignatureIntegrityCandidate? selected = null;
        foreach (var candidate in candidates) { budget.Work(1); if (candidate.Index == signatureIndex) { selected = candidate; break; } }
        if (selected is null || selected.Info.Coverage is PdfSignatureCoverage.InvalidByteRange or PdfSignatureCoverage.UnsignedPlaceholder)
            throw new ArgumentOutOfRangeException(nameof(signatureIndex));
        foreach (var range in selected.Info.ByteRanges) {
            budget.Work(1); Check();
            if (budget.Source.Seek(range.Offset, SeekOrigin.Begin) != range.Offset) throw new IOException("Snapshot returned an invalid seek position.");
            long remaining = range.Length;
            while (remaining != 0) {
                int demand = (int)Math.Min(buffer!.Length, remaining); budget.Work(demand + 1L);
                int read = asynchronous ? await budget.Source.ReadAsync(buffer.AsMemory(0, demand), budget.Token).ConfigureAwait(false)
                    : budget.Source.Read(buffer, 0, demand);
                Check(); if (read <= 0 || read > demand) throw new IOException("Snapshot ended before the admitted range.");
                var pending = append(buffer.AsMemory(0, read));
                if (!asynchronous && !pending.IsCompleted) throw new InvalidOperationException("Synchronous integrity consumer suspended.");
                await pending.ConfigureAwait(false); Check(); remaining -= read;
            }
        }
    }
    public void Dispose()
    {
        if (buffer is not { } owned) return;
        buffer = null;
        CryptographicOperations.ZeroMemory(owned);
        foreach (var candidate in candidates) candidate.Invalidate();
        System.Array.Clear(candidates); budget.ReleaseStorage(checked(1280 + reserved)); reserved = 0;
    }
}

internal static class PdfSignatureIntegrityBridge
{
    internal static ValueTask<PdfSignatureInventory> Inspect(Stream source, PdfOpenOptions? sourceOptions,
        PdfSignatureInspectionOptions options, IPdfSignatureIntegrityConsumer consumer, bool asynchronous, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        return PdfRevisionWriter.InspectSignatureInventory(source, sourceOptions, options, asynchronous, token, consumer);
    }
}
