namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private struct ImageBindingCopyFrame
    {
        internal CopiedPdfValue Source, Destination;
        internal int Next;
    }

    // This copies an already admitted direct value tree. Indirect references
    // remain identity leaves, including references to shared color/mask data.
    private CopiedPdfValue CopyImageBindingValue(ContentInventoryContext context,
        CopiedPdfValue source, out long ownedStorage)
    {
        ownedStorage = 0;
        long retained = 0;
        var frameStorage = ImportArrayStorage(CopiedEmitFrameCapacity,
            System.Runtime.CompilerServices.Unsafe.SizeOf<ImageBindingCopyFrame>());
        ImageBindingCopyFrame[]? frames = null;
        CopiedPdfValue? root = null;
        bool reserved = false;
        try
        {
            context.Storage(frameStorage); reserved = true;
            // Includes initialization and bounded finally cleanup, which must
            // not throw from a fresh cancellation/work charge while unwinding.
            context.Work(2L * CopiedEmitFrameCapacity);
            frames = new ImageBindingCopyFrame[CopiedEmitFrameCapacity];
            root = Head(source);
            frames[0] = new() { Source = source, Destination = root };
            var depth = 1;
            while (depth != 0)
            {
                context.Work(); ref var frame = ref frames[depth - 1];
                var input = frame.Source; var output = frame.Destination;
                var length = input.Kind == CopiedPdfKind.Array ? input.Items.Length
                    : input.Kind == CopiedPdfKind.Dictionary ? input.Entries.Length : 0;
                if (frame.Next == length) { frames[--depth] = default; continue; }
                if (depth == frames.Length)
                    throw new InvalidOperationException("Copied image metadata exceeds its admitted direct depth.");
                int index = frame.Next++;
                CopiedPdfValue child;
                if (input.Kind == CopiedPdfKind.Array)
                {
                    child = input.Items[index];
                    var copy = Head(child); output.Items[index] = copy;
                    frames[depth++] = new() { Source = child, Destination = copy };
                }
                else
                {
                    var entry = input.Entries[index]; child = entry.Value;
                    var name = Bytes(entry.Name); var copy = Head(child);
                    output.Entries[index] = new(name, copy);
                    frames[depth++] = new() { Source = child, Destination = copy };
                }
            }
            context.Operation.Check(); ownedStorage = retained;
            return root;
        }
        finally
        {
            // The clone debits remain in the outer unpublished operation, which
            // owns rollback on failure. Only workspace is refunded here.
            if (frames is not null) Array.Clear(frames);
            frames = null; root = null;
            if (reserved) context.Storage(-frameStorage);
        }

        void Retain(long bytes)
        {
            context.Storage(bytes); retained = checked(retained + bytes);
        }

        byte[] Bytes(byte[] input)
        {
            context.Work();
            if (input.Length == 0) return Array.Empty<byte>();
            if (input.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", context.Operation.Name);
            Retain(ImportArrayStorage(input.Length, 1)); context.Work(input.Length);
            var copy = new byte[input.Length];
            for (var at = 0; at < input.Length;)
            {
                var count = Math.Min(512, input.Length - at);
                context.Work(count); input.AsSpan(at, count).CopyTo(copy.AsSpan(at, count)); at += count;
            }
            return copy;
        }

        CopiedPdfValue Head(CopiedPdfValue input)
        {
            context.Work();
            if ((uint)input.Kind > (uint)CopiedPdfKind.Reference)
                throw new InvalidOperationException("Copied image metadata has an invalid closed value kind.");
            var bytes = Bytes(input.Bytes);
            CopiedPdfValue[] items = [];
            CopiedPdfEntry[] entries = [];
            if (input.Kind == CopiedPdfKind.Array && input.Items.Length != 0)
            {
                if (input.Items.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", context.Operation.Name);
                Retain(ImportArrayStorage(input.Items.Length, IntPtr.Size)); context.Work(input.Items.Length);
                items = new CopiedPdfValue[input.Items.Length];
            }
            if (input.Kind == CopiedPdfKind.Dictionary && input.Entries.Length != 0)
            {
                if (input.Entries.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", context.Operation.Name);
                Retain(ImportArrayStorage(input.Entries.Length,
                    System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedPdfEntry>())); context.Work(input.Entries.Length);
                entries = new CopiedPdfEntry[input.Entries.Length];
            }
            Retain(128);
            return new(input.Kind, input.Integer, input.Real, bytes, items, entries, input.Target);
        }
    }
}
