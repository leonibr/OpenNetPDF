namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class SourceNavigationOutline
    {
        internal Reference Reference = null!;
        internal Dictionary Dictionary = null!;
        internal string Title = null!;
        internal PdfNavigationTarget? Target;
        internal PdfBookmarkColor? Color;
        internal bool Expanded = true, Bold, Italic;
        internal long? Count;
        internal PdfBookmark? Snapshot;
        internal long VisibleChildren;
    }
    private sealed class SourceNavigationOutlineFrame(Reference parent, Dictionary dictionary,
        Reference? first, Reference? last, int depth, SourceNavigationOutline? owner)
    {
        internal Reference Parent = parent;
        internal Dictionary Dictionary = dictionary;
        internal Reference? Next = first, Last = last, Previous;
        internal int Depth = depth;
        internal SourceNavigationOutline? Owner = owner;
        internal readonly List<SourceNavigationOutline> Items = new();
    }

    private async ValueTask<PdfBookmark[]> SourceNavigationBookmarks(SourceNavigationContext context, Dictionary catalog)
    {
        if (!TryGet(catalog, "Outlines", out var raw) || await context.Resolve(raw).ConfigureAwait(false) is Null) return [];
        if (raw is not Reference root || await context.Resolve(root).ConfigureAwait(false) is not Dictionary dictionary)
            throw NavigationMalformed(context.Origin);
        var rootType = await SourceNavigationOptional(context, dictionary, "Type").ConfigureAwait(false);
        if (rootType is not null && (rootType is not Name name || !Matches(name.Bytes, "Outlines")))
            throw NavigationMalformed(context.Origin);
        context.Node();
        var stack = new List<SourceNavigationOutlineFrame>();
        var visited = new HashSet<(long, int)>();
        context.Reserve(256); visited.Add((root.Object, root.Generation));
        try
        {
            await Push(root, dictionary, 1, null).ConfigureAwait(false);
            while (stack.Count != 0)
            {
                var frame = stack[^1]; budget.Work(1, context.Origin);
                if (frame.Next is { } current)
                {
                    context.Node(); context.Reserve(512);
                    if (!visited.Add((current.Object, current.Generation))
                        || await context.Resolve(current).ConfigureAwait(false) is not Dictionary item)
                        throw NavigationMalformed(context.Origin);
                    if (!TryGet(item, "Parent", out var parent) || parent is not Reference parentRef || parentRef != frame.Parent)
                        throw NavigationMalformed(context.Origin);
                    var previous = RawReference(item, "Prev");
                    if (previous != frame.Previous) throw NavigationMalformed(context.Origin);
                    var next = RawReference(item, "Next");
                    if ((next is null) != (current == frame.Last)) throw NavigationMalformed(context.Origin);
                    frame.Previous = current; frame.Next = next;
                    if (redactionOperation is IPdfSanitizationOperation)
                    {
                        if (sanitizationActionsSelected)
                        {
                            CaptureSanitizationOutlineAdditionalActions(item, context.Origin);
                            CaptureSanitizationOutlinePrimaryActions(item, context.Origin);
                        }
                        else RejectSanitizationOutlineOwner(item, "AA");
                        RejectSanitizationOutlineOwner(item, "SE");
                    }
                    else await SourceNavigationReject(context, item, "AA", "SE").ConfigureAwait(false);
                    foreach (var pair in item.Items)
                    {
                        budget.Work(1, context.Origin);
                        if (Matches(pair.Key, "Title") || Matches(pair.Key, "Parent") || Matches(pair.Key, "Prev")
                            || Matches(pair.Key, "Next") || Matches(pair.Key, "First") || Matches(pair.Key, "Last")
                            || Matches(pair.Key, "Count") || Matches(pair.Key, "Dest") || Matches(pair.Key, "A")
                            || Matches(pair.Key, "C") || Matches(pair.Key, "F") || Matches(pair.Key, "AA")) continue;
                        if (await context.Resolve(pair.Value).ConfigureAwait(false) is not Null)
                            throw NavigationUnsupported(context.Origin);
                    }
                    if (await SourceNavigationOptional(context, item, "Title").ConfigureAwait(false) is not { } title)
                        throw NavigationMalformed(context.Origin);
                    PdfNavigationTarget? target;
                    if (redactionOperation is IPdfSanitizationOperation && sanitizationActionsSelected
                        && TryGet(item, "A", out var rawAction) && rawAction is not Null)
                    {
                        if (await SourceNavigationOptional(context, item, "Dest").ConfigureAwait(false) is not null)
                            throw NavigationMalformed(context.Origin);
                        target = null;
                    }
                    else target = await SourceNavigationReadTarget(context, item, false).ConfigureAwait(false);
                    var node = new SourceNavigationOutline
                    {
                        Reference = current, Dictionary = item,
                        Title = SourceNavigationText(context, title),
                        Target = target
                    };
                    var countValue = await SourceNavigationOptional(context, item, "Count").ConfigureAwait(false);
                    if (countValue is not null)
                    {
                        if (countValue is not Number { Integer: not null } count) throw NavigationMalformed(context.Origin);
                        node.Count = count.Integer; node.Expanded = count.Integer!.Value >= 0;
                    }
                    if (await SourceNavigationOptional(context, item, "F").ConfigureAwait(false) is { } flags)
                    {
                        RequireEdition(4, context.Origin);
                        if (flags is not Number { Integer: >= 0 and <= 3 } bits) throw NavigationMalformed(context.Origin);
                        node.Italic = (bits.Integer!.Value & 1) != 0; node.Bold = (bits.Integer!.Value & 2) != 0;
                    }
                    if (await SourceNavigationOptional(context, item, "C").ConfigureAwait(false) is { } colorValue)
                    {
                        RequireEdition(4, context.Origin);
                        if (colorValue is not Array { Items.Count: 3 } color) throw NavigationMalformed(context.Origin);
                        double red = await Component(color.Items[0]).ConfigureAwait(false);
                        double green = await Component(color.Items[1]).ConfigureAwait(false);
                        double blue = await Component(color.Items[2]).ConfigureAwait(false);
                        context.Reserve(128, true); node.Color = new(red, green, blue);
                    }
                    context.Add(frame.Items, node, context.Limits.MaxNavigationNodes);
                    await Push(current, item, frame.Depth + 1, node).ConfigureAwait(false);
                    continue;
                }
                if (frame.Previous != frame.Last) throw NavigationMalformed(context.Origin);
                long visible = 0;
                var children = new List<PdfBookmark>();
                foreach (var child in frame.Items)
                {
                    budget.Work(1, context.Origin);
                    visible = checked(visible + 1 + (child.Expanded ? child.VisibleChildren : 0));
                    context.Add(children, child.Snapshot!, context.Limits.MaxNavigationNodes);
                }
                var snapshots = context.Snapshot(children); children.Clear();
                if (frame.Owner is { } owner)
                {
                    if (frame.Items.Count != 0 && owner.Count is null) throw NavigationMalformed(context.Origin);
                    if (owner.Count is { } declared && (declared == long.MinValue || Math.Abs(declared) != visible))
                        throw NavigationMalformed(context.Origin);
                    owner.VisibleChildren = visible;
                    context.Reserve(256, true);
                    owner.Snapshot = new(owner.Title, owner.Target, snapshots, owner.Expanded, owner.Bold, owner.Italic, owner.Color, true);
                }
                else
                {
                    if (await SourceNavigationOptional(context, frame.Dictionary, "Count").ConfigureAwait(false) is { } rootCount
                        && (rootCount is not Number { Integer: >= 0 } count || count.Integer != visible))
                        throw NavigationMalformed(context.Origin);
                    return snapshots;
                }
                frame.Items.Clear(); stack.RemoveAt(stack.Count - 1);
            }
            return [];
        }
        finally { foreach (var frame in stack) frame.Items.Clear(); stack.Clear(); visited.Clear(); }

        Reference? RawReference(Dictionary item, string key)
        {
            if (!TryGet(item, key, out var value) || value is Null) return null;
            return value as Reference ?? throw NavigationMalformed(context.Origin);
        }
        async ValueTask Push(Reference parent, Dictionary item, int depth, SourceNavigationOutline? owner)
        {
            context.Depth(depth); context.Reserve(256);
            var first = RawReference(item, "First"); var last = RawReference(item, "Last");
            if ((first is null) != (last is null)) throw NavigationMalformed(context.Origin);
            context.Add(stack, new(parent, item, first, last, depth, owner), context.Limits.MaxNavigationNodes);
            await ValueTask.CompletedTask;
        }
        async ValueTask<double> Component(Value rawColor)
        {
            var resolved = await context.Resolve(rawColor).ConfigureAwait(false);
            return resolved is Number number && double.IsFinite(number.Real) && number.Real is >= 0 and <= 1
                ? number.Real : throw NavigationMalformed(context.Origin);
        }

        void RejectSanitizationOutlineOwner(Dictionary source, string key)
        {
            budget.Work(1, context.Origin);
            if (TryGet(source, key, out var value) && value is not Null)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: context.Origin);
        }
    }
}
