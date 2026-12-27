namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal bool LazyPages { get; init; }
    private Reference? lazyRoot;
    private PdfPageInfo? lastPage;
    internal int LazyPageCount { get; private set; }

    private void StartLazyPages(Reference root, Value value)
    {
        var node = RequireDictionary(value);
        RequireName(node, "Type", "Pages");
        if (TryGet(node, "Parent", out var parent) && parent is not Null) throw budget.Malformed();
        var count = BranchCount(node);
        if (count == 0) throw budget.Unsupported();
        lazyRoot = root;
        LazyPageCount = count;
    }

    private int BranchCount(Dictionary node)
    {
        var count = RequiredInteger(node, "Count");
        if (count < 0 || Required(node, "Kids") is not Array) throw budget.Malformed();
        if (count > budget.Limits.MaxPages) throw budget.Limit("MaxPages");
        return (int)count;
    }

    internal async ValueTask<PdfPageInfo> LazyPageAsync(int pageIndex, CancellationToken token)
    {
        bool asynchronous = asyncLexer is not null;
        budget.Begin(token, "GetPageInfo");
        if (lastPage?.PageIndex == pageIndex)
        {
            budget.Work(1);
            return lastPage;
        }
        lazyPath?.Clear();
        var reference = lazyRoot!;
        int depth = 1, remaining = pageIndex, count = LazyPageCount;
        var node = RequireDictionary(asynchronous
            ? await ResolveAsync(reference, depth).ConfigureAwait(false) : Resolve(reference, depth));
        Value? box = null, crop = null, rotation = null;
        while (true)
        {
            budget.Work(3);
            if (TryGet(node, "MediaBox", out var media) && media is not Null) box = media;
            if (TryGet(node, "CropBox", out var clip) && clip is not Null) crop = clip;
            if (TryGet(node, "Rotate", out var angle) && angle is not Null) rotation = angle;
            if (Required(node, "Type") is Name type && Matches(type.Bytes, "Page"))
            {
                var page = ReadPageGeometry(node, box, crop, rotation).ToPageInfo(pageIndex);
                budget.Check();
                if (lastPage is null) budget.Storage(768);
                return lastPage = page;
            }

            var kids = ((Array)Required(node, "Kids")).Items;
            // In a tree with nonempty branches, equal counts mean one page per child.
            // Like the root count, this is provisional until full validation.
            var direct = count == kids.Count;
            depth++;
            if ((long)depth + 1 > budget.Limits.MaxReferenceTraversalDepth)
                throw budget.Limit("MaxReferenceTraversalDepth");
            for (int i = direct ? remaining : 0; ; i++)
            {
                budget.Work(1);
                if (i >= kids.Count || kids[i] is not Reference child) throw budget.Malformed();
                var next = RequireDictionary(asynchronous
                    ? await ResolveAsync(child, depth).ConfigureAwait(false) : Resolve(child, depth));
                if (RequiredReference(next, "Parent") != reference || Required(next, "Type") is not Name kind)
                    throw budget.Malformed();
                int span = Matches(kind.Bytes, "Pages") ? BranchCount(next)
                    : Matches(kind.Bytes, "Page") ? 1 : throw budget.Malformed();
                if (direct)
                {
                    if (span != 1) throw budget.Malformed();
                    remaining = 0;
                }
                if (span > count) throw budget.Malformed();
                if (remaining < span)
                {
                    RecordLazyChild(child);
                    node = next;
                    reference = child;
                    count = span;
                    break;
                }
                remaining -= span;
                count -= span;
            }
        }
    }
}
