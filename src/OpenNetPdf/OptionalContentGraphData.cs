using System.Runtime.CompilerServices;

namespace OpenNetPdf;

// Copies admitted declarative data. Semantic policy stays in the owner validator;
// this boundary owns storage, finite traversal and caller-independent snapshots.
internal static partial class OptionalContentGraphData
{
    internal static PdfOptionalContent Copy(PdfOptionalContent source, OptionalContentResourceLimits limits,
        Action<long> work, Action<long> signedStorage, Action checkpoint, string operation,
        out long ownedStorage)
    {
        ArgumentNullException.ThrowIfNull(source);
        ownedStorage = 0;
        CopyContext? context = null;
        PdfOptionalContent? candidate = null;
        bool header = false;
        try
        {
            checkpoint(); signedStorage(512); header = true;
            context = new(limits, work, signedStorage, checkpoint, operation);
            candidate = context.Build(source);
            context.ClearScratch();
            ownedStorage = context.OwnedStorage;
            context.OwnedStorage = 0;
            return candidate;
        }
        catch
        {
            candidate = null;
            context?.ClearScratch();
            if (context is not null)
            {
                long bytes = context.OwnedStorage; context.OwnedStorage = 0;
                if (bytes != 0) signedStorage(-bytes);
            }
            throw;
        }
        finally
        {
            candidate = null; context = null;
            if (header) signedStorage(-512);
        }
    }

    private struct CopySlot
    {
        internal object? Source, Copy;
        internal int Height;
        internal bool Active;
    }

    private sealed partial class CopyContext
    {
        private readonly OptionalContentResourceLimits limits;
        private readonly Action<long> work, storage;
        private readonly Action checkpoint;
        private readonly string operation;
        private CopySlot[]? slots;
        private int slotCount, nodes;
        private long slotStorage, frameStorage, textBytes;
        internal long OwnedStorage;

        internal CopyContext(OptionalContentResourceLimits limits, Action<long> work,
            Action<long> storage, Action checkpoint, string operation)
        { this.limits = limits; this.work = work; this.storage = storage; this.checkpoint = checkpoint; this.operation = operation; }

        private PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        private static ArgumentException Changed() => new("The optional-content graph has an invalid snapshot shape.", "content");
        private void Step(long count = 1) { checkpoint(); work(count); }
        private void Node(long count = 1)
        {
            Step(count);
            if (count < 0 || count > limits.MaxOptionalContentNodes - (long)nodes) throw Limit("MaxOptionalContentNodes");
            nodes += (int)count;
        }
        private void Depth(int depth)
        { Step(); if (depth > limits.MaxOptionalContentDepth) throw Limit("MaxOptionalContentDepth"); }
        private void Own(long bytes)
        { checkpoint(); storage(bytes); OwnedStorage = checked(OwnedStorage + bytes); }
        private T[] OwnedArray<T>(int count, int elementBytes = 8)
        {
            if (count < 0 || count > System.Array.MaxLength) throw Changed();
            Node(count); Own(checked(96L + (long)elementBytes * count));
            return new T[count];
        }
        private void CheckCount(int count, int cap, string name)
        { Step(); if (count < 0) throw Changed(); if (count > cap) throw Limit(name); }

        private int Find(object source)
        {
            if (slots is null) return -1;
            int index = RuntimeHelpers.GetHashCode(source) & (slots.Length - 1);
            while (true)
            {
                Step();
                if (slots[index].Source is null) return -1;
                if (ReferenceEquals(slots[index].Source, source)) return index;
                index = (index + 1) & (slots.Length - 1);
            }
        }

        private void GrowSlots()
        {
            int capacity = slots is null ? 8 : slots.Length <= (1 << 28) ? slots.Length * 2 : throw Limit("MaxAccountedStorageBytes");
            long bytes = checked(64L + 32L * capacity);
            Step(checked(2L * capacity)); storage(bytes);
            CopySlot[]? candidate = null;
            bool adopted = false;
            try
            {
                candidate = new CopySlot[capacity];
                if (slots is not null)
                    for (int i = 0; i < slots.Length; i++)
                    {
                        Step(); var entry = slots[i]; if (entry.Source is null) continue;
                        int at = RuntimeHelpers.GetHashCode(entry.Source) & (capacity - 1);
                        while (candidate[at].Source is not null) { Step(); at = (at + 1) & (capacity - 1); }
                        candidate[at] = entry;
                    }
                var old = slots; long released = slotStorage;
                slots = candidate; candidate = null; slotStorage = bytes; adopted = true;
                if (old is not null) System.Array.Clear(old); old = null;
                if (released != 0) storage(-released);
            }
            finally
            {
                if (candidate is not null) System.Array.Clear(candidate); candidate = null;
                if (!adopted) storage(-bytes);
            }
        }

        private void Remember(object source, object? copy, int height, bool active = false)
        {
            if (slots is null || slotCount >= slots.Length / 2) GrowSlots();
            int at = RuntimeHelpers.GetHashCode(source) & (slots!.Length - 1);
            while (slots[at].Source is not null) { Step(); at = (at + 1) & (slots.Length - 1); }
            slots[at] = new CopySlot { Source = source, Copy = copy, Height = height, Active = active }; slotCount++;
        }

        private T? Existing<T>(object source) where T : class
        {
            int at = Find(source);
            if (at < 0) return null;
            if (slots![at].Active) throw Changed();
            return slots[at].Copy as T ?? throw Changed();
        }

        private string Text(string? source)
        {
            if (source is null) throw Changed();
            if (Existing<string>(source) is { } cached) return cached;
            Node(); long bytes = 0;
            for (int i = 0; i < source.Length; i++)
            {
                Step(); int scalar = source[i];
                if (scalar is >= 0xd800 and <= 0xdbff)
                {
                    if (++i >= source.Length || source[i] is < '\udc00' or > '\udfff') throw Changed();
                    Step(); scalar = 0x10000 + ((scalar - 0xd800) << 10) + source[i] - 0xdc00;
                }
                else if (scalar is >= 0xdc00 and <= 0xdfff) throw Changed();
                bytes += scalar < 0x80 ? 1 : scalar < 0x800 ? 2 : scalar < 0x10000 ? 3 : 4;
                if (bytes > limits.MaxOptionalContentTextBytes - textBytes) throw Limit("MaxOptionalContentTextBytes");
            }
            Own(checked(32L + 2L * source.Length));
            string result = string.Create(source.Length, (Source: source, Context: this), static (output, state) =>
            {
                for (int i = 0; i < output.Length; i++) { state.Context.Step(); output[i] = state.Source[i]; }
            });
            textBytes += bytes; Remember(source, result, 1); return result;
        }
        private string? NullableText(string? source) => source is null ? null : Text(source);
        private string[] Strings(IReadOnlyList<string>? source)
        {
            if (source is null) throw Changed();
            var result = OwnedArray<string>(source.Count);
            for (int i = 0; i < result.Length; i++) { Step(); result[i] = Text(source[i]); }
            return result;
        }

        internal void ClearScratch()
        {
            if (slots is not null) System.Array.Clear(slots); slots = null;
            if (frames is not null) System.Array.Clear(frames); frames = null;
            long bytes = slotStorage + frameStorage; slotStorage = frameStorage = 0; slotCount = 0;
            if (bytes != 0) storage(-bytes);
        }
    }
}
