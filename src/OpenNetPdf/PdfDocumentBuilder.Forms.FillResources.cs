namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private (long Text, long Appearance, long Nodes) MeasureFormFillGraph(FormAppearanceCandidate c,
        CopiedPdfValue root, Func<CopiedPdfObject, CopiedPdfValue> value,
        Action<CopiedPdfObject> reachable, CancellationToken token)
    {
        c.Reserve(256);
        var visited = new List<CopiedPdfObject>();
        var pending = new List<(CopiedPdfValue Value, int Depth, bool Appearance)>();
        long text = 0, appearances = 0, nodes = 0;
        Add(pending, (root, 0, false));
        while (pending.Count != 0)
        {
            c.Work(); var frame = pending[^1]; pending.RemoveAt(pending.Count - 1);
            if (frame.Depth > options.MaxFormDepth) throw ContentLimit("MaxFormDepth", c.Operation.Name);
            var item = frame.Value; nodes = checked(nodes + 1);
            RequireCapacity(options.MaxFormNodes, nodes, "MaxFormNodes", c.Operation.Name);
            // This closure also contains inert binary resource strings. Counting
            // at most three UTF-8 bytes per source byte is a safe shared upper
            // bound without misclassifying an image palette as PDF text.
            text = checked(text + 3L * item.Bytes.Length);
            if (frame.Appearance) appearances = checked(appearances + item.Bytes.Length);
            if (item.Kind == CopiedPdfKind.Reference)
            {
                var obj = item.Target ?? throw c.Malformed();
                if (visited.Any(previous => { c.Work(); return ReferenceEquals(previous, obj); })) continue;
                Add(visited, obj); reachable(obj);
                if (obj.Stream is not null && obj.StreamKind is CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Form)
                {
                    if (obj.FormAppearanceCurrent) appearances = checked(appearances + obj.Stream.Length);
                    else
                    {
                        if (pageCount == 0) throw c.Malformed();
                        using var borrowed = PatternOperation.Borrow(this, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
                        using var context = new ContentInventoryContext(this, borrowed, pages[0], token);
                        byte[] decoded = DecodeContentInventoryStream(context, obj);
                        appearances = checked(appearances + decoded.Length);
                    }
                }
                // Indirect objects serialize separately. Hierarchy depth is
                // checked by StageFormLifecycle; this counter bounds direct
                // containers, not three container levels per field ancestor.
                Add(pending, (value(obj), 0, false));
            }
            else if (item.Kind == CopiedPdfKind.Array)
                foreach (var child in item.Items) { c.Work(); Add(pending, (child, frame.Depth + 1, false)); }
            else if (item.Kind == CopiedPdfKind.Dictionary)
                foreach (var entry in item.Entries)
                {
                    c.Work(entry.Name.Length + 1L); text = checked(text + 3L * entry.Name.Length);
                    Add(pending, (entry.Value, frame.Depth + 1, entry.Name.AsSpan().SequenceEqual("DA"u8)));
                }
            RequireCapacity(options.MaxFormTextBytes, text, "MaxFormTextBytes", c.Operation.Name);
            RequireCapacity(options.MaxFormAppearanceBytes, appearances, "MaxFormAppearanceBytes", c.Operation.Name);
        }
        return (text, appearances, nodes);
        void Add<T>(List<T> list, T item)
        {
            if (list.Count == list.Capacity)
            {
                int capacity = checked(Math.Max(4, list.Capacity * 2));
                c.Reserve(ImportArrayStorage(capacity, 32)); c.Work(capacity); list.Capacity = capacity;
            }
            list.Add(item);
        }
    }
}
