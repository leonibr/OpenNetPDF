namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public void SetNamedDestinations(IReadOnlyList<PdfNamedDestination> destinations, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetNamedDestinations), cancellationToken, AuthorizationAccess.Assembly);
        ArgumentNullException.ThrowIfNull(destinations);
        var candidate = new NavigationCandidate(this, op, navigationNameNodes, navigationNameText);
        NavigationName[]? result = null;
        try
        {
            candidate.Node(destinations.Count); result = candidate.Array<NavigationName>(destinations.Count, IntPtr.Size);
            for (var i = 0; i < result.Length; i++)
            {
                op.Charge(1); var input = destinations[i]; ArgumentNullException.ThrowIfNull(input, nameof(destinations));
                var name = candidate.NameText(input.Name, nameof(destinations));
                var destination = candidate.Destination(input.Destination, nameof(destinations));
                candidate.Reserve(64); result[i] = new(name, destination);
            }
            // UTF-16BE BOM keys have equal prefixes; unsigned byte order is
            // exactly unsigned UTF-16 code-unit order, including surrogate pairs.
            SortNavigationNames(result, op.Charge);
            for (var i = 1; i < result.Length; i++)
                if (NavigationTextEquals(result[i - 1].Name, result[i].Name, op.Charge)) throw new ArgumentException("Duplicate destination name.", nameof(destinations));
            VisitNavigationTargets(target =>
            {
                if (target.Name is not { } used) return;
                var found = false;
                foreach (var item in result) { op.Charge(1); if (NavigationTextEquals(item.Name, used, op.Charge)) { found = true; break; } }
                if (!found) throw new ArgumentException("A retained target references a removed destination name.", nameof(destinations));
            }, op);
            op.Commit(); var oldStorage = navigationNameStorage;
            navigationNames = result; result = null;
            PublishNavigationCounters(candidate, navigationNameNodes, navigationNameText, oldStorage);
            navigationNameStorage = candidate.Storage; navigationNameNodes = candidate.Nodes; navigationNameText = candidate.TextBytes;
        }
        finally { if (result is not null) Array.Clear(result); result = null; destinations = null!; }
    }

    private static int CompareNavigationText(string left, string right, Action<long> charge)
    {
        var count = Math.Min(left.Length, right.Length);
        for (var at = 0; at < count; at++) { charge(1); var comparison = left[at].CompareTo(right[at]); if (comparison != 0) return comparison; }
        charge(1); return left.Length.CompareTo(right.Length);
    }
    private static void SortNavigationNames(NavigationName[] values, Action<long> charge)
    {
        // A private heap sort keeps cancellation/quota exceptions unchanged;
        // Array.Sort wraps exceptions thrown by a comparison callback.
        for (var at = values.Length / 2 - 1; at >= 0; at--) Sift(at, values.Length);
        for (var end = values.Length - 1; end > 0; end--)
        { charge(1); (values[0], values[end]) = (values[end], values[0]); Sift(0, end); }
        void Sift(int at, int end)
        {
            while (at < end / 2)
            {
                charge(1); var child = 2 * at + 1;
                if (child + 1 < end && CompareNavigationText(values[child].Name, values[child + 1].Name, charge) < 0) child++;
                if (CompareNavigationText(values[at].Name, values[child].Name, charge) >= 0) break;
                (values[at], values[child]) = (values[child], values[at]); at = child;
            }
        }
    }

    private struct NavigationBookmarkFrame
    {
        internal IReadOnlyList<PdfBookmark>? Source;
        internal NavigationBookmark[]? Target;
        internal int Next;
        internal PdfBookmark? Active;
    }

    public void SetBookmarks(IReadOnlyList<PdfBookmark> bookmarks, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetBookmarks), cancellationToken, AuthorizationAccess.Assembly);
        ArgumentNullException.ThrowIfNull(bookmarks);
        var candidate = new NavigationCandidate(this, op, navigationBookmarkNodes, navigationBookmarkText);
        NavigationBookmark[]? result = null; NavigationBookmarkFrame[]? frames = null;
        var frameCount = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
        var frameStorage = ImportArrayStorage(frameCount, 40);
        try
        {
            candidate.Reserve(frameStorage); frames = new NavigationBookmarkFrame[frameCount]; op.Charge(frameCount);
            result = candidate.Array<NavigationBookmark>(bookmarks.Count, IntPtr.Size);
            if (result.Length != 0)
            {
                frames[0] = new() { Source = bookmarks, Target = result }; var depth = 0;
                while (depth >= 0)
                {
                    op.Charge(1); ref var frame = ref frames[depth];
                    if (frame.Next == frame.Target!.Length) { frame = default; depth--; if (depth >= 0) frames[depth].Active = null; continue; }
                    var at = frame.Next++; var input = frame.Source![at]; ArgumentNullException.ThrowIfNull(input, nameof(bookmarks));
                    for (var ancestor = 0; ancestor <= depth; ancestor++)
                    { op.Charge(1); if (ReferenceEquals(frames[ancestor].Active, input)) throw new ArgumentException("Cyclic bookmark tree.", nameof(bookmarks)); }
                    candidate.Node(); candidate.Reserve(192);
                    var title = candidate.Text(input.Title, nameof(bookmarks));
                    var target = input.Target is null ? null : candidate.Target(input.Target, nameof(bookmarks));
                    PdfBookmarkColor? color = null;
                    if (input.Color is { } c)
                    {
                        op.Charge(3);
                        if (!double.IsFinite(c.Red) || !double.IsFinite(c.Green) || !double.IsFinite(c.Blue)
                            || c.Red < 0 || c.Red > 1 || c.Green < 0 || c.Green > 1 || c.Blue < 0 || c.Blue > 1)
                            throw new ArgumentException("Invalid bookmark color.", nameof(bookmarks));
                        candidate.Reserve(64); color = new(c.Red, c.Green, c.Blue);
                    }
                    var children = candidate.Array<NavigationBookmark>(input.Children.Count, IntPtr.Size);
                    frame.Target[at] = new() { Title = title, Target = target, Children = children,
                        Expanded = input.Expanded, Bold = input.Bold, Italic = input.Italic, Color = color };
                    if (children.Length == 0) continue;
                    if (depth + 1 >= frameCount) throw ContentLimit("MaxNavigationDepth", op.Name);
                    frame.Active = input;
                    frames[++depth] = new() { Source = input.Children, Target = children };
                }
            }
            Array.Clear(frames); frames = null; candidate.Release(frameStorage);
            op.Commit(); var oldStorage = navigationBookmarkStorage;
            navigationBookmarks = result; result = null;
            PublishNavigationCounters(candidate, navigationBookmarkNodes, navigationBookmarkText, oldStorage);
            navigationBookmarkStorage = candidate.Storage; navigationBookmarkNodes = candidate.Nodes; navigationBookmarkText = candidate.TextBytes;
        }
        finally { if (frames is not null) Array.Clear(frames); frames = null; if (result is not null) Array.Clear(result); result = null; bookmarks = null!; }
    }

    private struct NavigationVisitFrame { internal NavigationBookmark[]? Items; internal int Next; }
    private void VisitNavigationTargets(Action<NavigationTarget> visit, PatternOperation op)
    {
        var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
        var storage = ImportArrayStorage(capacity, 16) + 256; op.Reserve(storage);
        NavigationVisitFrame[]? frames = null;
        try
        {
            op.Charge(capacity); frames = new NavigationVisitFrame[capacity]; var depth = 0;
            frames[0].Items = navigationBookmarks;
            while (depth >= 0)
            {
                op.Charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Items!.Length) { frame = default; depth--; continue; }
                var item = frame.Items[frame.Next++]; if (item.Target is { } target) visit(target);
                if (item.Children.Length == 0) continue;
                if (++depth >= frames.Length) throw ContentLimit("MaxNavigationDepth", op.Name);
                frames[depth].Items = item.Children;
            }
            for (var page = navigationLinks; page is not null; page = page.Next)
            foreach (var link in page.Links) { op.Charge(1); visit(link.Target); }
        }
        finally { if (frames is not null) Array.Clear(frames); frames = null; op.Release(storage); }
    }

    public void SetPageLinks(int pageIndex, IReadOnlyList<PdfLinkAnnotation> links, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetPageLinks), cancellationToken, AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(links);
        try{SetBasicAnnotationLinks(op,PageAt(pageIndex),links,cancellationToken);}
        catch(ArgumentException error)when(error.ParamName is "annotation" or "inputs"){throw new ArgumentException(error.Message,nameof(links),error);}
    }

    public void SetPageLabels(IReadOnlyList<PdfPageLabelRange> ranges, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetPageLabels), cancellationToken, AuthorizationAccess.Assembly);
        ArgumentNullException.ThrowIfNull(ranges);
        var candidate = new NavigationCandidate(this, op, navigationLabelNodes, navigationLabelText);
        NavigationLabel[]? result = null;
        PdfPageLabelRange[]? inputs = null; var rangeCount = ranges.Count;
        var inputStorage = ImportArrayStorage(rangeCount, IntPtr.Size);
        try
        {
            candidate.Node(rangeCount); inputs = candidate.Array<PdfPageLabelRange>(rangeCount, IntPtr.Size);
            for (var i = 0; i < inputs.Length; i++) { op.Charge(1); inputs[i] = ranges[i]; }
            result = candidate.Array<NavigationLabel>(rangeCount == 0 ? 0 : pageCount, IntPtr.Size);
            var next = 0;
            for (var i = 0; i < inputs.Length; i++)
            {
                op.Charge(1); var input = inputs[i]; ArgumentNullException.ThrowIfNull(input, nameof(ranges));
                if (input.StartPageIndex != next || input.StartPageIndex >= pageCount
                    || input.Style is < PdfPageLabelStyle.None or > PdfPageLabelStyle.LowerLetters || input.StartNumber <= 0
                    || input.Style == PdfPageLabelStyle.None && input.StartNumber != 1)
                    throw new ArgumentOutOfRangeException(nameof(ranges));
                var end = i + 1 == inputs.Length ? pageCount : inputs[i + 1]?.StartPageIndex ?? -1;
                if (end <= next || end > pageCount || input.Style != PdfPageLabelStyle.None && input.StartNumber > long.MaxValue - (end - next - 1L))
                    throw new ArgumentOutOfRangeException(nameof(ranges));
                var prefix = candidate.Text(input.Prefix, nameof(ranges));
                while (next < end)
                {
                    candidate.Node(); candidate.Reserve(96);
                    var number = input.Style == PdfPageLabelStyle.None ? 1 : input.StartNumber + (next - input.StartPageIndex);
                    var displayed = NavigationValueData.FormatLabel(input.Style, prefix, number,
                        NavigationTextLimit - navigationText + navigationLabelText - candidate.TextBytes,
                        op.Charge, amount => { if (amount >= 0) candidate.Reserve(amount); else candidate.Release(-amount); },
                        name => ContentLimit(name, op.Name), out var storage, out var bytes);
                    displayed = null!; candidate.Release(storage); candidate.TextBytes += bytes;
                    result[next] = new(pages[next], input.Style, prefix, number); next++;
                }
            }
            op.Charge(inputs.Length); Array.Clear(inputs); inputs = null; candidate.Release(inputStorage);
            op.Commit(); var oldStorage = navigationLabelStorage; navigationLabels = result; result = null;
            PublishNavigationCounters(candidate, navigationLabelNodes, navigationLabelText, oldStorage);
            navigationLabelStorage = candidate.Storage; navigationLabelNodes = candidate.Nodes; navigationLabelText = candidate.TextBytes;
        }
        finally { if (inputs is not null) Array.Clear(inputs); inputs = null; if (result is not null) Array.Clear(result); result = null; ranges = null!; }
    }
}
