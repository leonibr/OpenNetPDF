namespace PdfLibrary;

internal sealed class IccProfileLimits
{
    internal long MaxIccProfileBytes { get; init; } = 4_194_304;
    internal int MaxIccTags { get; init; } = 256;
    internal int MaxIccCurveSamples { get; init; } = 65_536;
    internal long MaxIccTableEntries { get; init; } = 1_048_576;
    internal int MaxColorSpaceDepth { get; init; } = 32;
}

internal readonly record struct IccProfileFacts(int MajorVersion, int MinorVersion,
    int Components, bool SourceCapability, bool DestinationCapability, bool Printer, bool MatrixTrc = false);

// Borrows the real owner budget; no per-tag work/lifetime reset or CMM activation.
internal sealed class IccProfileBudget(IccProfileLimits limits, Action<long> work,
    Action checkpoint, Action<long> signedStorage, string operation, long? sourceOffset = null)
{
    internal IccProfileLimits Limits { get; } = limits;
    private long entries, storage;
    private int depth;
    internal void Check() => checkpoint();
    internal void Work(long amount = 1)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Check();
        while (amount != 0)
        { var step = Math.Min(1024, amount); work(step); amount -= step; Check(); }
    }
    internal void Reserve(long bytes)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        Check(); signedStorage(bytes); storage = checked(storage + bytes);
    }
    internal void Release(long bytes)
    {
        if (bytes < 0 || bytes > storage) throw new InvalidOperationException("ICC scratch accounting mismatch.");
        signedStorage(-bytes); storage -= bytes;
    }
    internal void Entries(long count)
    {
        Work();
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count > Limits.MaxIccTableEntries - entries) throw Limit("MaxIccTableEntries");
        entries += count;
    }
    internal void Enter()
    { Work(); if (depth >= Limits.MaxColorSpaceDepth) throw Limit("MaxColorSpaceDepth"); depth++; }
    internal void Leave()
    { if (depth == 0) throw new InvalidOperationException("ICC depth accounting mismatch."); depth--; }
    internal PdfException Malformed(long? offset = null) => new("MalformedInput", operation,
        featureId: "PDF-016", sourceOffset: sourceOffset ?? offset);
    internal PdfException Unsupported(long? offset = null) => new("UnsupportedFeature", operation,
        featureId: "PDF-016", sourceOffset: sourceOffset ?? offset);
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", operation,
        name, "PDF-080", sourceOffset);
}
