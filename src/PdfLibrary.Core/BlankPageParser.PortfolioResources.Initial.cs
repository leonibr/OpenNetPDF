namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<string?> ReadPortfolioInitial(SourceAttachmentContext context, Dictionary collection)
    {
        if (!TryGet(collection, "D", out var raw)) return null;
        context.Reserve(512);
        var pending = new List<(Value Value, int Depth)>();
        var seen = new HashSet<(long, int)>();
        string? initial = null;
        Push(raw, 1);
        try
        {
            while (pending.Count != 0)
            {
                budget.Work(1, context.Origin);
                var frame = pending[^1]; pending.RemoveAt(pending.Count - 1);
                var value = frame.Value;
                bool top = frame.Depth == 1;
                if (value is Reference reference)
                {
                    var identity = (reference.Object, reference.Generation);
                    if (seen.Contains(identity)) continue;
                    context.Reserve(192); seen.Add(identity);
                    try
                    {
                        var header = context.Asynchronous
                            ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                        value = header.Value;
                        // Erroneous D streams are inert fallback values. Inspect
                        // their bounded dictionary, never their encoded payload.
                    }
                    catch (PdfException error) when (error.FeatureId != "PDF-050" && error.Code == "MalformedInput" && !error.Data.Contains("PdfLibrary.CleanupFailed")) { continue; }
                }
                switch (value)
                {
                    case Text text:
                        context.Text(text.Bytes.LongLength);
                        if (top)
                        {
                            foreach (var entry in context.Entries)
                            {
                                budget.Work(1, context.Origin);
                                if (AttachmentCompareBytes(context, text.Bytes, entry.RawNameBytes) == 0)
                                { initial = entry.Name; break; }
                            }
                        }
                        break;
                    case Name name: context.Text(name.Bytes.LongLength); break;
                    case Number number:
                        if (number.SourceToken is { } token)
                        {
                            context.Text(token.Length);
                            for (int i = 0; i < token.Length; i++) budget.Work(1, context.Origin);
                        }
                        break;
                    case Array array:
                        foreach (var child in array.Items) Push(child, frame.Depth + 1);
                        break;
                    case Dictionary dictionary:
                        foreach (var pair in dictionary.Items)
                        { context.Text(pair.Key.LongLength); Push(pair.Value, frame.Depth + 1); }
                        break;
                    case Reference next: Push(next, frame.Depth); break;
                }
            }
            return initial;
        }
        finally { pending.Clear(); seen.Clear(); }

        void Push(Value value, int depth)
        {
            budget.Work(1, context.Origin);
            if (depth > context.Limits.MaxAttachmentTreeDepth) throw budget.Limit("MaxAttachmentTreeDepth", context.Origin);
            if (pending.Count == pending.Capacity)
            {
                long capacity = Math.Max(4L, 2L * pending.Capacity);
                if (capacity > int.MaxValue) throw budget.Limit("MaxAccountedStorageBytes", context.Origin);
                context.Reserve(64L + 32L * capacity); pending.Capacity = (int)capacity;
            }
            pending.Add((value, depth));
        }
    }
}
