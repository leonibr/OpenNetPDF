namespace OpenNetPdf;

internal sealed class XmpPacketLimits
{
    internal long MaxXmpBytes { get; init; } = 4_194_304;
    internal long MaxXmpCharacters { get; init; } = 4_194_304;
    internal int MaxXmpDepth { get; init; } = 64;
    internal int MaxXmpNodes { get; init; } = 100_000;
    internal int MaxXmpAttributes { get; init; } = 100_000;
}

// The owner supplies its actual operation/lifetime budget, not a fresh allowance.
// Packet acquisition, decoded-byte limits and retained copies belong to the caller.
internal sealed class XmpPacketBudget(XmpPacketLimits limits, Action<long> work,
    Action checkpoint, Action<long> signedStorage, string operation, long? sourceOffset = null)
{
    internal XmpPacketLimits Limits { get; } = limits;
    private long storage;
    internal void Check() => checkpoint();
    internal void Work(long amount = 1)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Check();
        while (amount != 0)
        {
            var part = Math.Min(1024, amount);
            work(part); amount -= part; Check();
        }
    }
    internal void Reserve(long bytes)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        Check(); signedStorage(bytes); storage = checked(storage + bytes);
    }
    internal void Release(long bytes)
    {
        if (bytes < 0 || bytes > storage) throw new InvalidOperationException("XMP scratch accounting mismatch.");
        signedStorage(-bytes); storage -= bytes;
    }
    internal PdfException Malformed() => new("MalformedInput", operation,
        featureId: "PDF-022", sourceOffset: sourceOffset);
    internal PdfException Unsupported() => new("UnsupportedFeature", operation,
        featureId: "PDF-022", sourceOffset: sourceOffset);
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", operation,
        name, "PDF-080", sourceOffset);
}
