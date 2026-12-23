namespace PdfLibrary;

// Private growable storage; replacement capacity is reserved while the old
// allocation is still live. Sizes include conservative array/object headers.
internal sealed class RenderBuffer<T> : IDisposable where T : struct
{
    private readonly IPdfRenderBudget budget;
    private readonly int elementBytes;
    private T[] values = [];
    private long storage;
    private bool disposed;
    internal int Count { get; private set; }
    internal RenderBuffer(IPdfRenderBudget budget, int elementBytes)
    {
        this.budget = budget; this.elementBytes = elementBytes;
        budget.Reserve(64);
    }
    internal T this[int index]
    {
        get => values[index];
        set => values[index] = value;
    }
    internal ReadOnlySpan<T> Span => values.AsSpan(0, Count);
    internal void Add(T value)
    {
        budget.Work(1);
        if (Count == values.Length) Grow();
        values[Count++] = value;
    }
    private void Grow()
    {
        var capacity = (int)Math.Min(Array.MaxLength, Math.Max(16L, 2L * values.Length));
        if (capacity <= values.Length) throw budget.Limit("MaxAccountedStorageBytes");
        var bytes = checked(64L + (long)elementBytes * capacity);
        budget.Check(); budget.Work(capacity); budget.Reserve(bytes);
        T[]? candidate = null;
        try
        {
            candidate = new T[capacity];
            for (var offset = 0; offset < Count;)
            {
                var count = Math.Min(256, Count - offset); budget.Work(count * 2L);
                Array.Copy(values, offset, candidate, offset, count); offset += count;
            }
        }
        catch
        {
            if (candidate is not null) Array.Clear(candidate);
            budget.Release(bytes); throw;
        }
        var retired = values; var retiredBytes = storage;
        values = candidate!; storage = bytes;
        try
        {
            for (var offset = 0; offset < Count;)
            {
                var count = Math.Min(512, Count - offset); budget.Work(count);
                Array.Clear(retired, offset, count); offset += count;
            }
        }
        finally
        {
            // Cleanup cannot invoke another fallible budget checkpoint. The
            // new owned buffer already retains any reference-bearing elements.
            Array.Clear(retired); retired = [];
            if (retiredBytes != 0) budget.Release(retiredBytes);
        }
    }
    internal void Clear()
    {
        for (var offset = 0; offset < Count;)
        {
            var count = Math.Min(512, Count - offset); budget.Work(count);
            Array.Clear(values, offset, count); offset += count;
        }
        Count = 0;
    }
    internal void RemoveLast()
    {
        if (Count == 0) throw new InvalidOperationException();
        values[--Count] = default;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        Array.Clear(values); values = []; Count = 0;
        if (storage != 0) { var release = storage; storage = 0; budget.Release(release); }
        budget.Release(64);
    }
}
