using System.Buffers;
using System.Collections;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class CompactSyntaxMap : IReadOnlyDictionary<byte[], Value>
    {
        private static readonly CompactSyntaxMap?[] available = new CompactSyntaxMap?[128];
        [InlineArray(2)]
        private struct InlineFields { private KeyValuePair<byte[], Value> first; }

        private InlineFields inline;
        private KeyValuePair<byte[], Value>[]? buffer;
        private readonly bool pooled;
        internal IComparer<byte[]> Comparer { get; private set; }
        public int Count { get; private set; }
        public Value this[byte[] key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException();
        public IEnumerable<byte[]> Keys { get { foreach (var entry in this) yield return entry.Key; } }
        public IEnumerable<Value> Values { get { foreach (var entry in this) yield return entry.Value; } }

        internal CompactSyntaxMap(IComparer<byte[]> comparer, bool pooled)
        {
            Comparer = comparer;
            this.pooled = pooled;
        }

        internal static CompactSyntaxMap Rent(IComparer<byte[]> comparer)
        {
            for (var i = 0; i < available.Length; i++)
            {
                if (Interlocked.Exchange(ref available[i], null) is not { } map) continue;
                map.Comparer = comparer;
                return map;
            }
            return new CompactSyntaxMap(comparer, pooled: true);
        }

        internal ReadOnlySpan<KeyValuePair<byte[], Value>> Entries
        {
            get
            {
                if (buffer is { } entries) return entries.AsSpan(0, Count);
                return ((ReadOnlySpan<KeyValuePair<byte[], Value>>)inline)[..Count];
            }
        }

        public bool ContainsKey(byte[] key) => Find(key) >= 0;

        public bool TryGetValue(byte[] key, out Value value)
        {
            var index = Find(key);
            if (index >= 0) { value = Entries[index].Value; return true; }
            value = null!;
            return false;
        }

        // Compare directly so budget exceptions propagate through lookups.
        internal int Find(byte[] key)
        {
            var entries = Entries;
            int low = 0, high = entries.Length - 1;
            while (low <= high)
            {
                var index = low + (high - low) / 2;
                var order = Comparer.Compare(entries[index].Key, key);
                if (order == 0) return index;
                if (order < 0) low = index + 1;
                else high = index - 1;
            }
            return ~low;
        }

        internal void Insert(int index, byte[] key, Value value, ReaderBudget budget, long origin)
        {
            int capacity = buffer?.Length ?? 2;
            if (Count == capacity)
            {
                budget.Work(Count, origin);
                var grown = pooled
                    ? ArrayPool<KeyValuePair<byte[], Value>>.Shared.Rent(CompactDictionaryLimit)
                    : new KeyValuePair<byte[], Value>[capacity * 2];
                Entries.CopyTo(grown);
                ClearFields();
                buffer = grown;
            }

            budget.Work(Count - index, origin);
            Span<KeyValuePair<byte[], Value>> target = buffer is { } fields ? fields : inline;
            target[index..Count].CopyTo(target[(index + 1)..]);
            target[index] = new(key, value);
            Count++;
        }

        internal void Retire() { ClearFields(); Count = 0; }

        internal void Recycle()
        {
            Retire();
            Comparer = null!;
            for (var i = 0; i < available.Length; i++)
                if (Interlocked.CompareExchange(ref available[i], this, null) is null) break;
        }

        private void ClearFields()
        {
            if (buffer is { } retired && pooled)
                ArrayPool<KeyValuePair<byte[], Value>>.Shared.Return(retired, clearArray: true);
            buffer = null;
            inline = default;
        }

        public IEnumerator<KeyValuePair<byte[], Value>> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return buffer is { } fields ? fields[i] : inline[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
