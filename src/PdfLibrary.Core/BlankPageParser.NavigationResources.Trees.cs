namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceNavigationPageFrame(Reference reference, Dictionary dictionary, Array kids,
        int depth, int firstPage)
    {
        internal Reference Reference = reference;
        internal Dictionary Dictionary = dictionary;
        internal Array Kids = kids;
        internal Dictionary? Resources;
        internal int Depth = depth, FirstPage = firstPage, Next;
    }

    private async ValueTask SourceNavigationPages(SourceNavigationContext context, Dictionary catalog)
    {
        var frames = new List<SourceNavigationPageFrame>();
        var visited = new HashSet<(long, int)>();
        try
        {
            context.IsFlatTwoPageTree = true;
            context.IsFlatOnePageTree = true;
            if (!TryGet(catalog, "Pages", out var raw) || raw is not Reference root)
                throw NavigationMalformed(context.Origin);
            await Enter(root, null, 1).ConfigureAwait(false);
            while (frames.Count != 0)
            {
                budget.Work(1, context.Origin);
                var frame = frames[^1];
                if (frame.Next < frame.Kids.Items.Count)
                {
                    var child = frame.Kids.Items[frame.Next++];
                    if (child is not Reference reference) throw NavigationMalformed(context.Origin);
                    await Enter(reference, frame.Reference, frame.Depth + 1).ConfigureAwait(false);
                }
                else
                {
                    if (await SourceNavigationOptional(context, frame.Dictionary, "Count").ConfigureAwait(false)
                        is not Number { Integer: not null } count || count.Integer != context.Pages.Count - frame.FirstPage)
                        throw NavigationMalformed(context.Origin);
                    frames.RemoveAt(frames.Count - 1);
                }
            }
        }
        finally { frames.Clear(); visited.Clear(); }

        async ValueTask Enter(Reference reference, Reference? parent, int depth)
        {
            context.Depth(depth); context.Node(); context.Reserve(256);
            if (!visited.Add((reference.Object, reference.Generation))) throw NavigationMalformed(context.Origin);
            if (await context.Resolve(reference).ConfigureAwait(false) is not Dictionary dictionary)
                throw NavigationMalformed(context.Origin);
            // Compare raw indirect identities; resolving Parent would lose identity
            // and needlessly walk a legitimate back edge.
            bool hasParent = TryGet(dictionary, "Parent", out var rawParent) && rawParent is not Null;
            if (parent is null ? hasParent : !hasParent || rawParent is not Reference actual || actual != parent)
                throw NavigationMalformed(context.Origin);
            if (await SourceNavigationOptional(context, dictionary, "Type").ConfigureAwait(false) is not Name type)
                throw NavigationMalformed(context.Origin);
            var resources = frames.Count == 0 ? null : frames[^1].Resources;
            if (await SourceNavigationOptional(context, dictionary, "Resources").ConfigureAwait(false) is { } resourceValue)
                resources = resourceValue as Dictionary ?? throw NavigationMalformed(context.Origin);
            if (Matches(type.Bytes, "Page"))
            {
                if (parent is null) throw NavigationMalformed(context.Origin);
                if (context.Pages.Count >= budget.Limits.MaxPages) throw budget.Limit("MaxPages", context.Origin);
                context.Reserve(256);
                context.PageIndex.Add((reference.Object, reference.Generation), context.Pages.Count);
                context.Add(context.Pages, new(reference, dictionary, resources), budget.Limits.MaxPages);
            }
            else if (Matches(type.Bytes, "Pages"))
            {
                if (await SourceNavigationOptional(context, dictionary, "Kids").ConfigureAwait(false) is not Array kids)
                    throw NavigationMalformed(context.Origin);
                if (depth != 1 || kids.Items.Count != 2) context.IsFlatTwoPageTree = false;
                if (depth != 1 || kids.Items.Count != 1) context.IsFlatOnePageTree = false;
                context.Reserve(256);
                context.Add(frames, new(reference, dictionary, kids, depth, context.Pages.Count) { Resources = resources }, context.Limits.MaxNavigationNodes);
            }
            else throw NavigationMalformed(context.Origin);
        }
    }

    private sealed record SourceNavigationTreeEntry(Value Key, Value Entry);
    private sealed class SourceNavigationTreeFrame(Dictionary dictionary, Array? kids, int depth, int start)
    {
        internal Dictionary Dictionary = dictionary;
        internal Array? Kids = kids;
        internal int Depth = depth, Start = start, Next;
    }

    // Entries remain source aliases. The iterative walker checks ownership and
    // exact unsigned-byte/number ordering before a semantic projection is made.
    private async ValueTask<List<SourceNavigationTreeEntry>> SourceNavigationTree(
        SourceNavigationContext context, Value raw, bool names)
    {
        var result = new List<SourceNavigationTreeEntry>();
        var frames = new List<SourceNavigationTreeFrame>();
        var visited = new HashSet<Dictionary>(ReferenceEqualityComparer.Instance);
        try
        {
            await Enter(raw, 1).ConfigureAwait(false);
            while (frames.Count != 0)
            {
                var frame = frames[^1]; budget.Work(1, context.Origin);
                if (frame.Kids is { } kids && frame.Next < kids.Items.Count)
                {
                    var child = kids.Items[frame.Next++];
                    if (child is not Reference) throw NavigationMalformed(context.Origin);
                    await Enter(child, frame.Depth + 1).ConfigureAwait(false);
                    continue;
                }
                if (await SourceNavigationOptional(context, frame.Dictionary, "Limits").ConfigureAwait(false) is { } limits)
                {
                    if (limits is not Array { Items.Count: 2 } bounds || result.Count == frame.Start)
                        throw NavigationMalformed(context.Origin);
                    var low = await context.Resolve(bounds.Items[0]).ConfigureAwait(false);
                    var high = await context.Resolve(bounds.Items[1]).ConfigureAwait(false);
                    if (SourceNavigationTreeCompare(context, low, result[frame.Start].Key, names) != 0
                        || SourceNavigationTreeCompare(context, high, result[^1].Key, names) != 0)
                        throw NavigationMalformed(context.Origin);
                }
                if (result.Count == frame.Start && frame.Depth != 1) throw NavigationMalformed(context.Origin);
                frames.RemoveAt(frames.Count - 1);
            }
            return result;
        }
        catch { result.Clear(); throw; }
        finally { frames.Clear(); visited.Clear(); }

        async ValueTask Enter(Value node, int depth)
        {
            context.Depth(depth); context.Node(); context.Reserve(256);
            if (await context.Resolve(node).ConfigureAwait(false) is not Dictionary dictionary || !visited.Add(dictionary))
                throw NavigationMalformed(context.Origin);
            var kidsValue = await SourceNavigationOptional(context, dictionary, "Kids").ConfigureAwait(false);
            var entriesValue = await SourceNavigationOptional(context, dictionary, names ? "Names" : "Nums").ConfigureAwait(false);
            if ((kidsValue is null) == (entriesValue is null)) throw NavigationMalformed(context.Origin);
            Array? kids = null;
            if (kidsValue is not null)
            {
                if (kidsValue is not Array { Items.Count: > 0 } array) throw NavigationMalformed(context.Origin);
                kids = array;
            }
            int start = result.Count;
            if (entriesValue is not null)
            {
                if (entriesValue is not Array entries || (entries.Items.Count & 1) != 0)
                    throw NavigationMalformed(context.Origin);
                for (int i = 0; i < entries.Items.Count; i += 2)
                {
                    context.Node();
                    var key = await context.Resolve(entries.Items[i]).ConfigureAwait(false);
                    SourceNavigationTreeCompare(context, key, key, names);
                    if (result.Count != 0 && SourceNavigationTreeCompare(context, result[^1].Key, key, names) >= 0)
                        throw NavigationMalformed(context.Origin);
                    context.Reserve(128);
                    context.Add(result, new(key, entries.Items[i + 1]), context.Limits.MaxNavigationNodes);
                }
            }
            context.Reserve(128);
            context.Add(frames, new(dictionary, kids, depth, start), context.Limits.MaxNavigationNodes);
        }
    }

    private int SourceNavigationTreeCompare(SourceNavigationContext context, Value left, Value right, bool names)
    {
        if (!names)
        {
            budget.Work(1, context.Origin);
            if (left is not Number { Integer: >= 0 } a || right is not Number { Integer: >= 0 } b)
                throw NavigationMalformed(context.Origin);
            return a.Integer!.Value.CompareTo(b.Integer!.Value);
        }
        if (left is not Text x || right is not Text y) throw NavigationMalformed(context.Origin);
        return SourceNavigationCompareBytes(context, x.Bytes, y.Bytes);
    }

    private int SourceNavigationCompareBytes(SourceNavigationContext context, byte[] left, byte[] right)
    {
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        { budget.Work(1, context.Origin); int order = left[i].CompareTo(right[i]); if (order != 0) return order; }
        return left.Length.CompareTo(right.Length);
    }
}
