using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace OpenNetPdf.Layout;

internal sealed class FlowBudget(PdfFlowLayoutOptions options, CancellationToken token, string operation)
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage;
    private int attempts;
    internal sealed class AllocationScope { internal long Storage; internal bool Released; }
    private AllocationScope? currentScope;
    internal AllocationScope? CurrentScope => currentScope;
    internal AllocationScope BeginScope()
    {
        StorageFor(64, null); var scope = new AllocationScope(); currentScope = scope; return scope;
    }
    internal void ReleaseScope(AllocationScope scope)
    {
        if (scope.Released) return;
        storage -= scope.Storage; scope.Storage = 0; scope.Released = true;
        if (ReferenceEquals(currentScope, scope)) currentScope = null;
    }
    internal long RemainingWork => options.MaxWork - work;
    internal TimeSpan RemainingTime { get { Check(); return options.Deadline - Stopwatch.GetElapsedTime(started); } }
    internal void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= options.Deadline) Fail("Deadline");
    }
    internal void Work(long amount = 1)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        while (amount != 0)
        {
            Check(); var step = Math.Min(1024, amount);
            if (step > options.MaxWork - work) Fail("MaxWork");
            work += step; amount -= step;
        }
    }
    internal void Storage(long amount) => StorageFor(amount, currentScope);
    internal void StorageFor(long amount, AllocationScope? scope)
    {
        Check();
        if (amount < 0 || amount > options.MaxAccountedStorageBytes - storage) Fail("MaxAccountedStorageBytes");
        storage += amount;
        if (scope is not null) scope.Storage += amount;
    }
    internal void Release(long amount) => ReleaseFor(amount, currentScope);
    internal void ReleaseFor(long amount, AllocationScope? scope)
    { storage -= amount; if (scope is not null) scope.Storage -= amount; }
    internal void Attempt() { Work(); Cap((long)attempts + 1, options.MaxLayoutAttempts, "MaxLayoutAttempts"); attempts++; }
    internal void Cap(long value, long cap, string name) { Check(); if (value > cap) Fail(name); }
    internal void Fail(string name) => throw PdfException.ResourceLimit(operation, name);
    internal string Copy(string text)
    {
        ArgumentNullException.ThrowIfNull(text); Storage(checked(64L + 4L * text.Length));
        var chars = new char[text.Length];
        for (var i = 0; i < chars.Length; i++)
        {
            Work(); chars[i] = text[i];
            if (char.IsHighSurrogate(chars[i]))
            {
                if (i + 1 >= chars.Length || !char.IsLowSurrogate(text[i + 1]))
                    throw new ArgumentException("Ill-formed UTF16.");
                Work(); chars[++i] = text[i];
            }
            else if (char.IsLowSurrogate(chars[i])) throw new ArgumentException("Ill-formed UTF16.");
        }
        var result = new string(chars); Release(32L + 2L * chars.Length); return result;
    }
    internal string Slice(string text, int start, int length)
    { Work(length); Storage(32L + 2L * length); return text.Substring(start, length); }
    internal T[] Array<T>(int count)
    { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); Storage(Bytes<T>(count)); return new T[count]; }
    internal T[] ArrayFor<T>(int count, AllocationScope? scope)
    { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); StorageFor(Bytes<T>(count), scope); return new T[count]; }
    internal static long Bytes<T>(int count) => checked(32L + (long)Unsafe.SizeOf<T>() * count);
    internal bool Equal(string left, string right)
    {
        Work(); if (left.Length != right.Length) return false;
        for (var i = 0; i < left.Length; i++) { Work(); if (left[i] != right[i]) return false; }
        return true;
    }
}

internal sealed class FlowBuffer<T>(FlowBudget budget)
{
    private T[] values = [];
    private readonly FlowBudget.AllocationScope? scope = budget.CurrentScope;
    internal int Count { get; private set; }
    internal T this[int index] { get => values[index]; set => values[index] = value; }
    internal void Add(T item)
    {
        budget.Work(2); // Includes later clearing of this retained slot.
        if (Count == values.Length)
        {
            var capacity = checked(Math.Max(4, values.Length * 2));
            var next = budget.ArrayFor<T>(capacity, scope);
            for (var i = 0; i < Count; i++) { budget.Work(); next[i] = values[i]; }
            if (values.Length != 0) budget.ReleaseFor(FlowBudget.Bytes<T>(values.Length), scope);
            values = next;
        }
        values[Count++] = item;
    }
    internal T[] Freeze()
    {
        var result = budget.ArrayFor<T>(Count, scope);
        for (var i = 0; i < Count; i++) { budget.Work(); result[i] = values[i]; }
        if (values.Length != 0) budget.ReleaseFor(FlowBudget.Bytes<T>(values.Length), scope);
        values = []; Count = 0; return result;
    }
    internal T Pop()
    {
        budget.Work(); if (Count == 0) throw new InvalidOperationException();
        var index = --Count; var value = values[index]; values[index] = default!; return value;
    }
    internal void Clear()
    {
        // Clearing must complete during failed-operation cleanup, including cancellation.
        for (var i = 0; i < Count; i++) values[i] = default!;
        if (values.Length != 0) budget.ReleaseFor(FlowBudget.Bytes<T>(values.Length), scope);
        values = []; Count = 0;
    }
}
