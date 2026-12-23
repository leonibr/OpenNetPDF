namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private struct RevisionNavigationFrame
    { internal IReadOnlyList<PdfBookmark>? Items; internal int Next; }

    private void RefuseAffectedRevisionNavigation(PdfNavigation navigation, HashSet<int> removed)
    {
        if (removed.Count == 0) return;
        // An unchanged number tree would relabel retained identities after a
        // removal. Incremental navigation remapping is a later explicit API.
        if (navigation.PageLabelRanges.Count != 0) throw RevisionUnsupported();
        foreach (var name in navigation.NamedDestinations)
        { budget.Work(1); if (removed.Contains(name.Destination.PageIndex)) throw RevisionUnsupported(); }
        var capacity = Math.Min(budget.Limits.MaxNavigationDepth, budget.Limits.MaxNavigationNodes);
        var storage = checked(128L + 24L * capacity); budget.Storage(storage);
        RevisionNavigationFrame[]? frames = null;
        try
        {
            budget.Work(capacity); frames = new RevisionNavigationFrame[capacity]; frames[0].Items = navigation.Bookmarks; var depth = 0;
            while (depth >= 0)
            {
                budget.Work(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Items!.Count) { frame = default; depth--; continue; }
                var item = frame.Items[frame.Next++]; if (Affected(item.Target)) throw RevisionUnsupported();
                if (item.Children.Count == 0) continue;
                if (++depth >= frames.Length) throw budget.Limit("MaxNavigationDepth"); frames[depth].Items = item.Children;
            }
            foreach (var page in navigation.PageLinks)
            {
                budget.Work(1); if (removed.Contains(page.PageIndex)) continue;
                foreach (var link in page.Links) { budget.Work(1); if (Affected(link.Target)) throw RevisionUnsupported(); }
            }
        }
        finally { if (frames is not null) System.Array.Clear(frames); frames = null; navigation = null!; budget.ReleaseStorage(storage); }

        bool Affected(PdfNavigationTarget? target)
        {
            budget.Work(1);
            if (target is PdfPageDestinationTarget direct) return removed.Contains(direct.Destination.PageIndex);
            if (target is PdfNamedDestinationTarget named)
            {
                foreach (var definition in navigation.NamedDestinations)
                {
                    budget.Work(1);
                    if (SourceNavigationTextEqual(definition.Name, named.Name)) return removed.Contains(definition.Destination.PageIndex);
                }
                throw NavigationMalformed(revisionXref);
            }
            return false;
        }
    }

    private bool SourceNavigationTextEqual(string left, string right)
    {
        budget.Work(1); if (left.Length != right.Length) return false;
        for (var at = 0; at < left.Length; at += 1024)
        { var count = Math.Min(1024, left.Length - at); budget.Work(count); if (!left.AsSpan(at, count).SequenceEqual(right.AsSpan(at, count))) return false; }
        return true;
    }
}
