using System.Numerics;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // These operation entry points publish detached results and dispose the
    // entire parser before publication. Other callers keep ordinary storage.
    internal bool RecycleAsyncSyntax { get; init; }
    private List<object>? asyncSyntaxRentals;
    private int asyncLeaseRentals;
    private const int MaxRentedSyntaxLists = 768;
    private const int MaxRentedVectorLeases = 128;

    // Exact capacities preserve the reader's growth and copy charges. Use a
    // bounded cache for the common small powers of two only.
    private static readonly SyntaxListBucket[] syntaxListBuckets =
    [
        new(), new(), new(), new(), new(), new(), new(), new()
    ];

    private sealed class SyntaxListBucket
    {
        private const int RetainedLimit = 128;
        private readonly Stack<List<Value>> available = new();

        internal List<Value> Rent(int capacity)
        {
            lock (available)
                if (available.TryPop(out var list)) return list;
            return new List<Value>(capacity);
        }

        internal void Return(List<Value> list)
        {
            list.Clear();
            lock (available)
                if (available.Count < RetainedLimit) available.Push(list);
        }
    }

    private static int SyntaxListBucketIndex(int capacity)
        => capacity == 0 ? 0 : BitOperations.Log2((uint)capacity) - 1;

    private List<Value> RentSyntaxList(int capacity)
    {
        if (!RecycleAsyncSyntax || capacity != 0 && (capacity < 4 || capacity > 256 || !BitOperations.IsPow2(capacity))
            || asyncSyntaxRentals?.Count >= MaxRentedSyntaxLists)
            return new List<Value>(capacity);

        var list = syntaxListBuckets[SyntaxListBucketIndex(capacity)].Rent(capacity);
        TrackSyntaxRental(list);
        return list;
    }

    private void TrackSyntaxRental(object rental) => (asyncSyntaxRentals ??= new List<object>()).Add(rental);

    private void ReturnSyntaxRentals()
    {
        if (asyncSyntaxRentals is not { } rentals) return;
        asyncSyntaxRentals = null;
        asyncLeaseRentals = 0;
        foreach (var rental in rentals)
        {
            if (rental is IFontCodeStorage font) { font.Clear(); continue; }
            if (rental is CompactSyntaxMap fields) { fields.Recycle(); continue; }
            if (rental is AsyncRawVectorLease lease) { lease.Recycle(); continue; }
            var list = (List<Value>)rental;
            int capacity = list.Capacity;
            if (capacity == 0 || capacity is >= 4 and <= 256 && BitOperations.IsPow2(capacity))
                syntaxListBuckets[SyntaxListBucketIndex(capacity)].Return(list);
        }
        rentals.Clear();
    }
}
