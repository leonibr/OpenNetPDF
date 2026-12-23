using System.Diagnostics;

namespace PdfLibrary.Layout;

internal sealed class LayoutBudget(PdfParagraphLayoutOptions options, CancellationToken token, string operation)
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage;
    internal void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= options.Deadline) Fail("Deadline");
    }
    internal void Work(long amount = 1)
    {
        Check();
        if (amount > options.MaxWork - work) Fail("MaxWork");
        work += amount;
    }
    internal void Storage(long amount)
    {
        Work();
        if (amount > options.MaxAccountedStorageBytes - storage) Fail("MaxAccountedStorageBytes");
        storage += amount;
    }
    internal void Cap(long value, long cap, string name) { Check(); if (value > cap) Fail(name); }
    internal void Fail(string name) => throw PdfException.ResourceLimit(operation, name);
}
