using System.Diagnostics;

namespace PdfLibrary.Layout;

internal sealed class TableBudget(PdfTableReportOptions options, CancellationToken token, string operation)
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage, units, lines, attempts;
    internal void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= options.Deadline) Fail("Deadline");
    }
    internal void Work(long n = 1)
    {
        Check(); if (n < 0 || n > options.MaxWork - work) Fail("MaxWork"); work += n;
    }
    internal void Storage(long n)
    { Work(); if (n < 0 || n > options.MaxAccountedStorageBytes - storage) Fail("MaxAccountedStorageBytes"); storage += n; }
    internal void Cap(long value, long max, string name) { Check(); if (value > max) Fail(name); }
    internal void Input(int n) { Work(); Cap(checked(units + n), options.MaxInputCodeUnits, "MaxInputCodeUnits"); units += n; }
    internal void Line() { Work(); Cap(++lines, options.MaxLines, "MaxLines"); }
    internal void Attempt() { Work(); Cap(++attempts, options.MaxLayoutAttempts, "MaxLayoutAttempts"); }
    internal void Fail(string name) => throw PdfException.ResourceLimit(operation, name);
}

// Charges both old and new capacities before growth. Conservative cumulative charging
// also accounts temporary objects; it intentionally does not claim physical peak memory.
internal sealed class TableBuffer<T>(TableBudget budget)
{
    private T[] items = [];
    internal int Count { get; private set; }
    internal T this[int index] => items[index];
    internal void Add(T value)
    {
        budget.Work();
        if (Count == items.Length)
        {
            var size = items.Length == 0 ? 4 : checked(items.Length * 2);
            budget.Storage(checked(32L + 16L * size)); var next = new T[size];
            for (var i = 0; i < Count; i++) { budget.Work(); next[i] = items[i]; items[i] = default!; }
            items = next;
        }
        items[Count++] = value;
    }
    internal T[] Finish()
    {
        budget.Storage(checked(32L + 16L * Count)); var result = new T[Count];
        for (var i = 0; i < Count; i++) { budget.Work(); result[i] = items[i]; items[i] = default!; }
        items = []; Count = 0; return result;
    }
}
