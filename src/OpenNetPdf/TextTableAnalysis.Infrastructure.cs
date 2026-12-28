using System.Diagnostics;

namespace OpenNetPdf;

internal static partial class TextTableAnalysis
{
    private static PdfException Unsupported() => new("UnsupportedFeature", "AnalyzeTables", featureId: "PDF-031");
    private static InvalidOperationException InvalidSource() => new("The immutable layout has inconsistent line or fragment geometry.");
    private static double Number(double value) => double.IsFinite(value) ? value : throw Unsupported();
    private static double Ratio(double value, double scale)
    {
        var answer = Number(value / scale);
        if (value != 0 && answer == 0) throw Unsupported();
        return answer;
    }

    private sealed class Budget
    {
        private readonly long maxWork, maxStorage, started = Stopwatch.GetTimestamp();
        private readonly TimeSpan deadline;
        private readonly CancellationToken token;
        private long work, storage;
        private int sinceCheck;
        internal Budget(PdfTableAnalysisOptions options, CancellationToken token)
        {
            maxWork = options.MaxWork; maxStorage = options.MaxAccountedStorageBytes;
            deadline = options.Deadline; this.token = token; Storage(1024);
        }
        internal PdfException Limit(string name) => new("ResourceLimitExceeded", "AnalyzeTables", name, "PDF-080");
        internal void Check()
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) > deadline) throw Limit("Deadline");
        }
        internal void Work(long amount)
        {
            if (amount < 0 || amount > maxWork - work) throw Limit("MaxWork");
            while (amount != 0)
            {
                var part = (int)Math.Min(amount, 1024 - sinceCheck);
                amount -= part; work += part; sinceCheck += part;
                if (sinceCheck == 1024) { Check(); sinceCheck = 0; }
            }
        }
        internal void Storage(long bytes)
        {
            if (bytes < 0 || bytes > maxStorage - storage) throw Limit("MaxAccountedStorageBytes");
            storage += bytes;
        }
        internal void Release(long bytes) => storage -= bytes;
        internal T[] Allocate<T>(int count, int size)
        {
            if ((uint)count > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            if (count == 0) return Array.Empty<T>();
            Storage(32L + (long)count * size); Work(count); return new T[count];
        }
    }

    private sealed class Buffer<T>
    {
        private T[] values = [];
        private readonly Budget budget;
        private readonly int size;
        internal int Count { get; private set; }
        internal T this[int index] { get => values[index]; set => values[index] = value; }
        internal Buffer(Budget budget, int size) { budget.Storage(48); this.budget = budget; this.size = size; }
        internal void Add(T value)
        {
            budget.Work(2);
            if (Count == values.Length)
            {
                var capacity = (int)Math.Min(Array.MaxLength, Math.Max(4L, (long)Count * 2));
                if (capacity <= Count) throw budget.Limit("MaxAccountedStorageBytes");
                var replacement = budget.Allocate<T>(capacity, size);
                for (var i = 0; i < Count; i++) { budget.Work(1); replacement[i] = values[i]; }
                var oldLength = values.Length; values = replacement;
                if (oldLength != 0) budget.Release(32L + (long)oldLength * size);
            }
            values[Count++] = value;
        }
        internal T[] Snapshot()
        {
            var copy = budget.Allocate<T>(Count, size);
            for (var i = 0; i < Count; i++) { budget.Work(1); copy[i] = values[i]; }
            return copy;
        }
    }

    private static void Sort<T>(T[] values, Comparison<T> comparison, Budget budget)
    {
        for (var i = values.Length / 2 - 1; i >= 0; i--) Sift(values, i, values.Length, comparison, budget);
        for (var end = values.Length - 1; end > 0; end--)
        {
            budget.Work(3); (values[0], values[end]) = (values[end], values[0]);
            Sift(values, 0, end, comparison, budget);
        }
    }
    private static void Sift<T>(T[] values, int root, int count, Comparison<T> compare, Budget budget)
    {
        while (root < count / 2)
        {
            budget.Work(6); var child = root * 2 + 1;
            if (child + 1 < count && compare(values[child], values[child + 1]) < 0) child++;
            if (compare(values[root], values[child]) >= 0) return;
            budget.Work(3); (values[root], values[child]) = (values[child], values[root]); root = child;
        }
    }

    private struct Extents
    {
        private bool has;
        private double left, bottom, right, top;
        internal void Add(PdfPageBox value, Budget budget)
        {
            budget.Work(8);
            if (!has) { left = value.Left; bottom = value.Bottom; right = value.Right; top = value.Top; has = true; }
            else { left = Math.Min(left, value.Left); bottom = Math.Min(bottom, value.Bottom);
                right = Math.Max(right, value.Right); top = Math.Max(top, value.Top); }
            _ = Number(right - left); _ = Number(top - bottom);
        }
        internal PdfPageBox? Box(Budget budget)
        {
            if (!has) return null;
            budget.Storage(56); return new(left, bottom, right, top);
        }
    }
}
