namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class AttachmentTreeFrame(Dictionary dictionary, Array? kids, int depth, int start)
    {
        internal Dictionary Dictionary = dictionary;
        internal Array? Kids = kids;
        internal int Depth = depth, Start = start, Next;
        internal byte[]? First, Last;
    }
    private sealed class AttachmentTextComparer(SourceAttachmentContext context) : IComparer<string>
    {
        public int Compare(string? left, string? right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left is null) return -1; if (right is null) return 1;
            for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
            {
                context.Owner.budget.Work(1, context.Origin);
                int order = left[i].CompareTo(right[i]); if (order != 0) return order;
            }
            return left.Length.CompareTo(right.Length);
        }
    }

    private async ValueTask ReadAttachmentTree(SourceAttachmentContext context, Value raw)
    {
        var stack = new List<AttachmentTreeFrame>();
        var visited = new HashSet<Dictionary>(ReferenceEqualityComparer.Instance);
        var identities = new SortedDictionary<string, SourceAttachmentEntry>(new AttachmentTextComparer(context));
        byte[]? previous = null;
        int entries = 0;
        try
        {
            await Enter(raw, 1).ConfigureAwait(false);
            while (stack.Count != 0)
            {
                var frame = stack[^1]; budget.Work(1, context.Origin);
                if (frame.Kids is { } kids && frame.Next < kids.Items.Count)
                {
                    if (kids.Items[frame.Next++] is not Reference reference) throw AttachmentMalformed(context.Origin);
                    await Enter(reference, frame.Depth + 1).ConfigureAwait(false);
                    continue;
                }
                if (await AttachmentOptional(context, frame.Dictionary, "Limits").ConfigureAwait(false) is { } limits)
                {
                    if (limits is not Array { Items.Count: 2 } pair || frame.First is null || frame.Last is null
                        || await context.Resolve(pair.Items[0]).ConfigureAwait(false) is not Text low
                        || await context.Resolve(pair.Items[1]).ConfigureAwait(false) is not Text high
                        || AttachmentCompareBytes(context, low.Bytes, frame.First) != 0
                        || AttachmentCompareBytes(context, high.Bytes, frame.Last) != 0)
                        throw AttachmentMalformed(context.Origin);
                }
                if (frame.Depth != 1 && frame.First is null) throw AttachmentMalformed(context.Origin);
                stack.RemoveAt(stack.Count - 1);
                if (stack.Count != 0 && frame.First is not null)
                { var parent = stack[^1]; parent.First ??= frame.First; parent.Last = frame.Last; }
            }
        }
        finally { stack.Clear(); visited.Clear(); identities.Clear(); previous = null; raw = null!; }

        async ValueTask Enter(Value node, int depth)
        {
            budget.Work(1, context.Origin);
            if (depth > context.Limits.MaxAttachmentTreeDepth) throw budget.Limit("MaxAttachmentTreeDepth", context.Origin);
            if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", context.Origin);
            context.Reserve(512);
            if (await context.Resolve(node).ConfigureAwait(false) is not Dictionary dictionary || !visited.Add(dictionary))
                throw AttachmentMalformed(context.Origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, context.Origin);
                if (Matches(pair.Key, "Kids") || Matches(pair.Key, "Names") || Matches(pair.Key, "Limits")) continue;
                await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
            }
            var kidsValue = await AttachmentOptional(context, dictionary, "Kids").ConfigureAwait(false);
            var namesValue = await AttachmentOptional(context, dictionary, "Names").ConfigureAwait(false);
            if ((kidsValue is null) == (namesValue is null)) throw AttachmentMalformed(context.Origin);
            Array? kids = null;
            if (kidsValue is not null)
            {
                if (kidsValue is not Array { Items.Count: > 0 } children) throw AttachmentMalformed(context.Origin);
                kids = children;
            }
            var frame = new AttachmentTreeFrame(dictionary, kids, depth, entries);
            context.Add(stack, frame, context.Limits.MaxAttachmentTreeDepth, "MaxAttachmentTreeDepth");
            if (namesValue is not null)
            {
                if (namesValue is not Array names || (names.Items.Count & 1) != 0) throw AttachmentMalformed(context.Origin);
                for (int i = 0; i < names.Items.Count; i += 2)
                {
                    budget.Work(1, context.Origin);
                    if (entries >= context.Limits.MaxAttachments) throw budget.Limit("MaxAttachments", context.Origin);
                    entries++;
                    if (await context.Resolve(names.Items[i]).ConfigureAwait(false) is not Text key)
                        throw AttachmentMalformed(context.Origin);
                    if (previous is not null && AttachmentCompareBytes(context, previous, key.Bytes) >= 0)
                        throw AttachmentMalformed(context.Origin);
                    previous = key.Bytes; frame.First ??= key.Bytes; frame.Last = key.Bytes;
                    context.Text(key.Bytes.LongLength);
                    string name = AttachmentText(context, key, false, displayableKey: true);
                    if (names.Items[i + 1] is not Reference fileReference) throw AttachmentMalformed(context.Origin);
                    var file = await ReadAttachmentFile(context, fileReference).ConfigureAwait(false);
                    if (identities.TryGetValue(name, out var alias))
                    {
                        if (alias.FileSpecification != fileReference) throw AttachmentUnsupported(context.Origin);
                        context.Reserve(512);
                        context.Add(context.Entries, new SourceAttachmentEntry
                        {
                            Name = alias.Name, RawNameBytes = key.Bytes, FileSpecification = file.Reference,
                            Dictionary = file.Dictionary, Payload = file.Payload.Reference,
                            PayloadDictionary = file.Payload.Dictionary, PayloadOrigin = file.Payload.Origin,
                            EncodedBytes = file.Payload.EncodedBytes, Info = alias.Info
                        }, context.Limits.MaxAttachments, "MaxAttachments");
                        continue;
                    }
                    context.Inventory.PromoteSnapshot(checked(128L + 2L * name.Length));
                    byte[]? originalF = null;
                    if (file.OriginalF is { } bytes)
                    {
                        context.Text(bytes.LongLength); context.Reserve(checked(64L + bytes.Length), true);
                        originalF = new byte[bytes.Length];
                        for (int at = 0; at < bytes.Length; at += 1024)
                        {
                            int length = Math.Min(1024, bytes.Length - at); budget.Work(length, context.Origin);
                            bytes.AsSpan(at, length).CopyTo(originalF.AsSpan(at));
                        }
                    }
                    context.Reserve(384, true);
                    var info = new PdfAttachmentInfo(name, file.Display, file.Unicode, originalF, file.Suggested,
                        file.Description, file.Payload.MediaType, file.Payload.CreationDate,
                        file.Payload.ModificationDate, file.Payload.Size, true);
                    context.Reserve(512);
                    var entry = new SourceAttachmentEntry
                    {
                        Name = name, RawNameBytes = key.Bytes, FileSpecification = file.Reference, Dictionary = file.Dictionary,
                        Payload = file.Payload.Reference, PayloadDictionary = file.Payload.Dictionary,
                        PayloadOrigin = file.Payload.Origin, EncodedBytes = file.Payload.EncodedBytes, Info = info
                    };
                    identities.Add(name, entry);
                    context.Add(context.Infos, info, context.Limits.MaxAttachments, "MaxAttachments");
                    context.Add(context.Entries, entry, context.Limits.MaxAttachments, "MaxAttachments");
                }
            }
        }
    }

    private int AttachmentCompareBytes(SourceAttachmentContext context, byte[] left, byte[] right)
    {
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        { budget.Work(1, context.Origin); int order = left[i].CompareTo(right[i]); if (order != 0) return order; }
        return left.Length.CompareTo(right.Length);
    }
}
