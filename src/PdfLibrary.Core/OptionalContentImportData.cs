namespace PdfLibrary;

internal static partial class OptionalContentImportData
{
    internal static PdfOptionalContent CopyAndMerge(PdfOptionalContent? destination, PdfOptionalContent source,
        string prefix, OptionalContentResourceLimits limits, Action<long> work, Action<long> signedStorage,
        Action checkpoint, string operation, out long ownedStorage)
    {
        ownedStorage = 0; MergeContext? context = null; PdfOptionalContent? temporary = null;
        signedStorage(512);
        try
        {
            context = new(prefix, limits, work, signedStorage, checkpoint, operation);
            temporary = context.Build(destination, source);
            return OptionalContentGraphData.Copy(temporary, limits, work, signedStorage, checkpoint, operation, out ownedStorage);
        }
        finally
        {
            temporary = null; context?.Clear(); context = null; signedStorage(-512);
        }
    }

    private sealed partial class MergeContext
    {
        private readonly string prefix, operation;
        private readonly OptionalContentResourceLimits limits;
        private readonly Action<long> work, storage;
        private readonly Action checkpoint;
        private long scratch;
        private IdSlot[]? ids;
        private int idCount;
        private readonly struct IdSlot(string source, string mapped)
        {
            internal readonly string Source = source, Mapped = mapped;
        }
        internal MergeContext(string prefix, OptionalContentResourceLimits limits, Action<long> work,
            Action<long> storage, Action checkpoint, string operation)
        { this.prefix = prefix; this.limits = limits; this.work = work; this.storage = storage; this.checkpoint = checkpoint; this.operation = operation; }
        private void Step(long count = 1) { checkpoint(); work(count); }
        private void Temp(long bytes) { checkpoint(); storage(bytes); scratch = checked(scratch + bytes); }
        private PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        private PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-023");
        private static InvalidOperationException Invalid() => new("The admitted optional-content snapshot is inconsistent.");
        private T[] Array<T>(int count, int size = 8)
        {
            if ((uint)count > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            Temp(checked(96L + (long)size * count)); Step(count); return new T[count];
        }
        private int Count(long count, int cap, string name)
        { Step(); if (count > cap) throw Limit(name); if (count > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes"); return (int)count; }
        private uint Hash(string value)
        {
            uint hash = 2166136261;
            for (var i = 0; i < value.Length; i++) { Step(); hash = unchecked((hash ^ value[i]) * 16777619); }
            return hash;
        }
        private bool Equal(string a, string b)
        {
            Step(); if (ReferenceEquals(a, b)) return true; if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) { Step(); if (a[i] != b[i]) return false; }
            return true;
        }
        private string Id(string value)
        {
            var hash = Hash(value);
            if (ids is not null)
            {
                int slot = (int)(hash & (uint)(ids.Length - 1));
                while (ids[slot].Source is not null)
                { Step(); if (Equal(ids[slot].Source, value)) return ids[slot].Mapped; slot = (slot + 1) & (ids.Length - 1); }
            }
            if (ids is null || idCount >= ids.Length / 2)
            {
                int capacity = ids is null ? 8 : ids.Length <= (1 << 28) ? ids.Length * 2 : throw Limit("MaxAccountedStorageBytes");
                var next = Array<IdSlot>(capacity, 16);
                if (ids is not null)
                    for (var i = 0; i < ids.Length; i++)
                    {
                        Step(); var entry = ids[i]; if (entry.Source is null) continue;
                        int at = (int)(Hash(entry.Source) & (uint)(capacity - 1));
                        while (next[at].Source is not null) { Step(); at = (at + 1) & (capacity - 1); }
                        next[at] = entry;
                    }
                ids = next;
            }
            long length = prefix.Length + (long)value.Length;
            if (length > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            Temp(checked(32 + 2 * length));
            var mapped = string.Create((int)length, (Prefix: prefix, Value: value, Context: this), static (output, state) =>
            {
                for (var i = 0; i < output.Length; i++)
                { state.Context.Step(); output[i] = i < state.Prefix.Length ? state.Prefix[i] : state.Value[i - state.Prefix.Length]; }
            });
            int target = (int)(hash & (uint)(ids!.Length - 1));
            while (ids[target].Source is not null) { Step(); target = (target + 1) & (ids.Length - 1); }
            ids[target] = new(value, mapped); idCount++; return mapped;
        }
        private T[] Borrow<T>(IReadOnlyList<T> source, int size = 8)
        {
            var result = Array<T>(source.Count, size);
            for (var i = 0; i < result.Length; i++) { Step(); result[i] = source[i]; }
            return result;
        }
        private string[] Map(IReadOnlyList<string> source)
        {
            var result = Array<string>(source.Count);
            for (var i = 0; i < result.Length; i++) { Step(); result[i] = Id(source[i]); }
            return result;
        }
        private T[] Join<T>(IReadOnlyList<T> first, IReadOnlyList<T> second)
        {
            var result = Array<T>(Count(first.Count + (long)second.Count, int.MaxValue, "MaxOptionalContentNodes"));
            for (var i = 0; i < result.Length; i++) { Step(); result[i] = i < first.Count ? first[i] : second[i - first.Count]; }
            return result;
        }
        private bool SameIntents(IReadOnlyList<string> first, IReadOnlyList<string> second)
        {
            // Sets, not list order. Names use exact ordinal matching.
            return Includes(first, second) && Includes(second, first);
        }
        private bool Includes(IReadOnlyList<string> first, IReadOnlyList<string> second)
        {
            for (var i = 0; i < first.Count; i++)
            {
                Step(); bool found = false;
                for (var j = 0; j < second.Count; j++) { Step(); if (Equal(first[i], second[j])) { found = true; break; } }
                if (!found) return false;
            }
            return true;
        }
        internal void Clear()
        {
            if (ids is not null) System.Array.Clear(ids); ids = null;
            ClearTrees(); long bytes = scratch; scratch = 0;
            if (bytes != 0) storage(-bytes);
        }
    }
}
