namespace PdfLibrary;

internal sealed class PdfAssetBudget
{
    private readonly ReaderBudget owner;
    private readonly long maxWork, maxStorage, maxEncoded, maxDecoded;
    private long work, storage, encoded, decoded;
    internal PdfAssetExtractionOptions? Extraction { get; }
    internal PdfAssetBudget(ReaderBudget owner, PdfAssetExtractionOptions options)
    {
        this.owner = owner; Extraction = options;
        maxWork = options.MaxWork; maxStorage = options.MaxAccountedStorageBytes;
        maxEncoded = options.MaxEncodedBytes; maxDecoded = options.MaxDecodedBytes;
    }
    internal PdfAssetBudget(ReaderBudget owner, long maxDecoded)
    { this.owner = owner; maxWork = maxStorage = maxEncoded = long.MaxValue; this.maxDecoded = maxDecoded; }
    internal void Work(long amount) => Debit(ref work, amount, maxWork, "MaxWork");
    internal void Storage(long amount)
    {
        if (amount < 0) { storage = Math.Max(0, storage + amount); return; }
        Debit(ref storage, amount, maxStorage, "MaxAccountedStorageBytes");
    }
    internal void Encoded(long amount) => Debit(ref encoded, amount, maxEncoded, "MaxEncodedBytes");
    internal void Decoded(long amount) => Debit(ref decoded, amount, maxDecoded, "MaxDecodedBytes");
    private void Debit(ref long counter, long amount, long maximum, string name)
    {
        if (amount < 0) throw new InvalidOperationException("Negative asset debit.");
        if (amount > maximum - counter) throw owner.Limit(name);
        counter += amount;
    }

    internal static PdfAssetExtractionOptions Snapshot(PdfAssetExtractionOptions? options)
    {
        options ??= new();
        var result = new PdfAssetExtractionOptions
        {
            Kinds = options.Kinds, MaxAssets = options.MaxAssets, MaxOccurrences = options.MaxOccurrences,
            MaxFormDepth = options.MaxFormDepth, MaxFormInvocations = options.MaxFormInvocations,
            MaxPathSegments = options.MaxPathSegments, MaxMetadataNodes = options.MaxMetadataNodes,
            MaxMetadataDepth = options.MaxMetadataDepth, MaxEncodedBytes = options.MaxEncodedBytes,
            MaxDecodedBytes = options.MaxDecodedBytes, MaxWork = options.MaxWork,
            MaxAccountedStorageBytes = options.MaxAccountedStorageBytes, Deadline = options.Deadline
        };
        if (result.Kinds == 0 || (result.Kinds & ~PdfAssetKinds.All) != 0
            || result.MaxAssets <= 0 || result.MaxOccurrences <= 0 || result.MaxFormDepth <= 0
            || result.MaxFormInvocations <= 0 || result.MaxPathSegments <= 0 || result.MaxMetadataNodes <= 0
            || result.MaxMetadataDepth <= 0 || result.MaxEncodedBytes <= 0 || result.MaxDecodedBytes <= 0
            || result.MaxWork <= 0 || result.MaxAccountedStorageBytes <= 0 || result.Deadline <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options));
        return result;
    }
    internal static PdfAssetCopyOptions Snapshot(PdfAssetCopyOptions? options)
    {
        options ??= new();
        var result = new PdfAssetCopyOptions
        {
            Representation = options.Representation, LeaveOpen = options.LeaveOpen,
            MaxOutputBytes = options.MaxOutputBytes, MaxDecodedBytes = options.MaxDecodedBytes, Deadline = options.Deadline
        };
        if (!Enum.IsDefined(result.Representation) || result.MaxOutputBytes <= 0 || result.MaxDecodedBytes <= 0
            || result.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options));
        return result;
    }
}
