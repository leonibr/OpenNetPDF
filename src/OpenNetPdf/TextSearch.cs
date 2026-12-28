using System.Collections;
using System.Diagnostics;

namespace OpenNetPdf;

internal static class TextSearch
{
    internal static IReadOnlyList<PdfTextMatch> Find(PdfPageText page, string query,
        PdfTextSearchOptions options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length == 0) throw new ArgumentException("The query must not be empty.", nameof(query));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxQueryCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxMatches);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxWork);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAccountedStorageBytes);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        var budget = new SearchBudget(options.MaxWork, options.MaxAccountedStorageBytes, options.Deadline, token);
        budget.Check();
        if (query.Length > options.MaxQueryCodeUnits || query.Length > System.Array.MaxLength) throw budget.Limit("MaxQueryCodeUnits");
        for (var i = 0; i < query.Length; i++)
        {
            budget.Work(1);
            if (char.IsLowSurrogate(query[i])) throw new ArgumentException("The query must be well-formed UTF16.", nameof(query));
            if (char.IsHighSurrogate(query[i]))
            {
                budget.Work(1);
                if (++i == query.Length || !char.IsLowSurrogate(query[i])) throw new ArgumentException("The query must be well-formed UTF16.", nameof(query));
            }
        }
        budget.Storage(256);
        budget.Storage(Buffer(query.Length, 4));
        var prefix = new int[query.Length];
        for (var i = 1; i < query.Length; i++)
        {
            budget.Work(1); var matched = prefix[i - 1];
            while (matched > 0)
            {
                budget.Work(1);
                if (query[i] == query[matched]) break;
                budget.Work(1); matched = prefix[matched - 1];
            }
            budget.Work(1);
            if (query[i] == query[matched]) matched++;
            prefix[i] = matched;
        }

        var count = 0;
        Scan(_ =>
        {
            budget.Work(1);
            if (count >= options.MaxMatches || count == System.Array.MaxLength) throw budget.Limit("MaxMatches");
            count++;
        });
        if (count == 0) return System.Array.Empty<PdfTextMatch>();

        var contributingCount = 0;
        for (var i = 0; i < page.Glyphs.Count; i++)
        {
            budget.Work(1);
            if (page.Glyphs[i].Utf16Length != 0) contributingCount++;
        }
        budget.Storage(Buffer(contributingCount, 4));
        var indices = new int[contributingCount];
        var position = 0;
        for (var i = 0; i < page.Glyphs.Count; i++)
        {
            budget.Work(1);
            if (page.Glyphs[i].Utf16Length != 0) indices[position++] = i;
        }
        //128 per match covers its value/reference slot and two fixed association views.
        budget.Storage(Buffer(count, 128));
        var matches = new PdfTextMatch[count];
        var first = 0; var last = 0; var written = 0;
        Scan(start =>
        {
            var end = start + query.Length;
            while (first < indices.Length)
            {
                budget.Work(1); var glyph = page.Glyphs[indices[first]];
                if (glyph.Utf16Start + glyph.Utf16Length > start) break;
                first++;
            }
            if (last < first) last = first;
            while (last < indices.Length)
            {
                budget.Work(1);
                if (page.Glyphs[indices[last]].Utf16Start >= end) break;
                last++;
            }
            budget.Work(1);
            var associated = new IndexView(indices, first, last - first);
            matches[written++] = new(start, query.Length, associated, new QuadView(page.Glyphs, associated), page.RecoveryReport);
        });
        budget.Check();
        return System.Array.AsReadOnly(matches);

        void Scan(Action<int> found)
        {
            var matched = 0;
            for (var i = 0; i < page.Text.Length; i++)
            {
                budget.Work(1);
                while (matched > 0)
                {
                    budget.Work(1);
                    if (page.Text[i] == query[matched]) break;
                    budget.Work(1); matched = prefix[matched - 1];
                }
                budget.Work(1);
                if (page.Text[i] == query[matched]) matched++;
                if (matched != query.Length) continue;
                found(i - query.Length + 1);
                budget.Work(1); matched = prefix[matched - 1];
            }
        }
    }

    private static long Buffer(int capacity, int elementBytes) => (64L + (long)capacity * elementBytes + 7) & ~7L;

    private sealed class SearchBudget(long maximumWork, long maximumStorage, TimeSpan deadline, CancellationToken token)
    {
        private readonly long started = Stopwatch.GetTimestamp();
        private long work, storage;
        internal void Check()
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline");
        }
        internal void Work(long amount)
        {
            Check();
            if (amount > maximumWork - work) throw Limit("MaxWork");
            work += amount;
        }
        internal void Storage(long amount)
        {
            Check();
            if (amount > maximumStorage - storage) throw Limit("MaxAccountedStorageBytes");
            storage += amount;
        }
        internal PdfException Limit(string name) => new("ResourceLimitExceeded", "FindText", name, "PDF-080");
    }

    private sealed class IndexView(int[] indices, int start, int count) : IReadOnlyList<int>
    {
        public int Count => count;
        public int this[int index] => (uint)index < (uint)count ? indices[start + index] : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<int> GetEnumerator() { for (var i = 0; i < count; i++) yield return indices[start + i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class QuadView(IReadOnlyList<PdfTextGlyph> glyphs, IndexView indices) : IReadOnlyList<PdfTextQuad>
    {
        public int Count => indices.Count;
        public PdfTextQuad this[int index] => glyphs[indices[index]].MetricQuad;
        public IEnumerator<PdfTextQuad> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
