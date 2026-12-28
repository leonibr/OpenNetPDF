using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private interface IFontCodeStorage { void Clear(); }

    private FontCodeMap<T> CreateCompactFontCodeMap<T>()
    {
        var map = new FontCodeMap<T>(budget, compact: true, pooled: RecycleAsyncSyntax);
        if (RecycleAsyncSyntax) TrackSyntaxRental(map);
        return map;
    }

    private sealed class FontCodeMap<T> : IFontCodeStorage
    {
        private const int CodesPerBlock = 8;

        [InlineArray(CodesPerBlock)]
        private struct CodeSlots { private T first; }

        private sealed class CodeBlock
        {
            internal CodeSlots Values;
            internal uint Present;
        }

        private sealed class CodeComparer(ReaderBudget budget) : IComparer<int>
        {
            public int Compare(int left, int right) { budget.Work(1); return left.CompareTo(right); }
        }

        private readonly ReaderBudget budget;
        private readonly bool pooled;
        private KeyValuePair<int, T>[]? ordered;
        private int count, capacity;
        private SortedDictionary<int, T>? tree;
        private SortedDictionary<int, CodeBlock>? blocks;

        internal FontCodeMap(ReaderBudget budget, bool compact = false, bool pooled = false)
        {
            this.budget = budget;
            this.pooled = pooled;
            if (compact) ordered = [];
            else tree = new(new CodeComparer(budget));
        }

        internal int Count => tree?.Count ?? count;

        internal void Add(int code, T value) => Set(code, value, replace: false);
        internal T this[int code] { set => Set(code, value, replace: true); }

        private void Set(int code, T value, bool replace)
        {
            if (ordered is { } entries)
            {
                if (count != 0) budget.Work(1);
                var last = count == 0 ? int.MinValue : entries[count - 1].Key;
                if (last <= code)
                {
                    if (count != 0 && last == code)
                    {
                        if (!replace) throw new ArgumentException("A font code already exists.", nameof(code));
                        entries[count - 1] = new(code, value);
                    }
                    else
                    {
                        if (count == capacity) Grow(entries);
                        ordered![count++] = new(code, value);
                    }
                    return;
                }

                // Indexed insertion into a long array could shift the entire
                // map on every write. Fall back once for unordered declarations.
                // The per-entry reservations cover the list and tree together.
                var promoted = new SortedDictionary<int, CodeBlock>(new CodeComparer(budget));
                for (var i = 0; i < count; i++)
                {
                    budget.Work(1);
                    var entry = entries[i];
                    SetBlock(promoted, entry.Key, entry.Value, replace: false);
                }
                ordered = null;
                Retire(entries);
                blocks = promoted;
            }

            if (blocks is { } grouped)
            {
                if (SetBlock(grouped, code, value, replace)) count++;
            }
            else if (replace) tree![code] = value;
            else tree!.Add(code, value);
        }

        private bool SetBlock(SortedDictionary<int, CodeBlock> grouped, int code, T value, bool replace)
        {
            var index = code / CodesPerBlock;
            if (!grouped.TryGetValue(index, out var block))
            {
                // Cover one block and tree node even for a sparsely used block.
                budget.Storage(64);
                block = new CodeBlock();
                grouped.Add(index, block);
            }
            budget.Work(1);
            int slot = code % CodesPerBlock;
            uint bit = 1U << slot;
            bool exists = (block.Present & bit) != 0;
            if (exists && !replace) throw new ArgumentException("A font code already exists.", nameof(code));
            block.Values[slot] = value;
            block.Present |= bit;
            return !exists;
        }

        private void Grow(KeyValuePair<int, T>[] previous)
        {
            if (count != 0) budget.Work(count);
            var nextCapacity = capacity == 0 ? 4 : checked(capacity * 2);
            var next = pooled
                ? ArrayPool<KeyValuePair<int, T>>.Shared.Rent(nextCapacity)
                : new KeyValuePair<int, T>[nextCapacity];
            previous.AsSpan(0, count).CopyTo(next);
            ordered = next;
            capacity = nextCapacity;
            Retire(previous);
        }

        private void Retire(KeyValuePair<int, T>[] entries)
        {
            if (pooled && entries.Length != 0)
                ArrayPool<KeyValuePair<int, T>>.Shared.Return(entries, clearArray: true);
        }

        internal bool ContainsKey(int code) => TryGetValue(code, out _);

        internal bool TryGetValue(int code, out T value)
        {
            if (tree is not null) return tree.TryGetValue(code, out value!);
            if (blocks is { } grouped)
            {
                budget.Work(1);
                int slot = code % CodesPerBlock;
                if (grouped.TryGetValue(code / CodesPerBlock, out var block) && (block.Present & (1U << slot)) != 0)
                {
                    value = block.Values[slot];
                    return true;
                }
                value = default!;
                return false;
            }
            var entries = ordered!;
            var low = 0;
            var high = count - 1;
            while (low <= high)
            {
                var index = low + (high - low) / 2;
                var entry = entries[index];
                budget.Work(1);
                if (entry.Key == code) { value = entry.Value; return true; }
                if (entry.Key < code) low = index + 1;
                else high = index - 1;
            }
            value = default!;
            return false;
        }

        public void Clear()
        {
            if (ordered is { } entries)
            {
                ordered = [];
                capacity = count = 0;
                Retire(entries);
            }
            tree?.Clear();
            if (blocks is not null) { blocks.Clear(); count = 0; }
        }

        public Enumerator GetEnumerator() => new(this);

        public struct Enumerator
        {
            private readonly KeyValuePair<int, T>[]? ordered;
            private readonly int count;
            private int index;
            private SortedDictionary<int, T>.Enumerator tree;
            private SortedDictionary<int, CodeBlock>.Enumerator blocks;
            private readonly bool grouped;
            private uint remaining;
            private int slot;

            internal Enumerator(FontCodeMap<T> map)
            {
                ordered = map.ordered;
                count = map.count;
                index = -1;
                grouped = map.blocks is not null;
                if (grouped) blocks = map.blocks!.GetEnumerator();
                else if (ordered is null) tree = map.tree!.GetEnumerator();
            }

            public readonly KeyValuePair<int, T> Current => grouped
                ? new(blocks.Current.Key * CodesPerBlock + slot, blocks.Current.Value.Values[slot])
                : ordered is null ? tree.Current : ordered[index];

            public bool MoveNext()
            {
                if (!grouped) return ordered is null ? tree.MoveNext() : ++index < count;
                if (remaining == 0)
                {
                    if (!blocks.MoveNext()) return false;
                    remaining = blocks.Current.Value.Present;
                }
                slot = BitOperations.TrailingZeroCount(remaining);
                remaining &= remaining - 1;
                return true;
            }

            public void Dispose()
            {
                if (grouped) blocks.Dispose();
                else if (ordered is null) tree.Dispose();
            }
        }
    }
}
