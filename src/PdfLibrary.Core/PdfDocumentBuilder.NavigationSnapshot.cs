namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private struct NavigationSnapshotFrame
    { internal NavigationBookmark[]? Source; internal PdfBookmark[]? Target; internal int Next; }

    public PdfNavigation GetNavigation(CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(GetNavigation), cancellationToken, AuthorizationAccess.Extract);
        // Detached results leave the owner's storage budget when this operation
        // ends; their immutable object graph then belongs to the caller.
        var snapshot = new NavigationCandidate(this, op, navigationNodes, navigationText);
        PdfNamedDestination[]? names = null; PdfBookmark[]? bookmarks = null;
        PdfPageLinks[]? links = null; PdfPageLabel[]? labels = null; PdfPageLabelRange[]? ranges = null;
        NavigationSnapshotFrame[]? frames = null;
        try
        {
            names = snapshot.Array<PdfNamedDestination>(navigationNames.Length, IntPtr.Size);
            for (var i = 0; i < names.Length; i++)
            { snapshot.Node(); snapshot.Reserve(64); var item = navigationNames[i]; names[i] = new(snapshot.Text(item.Name, "Name"), SnapshotDestination(item.Destination)); }

            bookmarks = snapshot.Array<PdfBookmark>(navigationBookmarks.Length, IntPtr.Size);
            var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
            var frameStorage = ImportArrayStorage(capacity, 24); snapshot.Reserve(frameStorage);
            op.Charge(capacity); frames = new NavigationSnapshotFrame[capacity]; frames[0] = new() { Source = navigationBookmarks, Target = bookmarks };
            var depth = 0;
            while (depth >= 0)
            {
                op.Charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Source!.Length) { frame = default; depth--; continue; }
                var at = frame.Next++; var item = frame.Source[at]; snapshot.Node(); snapshot.Reserve(192);
                var children = snapshot.Array<PdfBookmark>(item.Children.Length, IntPtr.Size);
                frame.Target![at] = new(snapshot.Text(item.Title, "Title"), SnapshotTarget(item.Target), children, item.Expanded, item.Bold, item.Italic,
                    item.Color is null ? null : new(item.Color.Red, item.Color.Green, item.Color.Blue), true);
                if (children.Length == 0) continue;
                if (++depth >= frames.Length) throw ContentLimit("MaxNavigationDepth", op.Name);
                frames[depth] = new() { Source = item.Children, Target = children };
            }
            Array.Clear(frames); frames = null; snapshot.Release(frameStorage);

            var linkedPages = 0;
            for (var page = navigationLinks; page is not null; page = page.Next) { op.Charge(1); if (page.Page.Index >= 0) linkedPages++; }
            links = snapshot.Array<PdfPageLinks>(linkedPages, IntPtr.Size); var linkAt = 0;
            // Current page order, rather than insertion order, is the public order.
            for (var index = 0; index < pageCount; index++)
            {
                var entry = NavigationLinksFor(pages[index], op.Charge); if (entry is null) continue;
                snapshot.Node(); snapshot.Reserve(128); var items = snapshot.Array<PdfLinkAnnotation>(entry.Links.Length, IntPtr.Size);
                for (var i = 0; i < items.Length; i++)
                {
                    snapshot.Node(); snapshot.Reserve(192); var item = entry.Links[i];
                    items[i] = new(new(item.Rectangle.Left, item.Rectangle.Bottom, item.Rectangle.Right, item.Rectangle.Top),
                        SnapshotTarget(item.Target)!, item.Contents is null ? null : snapshot.Text(item.Contents, "Contents"), item.Print)
                    { OptionalContentMembershipId = item.OptionalContent is { } binding ? snapshot.Text(binding.Id, "OptionalContentMembershipId") : null };
                }
                links[linkAt++] = new(index, items, true);
            }

            labels = snapshot.Array<PdfPageLabel>(pageCount, IntPtr.Size);
            var temporaryRanges = snapshot.Array<PdfPageLabelRange>(navigationLabels.Length == 0 ? 0 : pageCount, IntPtr.Size);
            var rangeCount = 0; NavigationLabel? previousLabel = null;
            try
            {
                for (var index = 0; index < pageCount; index++)
                {
                    var label = NavigationLabelFor(pages[index], op.Charge);
                    var style = label?.Style ?? PdfPageLabelStyle.Decimal; var prefix = label?.Prefix ?? ""; var number = label?.Number ?? index + 1L;
                    snapshot.Node(); snapshot.Reserve(64);
                    var text = NavigationValueData.FormatLabel(style, prefix, number, NavigationTextLimit - snapshot.TextBytes,
                        op.Charge, bytes => { if (bytes >= 0) snapshot.Reserve(bytes); else snapshot.Release(-bytes); },
                        name => ContentLimit(name, op.Name), out _, out var textBytes);
                    snapshot.TextBytes += textBytes; labels[index] = new(index, text);
                    if (temporaryRanges.Length == 0) continue;
                    var contiguous = previousLabel is not null && previousLabel.Style == style
                        && NavigationTextEquals(previousLabel.Prefix, prefix, op.Charge)
                        && (style == PdfPageLabelStyle.None || previousLabel.Number < long.MaxValue && previousLabel.Number + 1 == number);
                    if (!contiguous)
                    { snapshot.Node(); snapshot.Reserve(96); temporaryRanges[rangeCount++] = new(index, style, snapshot.Text(prefix, "Prefix"), number); }
                    previousLabel = label;
                    if (label is null)
                    {
                        // Temporary identity-free facts for an inserted page.
                        snapshot.Reserve(96); previousLabel = new(pages[index], style, prefix, number);
                    }
                }
                ranges = snapshot.Array<PdfPageLabelRange>(rangeCount, IntPtr.Size);
                for (var i = 0; i < rangeCount; i++) { op.Charge(1); ranges[i] = temporaryRanges[i]; }
            }
            finally { op.Charge(temporaryRanges.Length); Array.Clear(temporaryRanges); temporaryRanges = null!; previousLabel = null; }
            snapshot.Reserve(256); op.Check();
            var result = new PdfNavigation(labels, ranges, names, bookmarks, links);
            labels = null; ranges = null; names = null; bookmarks = null; links = null;
            return result;
        }
        finally
        {
            if (frames is not null) Array.Clear(frames); frames = null;
            if (names is not null) Array.Clear(names); if (bookmarks is not null) Array.Clear(bookmarks);
            if (links is not null) Array.Clear(links); if (labels is not null) Array.Clear(labels); if (ranges is not null) Array.Clear(ranges);
            names = null; bookmarks = null; links = null; labels = null; ranges = null;
        }

        PdfDestination SnapshotDestination(NavigationDestination item)
        {
            snapshot.Node(); snapshot.Reserve(128); op.Charge(1);
            var value = item.Value; return new(ResolvePage(item.Page), value.Kind, value.Left, value.Bottom, value.Right, value.Top, value.Zoom);
        }
        PdfNavigationTarget? SnapshotTarget(NavigationTarget? item)
        {
            if (item is null) return null; snapshot.Node(); snapshot.Reserve(64);
            if (item.Destination is { } destination) return new PdfPageDestinationTarget(SnapshotDestination(destination));
            if (item.Name is { } name) return new PdfNamedDestinationTarget(snapshot.Text(name, "Name"));
            return new PdfUriTarget(snapshot.Text(item.Uri!, "Uri"));
        }
    }

    private NavigationPageLinks? NavigationLinksFor(Page page, Action<long> charge)
    {
        for (var entry = navigationLinks; entry is not null; entry = entry.Next)
        { charge(1); if (ReferenceEquals(entry.Page, page)) return entry; }
        return null;
    }
    private NavigationLabel? NavigationLabelFor(Page page, Action<long> charge)
    {
        foreach (var entry in navigationLabels) { charge(1); if (ReferenceEquals(entry.Page, page)) return entry; }
        return null;
    }

    private void ReleaseNavigation()
    {
        navigationNames = []; navigationBookmarks = []; navigationLabels = [];
        while (navigationLinks is { } entry)
        { navigationLinks = entry.Next; entry.Links = []; entry.Next = null; }
        navigationNameStorage = navigationNameNodes = navigationNameText = 0;
        navigationBookmarkStorage = navigationBookmarkNodes = navigationBookmarkText = 0;
        navigationLabelStorage = navigationLabelNodes = navigationLabelText = 0;
        navigationNodes = navigationText = 0;
        navigationNamesObject = navigationLabelsObject = navigationOutlineObject = 0;
    }
}
