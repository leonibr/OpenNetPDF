namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // The callback is synchronous and must not retain these borrowed projections.
    // This path never enters ImportCopier or allocates a second profile payload.
    private void CompareSourceOutputIntents(SourceOutputIntentList list,
        Action<CopiedPdfOutputIntent[]> compare, long origin)
        => CompareSourceOutputIntentsCore(list, compare, origin, false).GetAwaiter().GetResult();

    private ValueTask CompareSourceOutputIntentsAsync(SourceOutputIntentList list,
        Action<CopiedPdfOutputIntent[]> compare, long origin)
        => CompareSourceOutputIntentsCore(list, compare, origin, true);

    private async ValueTask CompareSourceOutputIntentsCore(SourceOutputIntentList list,
        Action<CopiedPdfOutputIntent[]> compare, long origin, bool asynchronous)
    {
        budget.Storage(4096, origin);
        OutputIntentComparisonScope? scope = null;
        try
        {
            scope = new(this, origin);
            scope.Reserve(checked(64L + 8L * list.Items.Length));
            scope.Items = new CopiedPdfOutputIntent[list.Items.Length];
            for (var i = 0; i < list.Items.Length; i++)
            {
                budget.Work(1, origin);
                var source = list.Items[i];
                scope.Reserve(256);
                var item = new CopiedPdfOutputIntent
                {
                    Subtype = source.Subtype, Identifier = source.Identifier,
                    Condition = source.Condition, Registry = source.Registry, Info = source.Info,
                    ProfileBytes = source.ProfileBytes
                };
                scope.Items[i] = item;
                if (source.ProfileReference is null) continue;
                var alternate = source.ProfileAlternate;
                var entryCount = alternate is null ? 1 : 2;
                scope.Reserve(checked(256L + 64L + 16L * entryCount + 128L));
                var entries = scope.Entries(entryCount);
                entries[0] = new(scope.Bytes("N"u8), new(CopiedPdfKind.Number,
                    integer: source.ProfileFacts.Components));
                item.Profile = new(CopiedPdfKind.Dictionary, entries: entries);
                if (alternate is not null)
                {
                    var projected = await ProjectOutputAlternate(alternate.Resolved, scope, 0, asynchronous).ConfigureAwait(false);
                    entries[1] = new(scope.Bytes("Alternate"u8), projected);
                }
            }
            budget.Check(origin);
            compare(scope.Items);
        }
        finally
        {
            // Clear roots, including the borrowed payloads/text, before refunding.
            scope?.Dispose(); scope = null; list = null!; compare = null!;
            budget.ReleaseStorage(4096);
        }
    }

    private sealed class OutputIntentComparisonScope(BlankPageParser owner, long origin) : IDisposable
    {
        internal CopiedPdfOutputIntent[] Items = [];
        internal readonly long Origin = origin;
        private long storage;
        private Buffer? buffers;
        private sealed class Buffer(System.Array value, Buffer? next)
        {
            internal System.Array? Value = value;
            internal Buffer? Next = next;
        }

        internal void Reserve(long amount)
        {
            owner.budget.Storage(amount, Origin);
            storage = checked(storage + amount);
        }

        internal CopiedPdfEntry[] Entries(int count)
        {
            Reserve(checked(192L + 16L * count));
            var value = new CopiedPdfEntry[count]; buffers = new(value, buffers); return value;
        }

        internal CopiedPdfValue[] Values(int count)
        {
            Reserve(checked(192L + 8L * count));
            var value = new CopiedPdfValue[count]; buffers = new(value, buffers); return value;
        }

        internal byte[] Bytes(ReadOnlySpan<byte> source)
        {
            var value = Bytes(source.Length); source.CopyTo(value); return value;
        }

        internal byte[] Bytes(int count)
        {
            Reserve(checked(192L + count));
            var value = new byte[count]; buffers = new(value, buffers); return value;
        }

        public void Dispose()
        {
            foreach (var item in Items)
            {
                if (item is null) continue;
                item.Identifier = null!; item.Condition = item.Registry = item.Info = null;
                item.ProfileBytes = []; item.Profile = null; item.Native = null!;
            }
            Items = [];
            // Includes partially assembled descendants when resolution failed.
            while (buffers is { } buffer)
            {
                buffers = buffer.Next; buffer.Next = null;
                System.Array.Clear(buffer.Value!); buffer.Value = null;
            }
            var released = storage; storage = 0;
            owner.budget.ReleaseStorage(released);
        }
    }

    private async ValueTask<CopiedPdfValue> ProjectOutputAlternate(Value raw,
        OutputIntentComparisonScope scope, int depth, bool asynchronous)
    {
        var origin = scope.Origin;
        budget.Work(1, origin);
        if (depth > 3) throw MalformedColor(origin);
        // Includes the state machine and value node. All descendants remain
        // charged until the callback and the entire temporary graph are dropped.
        scope.Reserve(768);
        var value = asynchronous ? await PatternResolveAsync(raw).ConfigureAwait(false) : PatternResolve(raw);
        switch (value)
        {
            case Null: return new(CopiedPdfKind.Null);
            case Number number:
            {
                if (number.Integer is { } integer) return new(CopiedPdfKind.Number, integer: integer);
                if (number.SourceToken is not { } token) throw MalformedColor(origin);
                var bytes = scope.Bytes(token.Length);
                for (var i = 0; i < bytes.Length; i++)
                {
                    budget.Work(1, origin);
                    var digit = token[i];
                    if (digit is not (>= '0' and <= '9') and not '+' and not '-' and not '.') throw MalformedColor(origin);
                    bytes[i] = (byte)digit;
                }
                return new(CopiedPdfKind.Number, bytes: bytes);
            }
            case Name name:
                if (depth != 0 && depth != 1 || name.Bytes.Length > 10) throw MalformedColor(origin);
                // Names are already owned by the admitted source graph.
                return new(CopiedPdfKind.Name, bytes: name.Bytes);
            case Array array:
            {
                if (array.Items.Count > (depth == 0 ? 2 : 9)) throw MalformedColor(origin);
                var items = scope.Values(array.Items.Count);
                for (var i = 0; i < items.Length; i++)
                    items[i] = await ProjectOutputAlternate(array.Items[i], scope, depth + 1, asynchronous).ConfigureAwait(false);
                return new(CopiedPdfKind.Array, items: items);
            }
            case Dictionary dictionary:
            {
                if (depth != 1) throw MalformedColor(origin);
                var count = 0;
                foreach (var entry in dictionary.Items)
                {
                    budget.Work(1, origin);
                    if (entry.Value is Null) continue;
                    if (!OutputComparisonCieKey(entry.Key)) throw MalformedColor(origin);
                    if (++count > 5) throw MalformedColor(origin);
                }
                var entries = scope.Entries(count); var at = 0;
                foreach (var entry in dictionary.Items)
                {
                    budget.Work(1, origin);
                    if (entry.Value is Null) continue;
                    entries[at++] = new(entry.Key,
                        await ProjectOutputAlternate(entry.Value, scope, depth + 1, asynchronous).ConfigureAwait(false));
                }
                return new(CopiedPdfKind.Dictionary, entries: entries);
            }
            default: throw MalformedColor(origin);
        }
    }

    private bool OutputComparisonCieKey(byte[] key)
        => Matches(key, "WhitePoint") || Matches(key, "BlackPoint") || Matches(key, "Gamma")
            || Matches(key, "Matrix") || Matches(key, "Range");
}
