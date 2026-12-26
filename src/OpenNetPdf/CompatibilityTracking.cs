namespace OpenNetPdf;

/// <summary>Bounded facts about compatibility sections, not complete content interpretation.</summary>
public sealed class PdfCompatibilityReport
{
    public int IgnoredOperatorCount { get; }
    public int MaximumDepth { get; }
    public IReadOnlyList<long?> SourceOffsets { get; }
    public bool LocationsTruncated { get; }

    internal PdfCompatibilityReport(int ignored, int maximumDepth, IReadOnlyList<long?> offsets, bool truncated)
    {
        IgnoredOperatorCount = ignored;
        MaximumDepth = maximumDepth;
        SourceOffsets = System.Array.AsReadOnly(offsets.ToArray());
        LocationsTruncated = truncated;
    }
}

// A page aggregates diagnostics while each Form has an independent BX/EX depth.
// Operator recognition, operand storage and ordinary operator debits belong to callers.
internal sealed class CompatibilityTracking : IDisposable
{
    private const long FixedStorage = 160;
    private ReaderBudget? budget;
    private long?[] locations = [];
    private long locationStorage;
    private int depth, maximumDepth, ignored, locationCount;
    private bool truncated;
    private PdfCompatibilityReport? snapshot;

    internal CompatibilityTracking(ReaderBudget budget)
    {
        budget.Work(1);
        budget.Storage(FixedStorage);
        this.budget = budget;
    }

    internal int Depth => depth;

    internal bool ConsumeBoundary(string op, int operandCount, long? offset)
    {
        if (op is not ("BX" or "EX")) return false;
        var current = Current;
        current.Work(1, offset);
        if (operandCount != 0) throw Malformed(current, offset);
        if (op == "BX")
        {
            if (depth == current.Limits.MaxCompatibilityDepth)
                throw current.Limit("MaxCompatibilityDepth", offset);
            depth++;
            maximumDepth = Math.Max(maximumDepth, depth);
        }
        else
        {
            if (depth == 0) throw Malformed(current, offset);
            depth--;
        }
        snapshot = null;
        return true;
    }

    internal void RecordIgnored(long? offset)
    {
        var current = Current;
        current.Work(1, offset);
        if (depth == 0) throw new InvalidOperationException("No compatibility section is active.");
        if (ignored == current.Limits.MaxContentOperatorsPerPage)
            throw current.Limit("MaxContentOperatorsPerPage", offset);
        if (locationCount < current.Limits.MaxCompatibilityDiagnostics)
        {
            Grow(current, offset);
            locations[locationCount++] = offset;
        }
        else truncated = true;
        ignored++;
        snapshot = null;
    }

    internal int EnterForm()
    {
        Current.Work(1);
        var parentDepth = depth;
        depth = 0;
        return parentDepth;
    }

    internal void ExitForm(int parentDepth)
    {
        Finish();
        depth = parentDepth;
    }

    internal void Finish()
    {
        var current = Current;
        current.Work(1);
        if (depth != 0) throw Malformed(current, null);
    }

    internal PdfCompatibilityReport? Report
    {
        get
        {
            Finish();
            if (maximumDepth == 0) return null;
            if (snapshot is not null) return snapshot;
            var current = Current;
            // Report, copied nullable-long array, wrapper and temporary segment
            // overlap the live diagnostic capacity. Escaping snapshots stay charged.
            var storage = checked(192L + 16L * locationCount);
            current.Work(locationCount + 1L);
            current.Storage(storage);
            try
            {
                snapshot = new PdfCompatibilityReport(ignored, maximumDepth,
                    new ArraySegment<long?>(locations, 0, locationCount), truncated);
                return snapshot;
            }
            catch { current.ReleaseStorage(storage); throw; }
        }
    }

    private void Grow(ReaderBudget current, long? offset)
    {
        if (locationCount != locations.Length) return;
        var limit = current.Limits.MaxCompatibilityDiagnostics;
        var capacity = locations.Length == 0 ? Math.Min(4, limit)
            : locations.Length <= limit / 2 ? locations.Length * 2 : limit;
        var storage = checked(32L + 16L * capacity);
        current.Work(capacity, offset);
        current.Storage(storage, offset);
        try
        {
            var next = new long?[capacity];
            for (var i = 0; i < locationCount; i++)
            {
                current.Work(1, offset);
                next[i] = locations[i];
            }
            locations = next;
        }
        catch { current.ReleaseStorage(storage); throw; }
        current.ReleaseStorage(locationStorage);
        locationStorage = storage;
    }

    private ReaderBudget Current => budget ?? throw new ObjectDisposedException(nameof(CompatibilityTracking));
    private static PdfException Malformed(ReaderBudget current, long? offset)
        => new("MalformedInput", current.OperationName, featureId: "PDF-006", sourceOffset: offset);

    public void Dispose()
    {
        var current = budget;
        if (current is null) return;
        locations = [];
        snapshot = null;
        depth = 0;
        budget = null;
        current.ReleaseStorage(locationStorage + FixedStorage);
        locationStorage = 0;
    }
}
