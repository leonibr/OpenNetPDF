namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int AttachmentNativeFrameCapacity(Action<long> charge)
    {
        int depth = Math.Max(CopiedEmitFrameCapacity - 1, portfolio?.NativeDepth ?? 0);
        for (var batch = attachmentImports; batch is not null; batch = batch.Next)
        { charge(1); depth = Math.Max(depth, batch.MaxDirectDepth); }
        if (depth >= Array.MaxLength) throw new InvalidOperationException("Attachment direct graph exceeds CLR array capacity.");
        return checked(depth + 1);
    }
    private (long Encoded, long Decoded) AttachmentTotals(AttachmentDefinition? excluded,
        AttachmentDefinition? added, Action<long> charge)
    {
        long encoded = 0, decoded = 0;
        for (int pass = 0; pass < 2; pass++)
            for (var item = pass == 0 ? attachments : added; item is not null; item = item.Next)
            {
                charge(1); if (ReferenceEquals(item, excluded)) continue;
                bool seen = false;
                if (item.NativePayload is { } payload)
                {
                    for (int priorPass = 0; priorPass <= pass && !seen; priorPass++)
                        for (var previous = priorPass == 0 ? attachments : added; previous is not null; previous = previous.Next)
                        {
                            charge(1); if (ReferenceEquals(previous, item)) break;
                            if (!ReferenceEquals(previous, excluded) && ReferenceEquals(previous.NativePayload, payload)) { seen = true; break; }
                        }
                    if (!seen) { encoded = checked(encoded + payload.Object.Stream!.LongLength); decoded = checked(decoded + payload.DecodedBytes); }
                }
                else { encoded = checked(encoded + item.Length); decoded = checked(decoded + item.Length); }
            }
        return (encoded, decoded);
    }

    private CopiedPdfValue? RemapImportedCollection(CopiedPdfValue? root, string? initial, PatternOperation op,
        out long storage, out CopiedPdfObject? target)
    {
        storage = 0; target = null;
        if (root is null || initial is null) return root;
        var dictionary = NativeAttachmentRoot(root, op.Charge, out target);
        if (dictionary.Kind != CopiedPdfKind.Dictionary) throw new InvalidOperationException("Admitted collection is not a dictionary.");
        long size = 2L + 2L * initial.Length;
        if (size > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", op.Name);
        long bytesStorage = 128 + ImportArrayStorage((int)size, 1);
        op.AdmitAttachmentText(size);
        op.Reserve(bytesStorage); storage += bytesStorage;
        var bytes = new byte[checked(2 + 2 * initial.Length)]; bytes[0] = 254; bytes[1] = 255;
        for (int i = 0; i < initial.Length; i++) { op.Charge(1); bytes[2 + 2 * i] = (byte)(initial[i] >> 8); bytes[3 + 2 * i] = (byte)initial[i]; }
        long dictionaryStorage = 128 + ImportArrayStorage(dictionary.Entries.Length, 16);
        op.Reserve(dictionaryStorage); storage += dictionaryStorage;
        var entries = new CopiedPdfEntry[dictionary.Entries.Length];
        for (int i = 0; i < entries.Length; i++)
        { op.Charge(1); var entry = dictionary.Entries[i]; entries[i] = CopiedKey(entry.Name, "D", op.Charge) ? new(entry.Name, new(CopiedPdfKind.String, bytes: bytes)) : entry; }
        var result = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: entries);
        if (target is null) return result;
        target.Value = result; return root;
    }

    // The native graph has its own stable identities, independent of page copy batches.
    // Repeated scans avoid a second retained graph index and remain finite/paid.
    private void MarkNativeAttachments(Action<long> charge, CopiedEmitFrame[] frames,
        AttachmentDefinition? excluded = null, CopiedPdfValue? collection = null,
        AttachmentDefinition? added = null, CopiedAttachmentImport? additional = null)
    {
        charge(frames.Length);
        for (int pass = 0; pass < 2; pass++)
        for (var batch = pass == 0 ? attachmentImports : additional; batch is not null; batch = pass == 0 ? batch.Next : null)
            foreach (var node in batch.Nodes) { charge(1); node.Reachable = false; node.Object.SaveReachable = false; }
        for (int pass = 0; pass < 2; pass++)
        for (var item = pass == 0 ? attachments : added; item is not null; item = item.Next)
        { charge(1); if (!ReferenceEquals(item, excluded) && item.Native is not null) Visit(item.Native, false); }
        if (collection is not null) Visit(collection, false);
        bool changed;
        do
        {
            changed = false;
            for (int pass = 0; pass < 2; pass++)
            for (var batch = pass == 0 ? attachmentImports : additional; batch is not null; batch = pass == 0 ? batch.Next : null)
                foreach (var node in batch.Nodes)
                {
                    charge(1); if (!node.Reachable || node.Object.SaveReachable) continue;
                    node.Object.SaveReachable = true; changed = true; Visit(node.Object.Value, NativeFileSpecification(node.Object, charge) is not null);
                }
        } while (changed);
        Array.Clear(frames);

        void Visit(CopiedPdfValue root, bool filterCi)
        {
            int top = 0; frames[0] = new() { Value = root };
            while (top >= 0)
            {
                charge(1); ref var frame = ref frames[top]; var value = frame.Value!;
                if (value.Kind == CopiedPdfKind.Reference)
                {
                    for (int pass = 0; pass < 2; pass++)
                    for (var batch = pass == 0 ? attachmentImports : additional; batch is not null; batch = pass == 0 ? batch.Next : null)
                        foreach (var node in batch.Nodes) { charge(1); if (ReferenceEquals(node.Object, value.Target)) node.Reachable = true; }
                    frames[top--] = default; continue;
                }
                CopiedPdfValue? child = null;
                if (value.Kind == CopiedPdfKind.Array && frame.Index < value.Items.Length) child = value.Items[frame.Index++];
                else if (value.Kind == CopiedPdfKind.Dictionary && frame.Index < value.Entries.Length)
                {
                    var entry = value.Entries[frame.Index++];
                    if (filterCi && top == 0 && collection is null && CopiedKey(entry.Name, "CI", charge)) continue;
                    child = entry.Value;
                }
                if (child is null) { frames[top--] = default; continue; }
                if (++top >= frames.Length) throw new InvalidOperationException("Admitted attachment direct graph is too deep.");
                frames[top] = new() { Value = child };
            }
        }
    }

    private AttachmentDefinition? NativeFileSpecification(CopiedPdfObject value, Action<long> charge)
    {
        for (var item = attachments; item is not null; item = item.Next)
        {
            charge(1); if (item.Native is null) continue;
            NativeAttachmentRoot(item.Native, charge, out var target);
            if (ReferenceEquals(target, value)) return item;
        }
        return null;
    }

    private void ReleaseUnreachableNativeAttachments()
    {
        CopiedAttachmentImport? previous = null, batch = attachmentImports;
        while (batch is not null)
        {
            long release = 0; bool alive = false;
            foreach (var node in batch.Nodes)
            {
                if (node.Reachable) { alive = true; continue; }
                node.Object.Value = null!; node.Object.Stream = null;
                // The owning array still retains the node/object placeholders.
                // Refund their payload/tree only; wrapper storage remains until
                // the whole batch array can be dropped.
                long placeholders = Math.Min(256, node.Storage);
                release += node.Storage - placeholders; node.Storage = placeholders;
            }
            batch.Storage -= release; liveStorage -= release;
            var next = batch.Next;
            if (!alive)
            {
                if (previous is null) attachmentImports = next; else previous.Next = next;
                long remaining = batch.Storage; batch.Clear(); batch.Next = null; liveStorage -= remaining;
            }
            else previous = batch;
            batch = next;
        }
    }

    private CopiedPdfValue CloneAttachmentValue(CopiedPdfValue value, PatternOperation op, ref long storage,
        string? omittedKey = null, int depth = 0)
    {
        op.Charge(1);
        if (depth >= CopiedEmitFrameCapacity) throw ContentLimit("MaxReferenceTraversalDepth", op.Name);
        op.Reserve(128); storage += 128;
        byte[] bytes = [];
        if (value.Bytes.Length != 0)
        {
            if (value.Kind is CopiedPdfKind.Name or CopiedPdfKind.String) op.AdmitAttachmentText(value.Bytes.Length);
            long size = ImportArrayStorage(value.Bytes.Length, 1); op.Reserve(size); storage += size;
            bytes = new byte[value.Bytes.Length];
            op.OwnPlaintext(bytes);
            for (int at = 0; at < bytes.Length; at += 1024)
            { int n = Math.Min(1024, bytes.Length - at); op.Charge(n); value.Bytes.AsSpan(at, n).CopyTo(bytes.AsSpan(at, n)); }
        }
        CopiedPdfValue[] items = [];
        if (value.Items.Length != 0)
        {
            long size = ImportArrayStorage(value.Items.Length, IntPtr.Size); op.Reserve(size); storage += size;
            items = new CopiedPdfValue[value.Items.Length];
            for (int i = 0; i < items.Length; i++) items[i] = CloneAttachmentValue(value.Items[i], op, ref storage, depth: depth + 1);
        }
        CopiedPdfEntry[] entries = [];
        if (value.Kind == CopiedPdfKind.Dictionary)
        {
            int count = 0;
            foreach (var entry in value.Entries) { op.Charge(1); if (omittedKey is null || !CopiedKey(entry.Name, omittedKey, op.Charge)) count++; }
            long size = ImportArrayStorage(count, 16); op.Reserve(size); storage += size;
            entries = new CopiedPdfEntry[count]; int index = 0;
            foreach (var entry in value.Entries)
            {
                op.Charge(1); if (omittedKey is not null && CopiedKey(entry.Name, omittedKey, op.Charge)) continue;
                size = ImportArrayStorage(entry.Name.Length, 1); op.Reserve(size); storage += size;
                op.AdmitAttachmentText(entry.Name.Length);
                var key = new byte[entry.Name.Length];
                op.OwnPlaintext(key);
                for (int at = 0; at < key.Length; at += 1024)
                { int n = Math.Min(1024, key.Length - at); op.Charge(n); entry.Name.AsSpan(at, n).CopyTo(key.AsSpan(at, n)); }
                entries[index++] = new(key, CloneAttachmentValue(entry.Value, op, ref storage, depth: depth + 1));
            }
        }
        return new(value.Kind, value.Integer, value.Real, bytes, items, entries, value.Target);
    }

    private CopiedPdfValue NativeAttachmentRoot(CopiedPdfValue value, Action<long> charge)
        => NativeAttachmentRoot(value, charge, out _);
    private CopiedPdfValue NativeAttachmentRoot(CopiedPdfValue value, Action<long> charge, out CopiedPdfObject? target)
    {
        target = null;
        for (int depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
        {
            charge(1);
            if (depth >= options.MaxIndirectObjects || value.Target is not { Stream: null })
                throw new InvalidOperationException("An admitted metadata dictionary contains an invalid reference chain.");
            target = value.Target; value = target.Value;
        }
        return value;
    }

    private void RefuseActivatedInitial(CopiedPdfValue? collection, PdfAttachmentNameRemap[] names, PatternOperation op)
    {
        if (collection is null) return;
        var dictionary = NativeAttachmentRoot(collection, op.Charge);
        if (dictionary.Kind != CopiedPdfKind.Dictionary) throw new InvalidOperationException("Invalid admitted collection.");
        CopiedPdfValue? hint = null;
        foreach (var entry in dictionary.Entries) { op.Charge(1); if (CopiedKey(entry.Name, "D", op.Charge)) hint = entry.Value; }
        int depth = 0;
        while (hint?.Kind == CopiedPdfKind.Reference)
        { op.Charge(1); if (++depth > options.MaxIndirectObjects) throw ContentLimit("MaxIndirectObjects", op.Name); hint = hint.Target!.Value; }
        if (hint?.Kind != CopiedPdfKind.String) return;
        for (var item = attachments; item is not null; item = item.Next) if (Matches(item.Name)) Refuse();
        foreach (var mapping in names) if (Matches(mapping.DestinationName)) Refuse();
        bool Matches(string name)
        {
            op.Charge(1);
            if (hint.Bytes.LongLength != 2L + 2L * name.Length || hint.Bytes[0] != 254 || hint.Bytes[1] != 255) return false;
            for (int i = 0; i < name.Length; i++)
            { op.Charge(1); if (hint.Bytes[2 + 2 * i] != name[i] >> 8 || hint.Bytes[3 + 2 * i] != (byte)name[i]) return false; }
            return true;
        }
        void Refuse() => throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-023");
    }
}
