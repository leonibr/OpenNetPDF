using System.Diagnostics;

namespace PdfLibrary;

// Borrowed only while both owners are guarded; never retained by a copied graph.
internal sealed class ImportOperationBudget(string operation, CancellationToken token, long started, TimeSpan deadline,
    Action<long> preflightDestinationStorage, Action<long, long?>? decodedObserver = null)
{
    private long work, decoded, pixels, storage;
    internal long RemainingDecoded => 536_870_912 - decoded;

    internal void Check(long? offset = null)
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline", offset);
    }

    internal void AdmitEntry(long readerStorage, long builderStorage, long scratch)
    {
        Check();
        PreflightEntry(readerStorage, builderStorage, scratch, operation);
        storage = checked(readerStorage + builderStorage);
    }

    internal static void PreflightEntry(long readerStorage, long builderStorage, long scratch, string operation)
    {
        if (readerStorage > 134_217_728 || builderStorage > 134_217_728 - readerStorage)
            throw new PdfException("ResourceLimitExceeded", operation, "AggregateAccountedStorageBytes", "PDF-080");
        if (scratch > 536_870_912)
            throw new PdfException("ResourceLimitExceeded", operation, "AggregateScratchBytes", "PDF-080");
    }

    internal void PreflightWork(long amount, long? offset = null)
    { if (amount > 10_000_000 - work) throw Limit("AggregateWork", offset); }
    internal void CommitWork(long amount) => work += amount;
    internal void PreflightStorage(long amount, long? offset = null)
    { if (amount > 134_217_728 - storage) throw Limit("AggregateAccountedStorageBytes", offset); }
    internal void ChangeStorage(long amount) => storage += amount;
    internal void PreflightWorkspace(long amount)
    {
        preflightDestinationStorage(amount);
        PreflightStorage(checked(amount * 2));
    }
    internal long DecodeAllowance(long ownerAllowance) => Math.Min(ownerAllowance, RemainingDecoded);
    internal void Decoded(long amount, long? offset = null)
    {
        decodedObserver?.Invoke(amount, offset);
        Check(offset);
        if (amount > RemainingDecoded) throw Limit("AggregateDecodedBytes", offset);
        decoded += amount;
    }
    internal void Pixels(long amount, long? offset = null)
    {
        Check(offset);
        if (amount > 100_000_000 - pixels) throw Limit("AggregateDecodedPixels", offset);
        pixels += amount;
    }
    internal PdfException Limit(string name, long? offset = null)
        => new("ResourceLimitExceeded", operation, name, "PDF-080", offset);
}
