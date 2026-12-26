using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class NavigationImportPlan
    {
        internal NavigationName[] Names = [];
        internal NavigationBookmark[] Bookmarks = [];
        internal NavigationLabel[] Labels = [];
        internal NavigationPageLinks? Links;
        internal PdfNavigationImportReport Report = null!;
        // Storage is new retained allocation, ReplacedStorage only retired outer
        // containers. Category facts and Nodes/TextBytes describe final ownership.
        internal long Storage, ReplacedStorage, Nodes, TextBytes, ReportStorage;
        internal long NameStorage, NameNodes, NameText;
        internal long BookmarkStorage, BookmarkNodes, BookmarkText;
        internal long LabelStorage, LabelNodes, LabelText;
        internal void Clear()
        { Names = []; Bookmarks = []; Labels = []; Links = null; Report = null!; }
    }

    private struct NavigationImportPageMap { internal int FirstPlusOne, Count; }
    private struct NavigationImportBookmarkFrame
    {
        internal IReadOnlyList<PdfBookmark>? Input;
        internal NavigationBookmark[]? Output;
        internal int Next, Current, Offset;
    }

    private sealed class NavigationImportBuffer<T>(NavigationCandidate candidate)
    {
        private T[]? items;
        private long storage;
        internal int Count;
        internal long Storage => storage;
        internal void Add(T item)
        {
            if (items is null || Count == items.Length)
            {
                var capacity = items is null ? 4 : checked((long)items.Length * 2);
                if (capacity > System.Array.MaxLength) capacity = System.Array.MaxLength;
                if (capacity <= Count) throw ContentLimit("MaxAccountedStorageBytes", candidate.Operation.Name);
                var next = candidate.Array<T>((int)capacity, IntPtr.Size);
                for (var at = 0; at < Count;)
                {
                    var n = Math.Min(1024, Count - at); candidate.Operation.Charge(n);
                    items!.AsSpan(at, n).CopyTo(next.AsSpan(at, n)); at += n;
                }
                if (items is not null) System.Array.Clear(items);
                items = next; candidate.Release(storage); storage = ImportArrayStorage((int)capacity, IntPtr.Size);
            }
            items![Count++] = item;
        }
        internal T[] Snapshot(out long bytes)
        {
            if (Count == 0) { bytes = 0; return []; }
            var result = candidate.Array<T>(Count, IntPtr.Size); bytes = ImportArrayStorage(Count, IntPtr.Size);
            for (var at = 0; at < Count;)
            {
                var n = Math.Min(1024, Count - at); candidate.Operation.Charge(n);
                items!.AsSpan(at, n).CopyTo(result.AsSpan(at, n)); at += n;
            }
            return result;
        }
        internal void Clear()
        {
            if (items is not null) System.Array.Clear(items);
            items = null; candidate.Release(storage); storage = 0; Count = 0;
        }
    }

    private sealed class NavigationImportContext
    {
        internal readonly PdfDocumentBuilder Owner;
        internal readonly NavigationCandidate Candidate;
        internal readonly PdfNavigation Source;
        internal readonly int[] Selection;
        internal readonly Page[] Incoming;
        internal readonly PdfNavigationImportOptions? Options;
        internal NavigationImportPageMap[]? Pages;
        internal NavigationName?[]? Names;
        internal readonly NavigationImportBuffer<PdfNavigationPageMapping> PageReports;
        internal readonly NavigationImportBuffer<PdfNavigationNameMapping> NameReports;
        internal readonly NavigationImportBuffer<PdfNavigationChange> Changes;
        internal long ReportStorage, ReportNodes, ReportText;
        internal NavigationImportContext(PdfDocumentBuilder owner, NavigationCandidate candidate,
            PdfNavigation source, int[] selection, Page[] incoming, PdfNavigationImportOptions? options)
        {
            Owner = owner; Candidate = candidate; Source = source; Selection = selection; Incoming = incoming; Options = options;
            PageReports = new(candidate); NameReports = new(candidate); Changes = new(candidate);
        }
        internal PdfException Conflict() => new("UnsupportedFeature", Candidate.Operation.Name, featureId: "PDF-022");
        internal void Missing(string path, int page)
        {
            if (Options?.MissingTargets != PdfNavigationMissingTargetPolicy.DropReferences) throw Conflict();
            Change(path, "MissingTarget", page);
        }
        internal void Change(string path, string reason, int? page)
        {
            var c = Candidate; var storage = c.Storage; var nodes = c.Nodes; var text = c.TextBytes;
            // Path is already owned by this report; its separate debit was
            // recorded by Path/BookmarkPath. Reasons are copied and metered too.
            var copiedReason = c.Text(reason, "Reason"); c.Node(); c.Reserve(96);
            var change = new PdfNavigationChange(path, copiedReason, page);
            ReportStorage += c.Storage - storage; ReportNodes += c.Nodes - nodes; ReportText += c.TextBytes - text;
            Changes.Add(change);
        }
        internal string Path(string prefix, int first = -1, string? middle = null, int second = -1)
        {
            var length = checked(prefix.Length + (first < 0 ? 0 : NavigationImportDigits(first))
                + (middle?.Length ?? 0) + (second < 0 ? 0 : NavigationImportDigits(second)));
            OwnPath(length);
            return string.Create(length, (prefix, first, middle, second, work: Candidate.Operation), static (output, state) =>
            {
                state.work.Charge(output.Length); var at = 0;
                state.prefix.AsSpan().CopyTo(output); at += state.prefix.Length;
                if (state.first >= 0) { state.first.TryFormat(output[at..], out var n, provider: CultureInfo.InvariantCulture); at += n; }
                if (state.middle is { } separator) { separator.AsSpan().CopyTo(output[at..]); at += separator.Length; }
                if (state.second >= 0) state.second.TryFormat(output[at..], out _, provider: CultureInfo.InvariantCulture);
            });
        }
        internal string BookmarkPath(NavigationImportBookmarkFrame[] frames, int depth)
        {
            var length = "/Bookmarks/".Length;
            for (var i = 0; i <= depth; i++)
            { Candidate.Operation.Charge(1); length = checked(length + NavigationImportDigits(frames[i].Current) + (i == 0 ? 0 : "/Children/".Length)); }
            OwnPath(length);
            return string.Create(length, (frames, depth, work: Candidate.Operation), static (output, state) =>
            {
                var at = 0;
                for (var i = 0; i <= state.depth; i++)
                {
                    state.work.Charge(24); var prefix = i == 0 ? "/Bookmarks/" : "/Children/";
                    prefix.AsSpan().CopyTo(output[at..]); at += prefix.Length;
                    state.frames[i].Current.TryFormat(output[at..], out var n, provider: CultureInfo.InvariantCulture); at += n;
                }
            });
        }
        private void OwnPath(int length)
        {
            var c = Candidate;
            RequireCapacity(Owner.NavigationTextLimit, checked(Owner.navigationText + c.TextBytes + length), "MaxNavigationTextBytes", c.Operation.Name);
            var storage = checked(128 + 2L * length); c.Reserve(storage); c.TextBytes += length;
            ReportStorage += storage; ReportText += length;
        }
    }

    private NavigationImportPlan StageNavigationImport(PdfNavigation source, int[] selection, Page[] incoming,
        PdfNavigationImportOptions? navigationOptions, Action<long> charge, Action<long> reserve,
        Action<long> release, string operation)
    {
        const long scratch = 2048;
        reserve(scratch);
        NavigationImportPlan? plan = null; NavigationImportContext? context = null;
        NavigationCandidate? candidate = null; long mapStorage = 0, nameMapStorage = 0;
        try
        {
            charge(1);
            if (incoming.Length != selection.Length) throw new InvalidOperationException("Navigation import page plan mismatch.");
            if (navigationOptions is null && (source.NamedDestinations.Count != 0 || source.Bookmarks.Count != 0 || source.PageLabelRanges.Count != 0))
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-022");
            candidate = new(this, operation, charge, reserve, release);
            context = new(this, candidate, source, selection, incoming, navigationOptions);
            candidate.Reserve(256); context.ReportStorage = 256; // plan until commit/clear
            plan = new() { Names = navigationNames, Bookmarks = navigationBookmarks, Labels = navigationLabels, Links = navigationLinks,
                NameStorage = navigationNameStorage, NameNodes = navigationNameNodes, NameText = navigationNameText,
                BookmarkStorage = navigationBookmarkStorage, BookmarkNodes = navigationBookmarkNodes, BookmarkText = navigationBookmarkText,
                LabelStorage = navigationLabelStorage, LabelNodes = navigationLabelNodes, LabelText = navigationLabelText };
            var sourcePages = source.PageLabels.Count;
            foreach (var selected in selection) { charge(1); sourcePages = Math.Max(sourcePages, checked(selected + 1)); }
            context.Pages = candidate.Array<NavigationImportPageMap>(sourcePages, 8);
            mapStorage = ImportArrayStorage(sourcePages, 8);
            context.Names = candidate.Array<NavigationName?>(source.NamedDestinations.Count, IntPtr.Size);
            nameMapStorage = ImportArrayStorage(source.NamedDestinations.Count, IntPtr.Size);
            for (var i = 0; i < selection.Length; i++)
            {
                charge(1); ref var map = ref context.Pages[selection[i]];
                if (map.FirstPlusOne == 0) map.FirstPlusOne = i + 1;
                var occurrence = map.Count++;
                if (navigationOptions is null) continue;
                candidate.Node(); candidate.Reserve(64);
                var report = new PdfNavigationPageMapping(selection[i], occurrence, checked(pageCount + i));
                context.ReportNodes++; context.ReportStorage += 64; context.PageReports.Add(report);
            }
            StageNavigationImportNames(context, plan);
            StageNavigationImportBookmarks(context, plan);
            StageNavigationImportLabels(context, plan);
            var retiredLinkNodes = StageNavigationImportLinks(context, plan);
            var pageReports = context.PageReports.Snapshot(out var p);
            var nameReports = context.NameReports.Snapshot(out var n);
            var changes = context.Changes.Snapshot(out var r);
            candidate.Reserve(320); context.ReportStorage += checked(p + n + r + 320);
            plan.Report = new(pageReports, nameReports, changes);
            // Release only temporary containers. Their referenced records now
            // belong to the frozen report, and retained source text was copied.
            context.PageReports.Clear(); context.NameReports.Clear(); context.Changes.Clear();
            Array.Clear(context.Pages); context.Pages = null; candidate.Release(mapStorage); mapStorage = 0;
            Array.Clear(context.Names); context.Names = null; candidate.Release(nameMapStorage); nameMapStorage = 0;
            plan.ReportStorage = context.ReportStorage;
            plan.Storage = candidate.Storage - context.ReportStorage;
            plan.Nodes = checked(navigationNodes + candidate.Nodes - context.ReportNodes - retiredLinkNodes);
            plan.TextBytes = checked(navigationText + candidate.TextBytes - context.ReportText);
            var result = plan; plan = null; return result;
        }
        finally
        {
            // The enclosing import transaction rolls back retained allocations on
            // failure. Drop all aliases before its storage checkpoint is restored.
            plan?.Clear(); plan = null;
            if (context is not null)
            {
                context.PageReports.Clear(); context.NameReports.Clear(); context.Changes.Clear();
                if (context.Pages is not null) Array.Clear(context.Pages);
                if (context.Names is not null) Array.Clear(context.Names);
                context.Pages = null; context.Names = null;
            }
            if (candidate is not null) { candidate.Release(mapStorage); candidate.Release(nameMapStorage); }
            context = null; candidate = null; source = null!; selection = null!; incoming = null!; navigationOptions = null;
            release(scratch);
        }
    }

    private void StageNavigationImportNames(NavigationImportContext context, NavigationImportPlan plan)
    {
        var c = context.Candidate; var start = NavigationImportFacts(context);
        var retained = 0;
        for (var i = 0; i < context.Source.NamedDestinations.Count; i++)
        {
            c.Operation.Charge(1);
            if (context.Pages![context.Source.NamedDestinations[i].Destination.PageIndex].FirstPlusOne != 0) retained++;
            else if (context.Options?.MissingTargets != PdfNavigationMissingTargetPolicy.DropReferences) throw context.Conflict();
        }
        if (retained != 0)
        {
            plan.Names = c.Array<NavigationName>(checked(navigationNames.Length + retained), IntPtr.Size);
            CopyNavigationImportArray(navigationNames, plan.Names, c.Operation);
        }
        var next = navigationNames.Length;
        for (var i = 0; i < context.Source.NamedDestinations.Count; i++)
        {
            c.Operation.Charge(1); var source = context.Source.NamedDestinations[i];
            var selected = context.Pages![source.Destination.PageIndex].FirstPlusOne - 1;
            if (selected < 0)
            { context.Missing(context.Path("/NamedDestinations/", i), source.Destination.PageIndex); continue; }
            var name = NavigationImportPrefixedText(context, context.Options!.DestinationNamePrefix, source.Name);
            if (FindNavigationName(name, c.Operation.Charge) is not null) throw context.Conflict();
            c.Node(); c.Reserve(64);
            var item = new NavigationName(name, NavigationImportDestination(context, source.Destination, selected));
            plan.Names[next++] = item; context.Names![i] = item;
            var storage = c.Storage; var nodes = c.Nodes; var text = c.TextBytes;
            var original = c.Text(source.Name, "SourceName"); c.Node(); c.Reserve(96);
            var report = new PdfNavigationNameMapping(original, name);
            NavigationImportReportFacts(context, storage, nodes, text); context.NameReports.Add(report);
        }
        if (retained != 0) SortNavigationNames(plan.Names, c.Operation.Charge);
        var replaced = retained == 0 ? 0 : NavigationImportOuterArrayStorage(navigationNames.Length, navigationNameStorage);
        var added = NavigationImportFacts(context) - start;
        plan.NameStorage = checked(navigationNameStorage - replaced + added.Storage);
        plan.NameNodes = checked(navigationNameNodes + added.Nodes); plan.NameText = checked(navigationNameText + added.Text);
        plan.ReplacedStorage += replaced;
    }

    private void StageNavigationImportBookmarks(NavigationImportContext context, NavigationImportPlan plan)
    {
        var input = context.Source.Bookmarks; var c = context.Candidate;
        if (input.Count == 0) return;
        if (context.Options is null) throw context.Conflict();
        if (!context.Options.IncludeBookmarks)
        { context.Change(context.Path("/Bookmarks"), "BookmarksOmitted", null); return; }
        var start = NavigationImportFacts(context);
        plan.Bookmarks = c.Array<NavigationBookmark>(checked(navigationBookmarks.Length + input.Count), IntPtr.Size);
        CopyNavigationImportArray(navigationBookmarks, plan.Bookmarks, c.Operation);
        var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
        NavigationImportBookmarkFrame[]? frames = null; long frameStorage = 0;
        try
        {
            frames = c.Array<NavigationImportBookmarkFrame>(capacity, 40); frameStorage = ImportArrayStorage(capacity, 40);
            if (capacity == 0) throw ContentLimit("MaxNavigationDepth", c.Operation.Name);
            frames[0] = new() { Input = input, Output = plan.Bookmarks, Offset = navigationBookmarks.Length };
            var depth = 0;
            while (depth >= 0)
            {
                c.Operation.Charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Input!.Count) { frame = default; depth--; continue; }
                var index = frame.Next++; frame.Current = index; var source = frame.Input[index];
                c.Node(); c.Reserve(192);
                var target = NavigationImportTarget(context, source.Target, -1, -1, out var missing);
                if (missing is { } page)
                {
                    if (context.Options.MissingTargets != PdfNavigationMissingTargetPolicy.DropReferences) throw context.Conflict();
                    context.Missing(context.BookmarkPath(frames, depth), page);
                }
                PdfBookmarkColor? color = null;
                if (source.Color is { } rgb) { c.Reserve(64); color = new(rgb.Red, rgb.Green, rgb.Blue); }
                var result = new NavigationBookmark { Title = c.Text(source.Title, "Title"), Target = target,
                    Children = c.Array<NavigationBookmark>(source.Children.Count, IntPtr.Size), Expanded = source.Expanded,
                    Bold = source.Bold, Italic = source.Italic, Color = color };
                frame.Output![frame.Offset + index] = result;
                if (source.Children.Count == 0) continue;
                if (depth + 1 >= capacity) throw ContentLimit("MaxNavigationDepth", c.Operation.Name);
                frames[++depth] = new() { Input = source.Children, Output = result.Children };
            }
        }
        finally { if (frames is not null) Array.Clear(frames); frames = null; c.Release(frameStorage); }
        var replaced = NavigationImportOuterArrayStorage(navigationBookmarks.Length, navigationBookmarkStorage);
        var added = NavigationImportFacts(context) - start;
        plan.BookmarkStorage = checked(navigationBookmarkStorage - replaced + added.Storage);
        plan.BookmarkNodes = checked(navigationBookmarkNodes + added.Nodes); plan.BookmarkText = checked(navigationBookmarkText + added.Text);
        plan.ReplacedStorage += replaced;
    }

    private void StageNavigationImportLabels(NavigationImportContext context, NavigationImportPlan plan)
    {
        var ranges = context.Source.PageLabelRanges; var c = context.Candidate;
        if (ranges.Count == 0) return;
        if (context.Options is null) throw context.Conflict();
        if (!context.Options.IncludePageLabels)
        { context.Change(context.Path("/PageLabels"), "PageLabelsOmitted", null); return; }
        if (context.Selection.Length == 0) return;
        var start = NavigationImportFacts(context);
        plan.Labels = c.Array<NavigationLabel>(checked(navigationLabels.Length + context.Selection.Length), IntPtr.Size);
        CopyNavigationImportArray(navigationLabels, plan.Labels, c.Operation);
        string?[]? prefixes = null; long prefixStorage = 0;
        try
        {
            prefixes = c.Array<string?>(ranges.Count, IntPtr.Size); prefixStorage = ImportArrayStorage(ranges.Count, IntPtr.Size);
            for (var i = 0; i < context.Selection.Length; i++)
            {
                c.Operation.Charge(1); var page = context.Selection[i]; var rangeIndex = 0;
                while (rangeIndex + 1 < ranges.Count && ranges[rangeIndex + 1].StartPageIndex <= page)
                { c.Operation.Charge(1); rangeIndex++; }
                var range = ranges[rangeIndex];
                if (prefixes[rangeIndex] is null)
                { c.Node(); prefixes[rangeIndex] = c.Text(range.Prefix, "Prefix"); }
                var number = range.Style == PdfPageLabelStyle.None ? 1 : checked(range.StartNumber + (page - range.StartPageIndex));
                c.Node(); c.Reserve(96);
                var displayed = NavigationValueData.FormatLabel(range.Style, prefixes[rangeIndex]!, number,
                    NavigationTextLimit - navigationText - c.TextBytes, c.Operation.Charge,
                    amount => { if (amount >= 0) c.Reserve(amount); else c.Release(-amount); },
                    name => ContentLimit(name, c.Operation.Name), out var storage, out var bytes);
                displayed = null!; c.Release(storage); c.TextBytes += bytes;
                plan.Labels[navigationLabels.Length + i] = new(context.Incoming[i], range.Style, prefixes[rangeIndex]!, number);
            }
        }
        finally { if (prefixes is not null) Array.Clear(prefixes); prefixes = null; c.Release(prefixStorage); }
        var replaced = NavigationImportOuterArrayStorage(navigationLabels.Length, navigationLabelStorage);
        var added = NavigationImportFacts(context) - start;
        plan.LabelStorage = checked(navigationLabelStorage - replaced + added.Storage);
        plan.LabelNodes = checked(navigationLabelNodes + added.Nodes); plan.LabelText = checked(navigationLabelText + added.Text);
        plan.ReplacedStorage += replaced;
    }

    private long StageNavigationImportLinks(NavigationImportContext context, NavigationImportPlan plan)
    {
        var c = context.Candidate; NavigationPageLinks? first = null, last = null;
        long retiredNodes = 0;
        // Clone only chain nodes. Their existing immutable link arrays/resources
        // remain borrowed, with their ownership facts transferred unchanged.
        for (var old = navigationLinks; old is not null; old = old.Next)
        {
            c.Node(); c.Reserve(128); retiredNodes++; plan.ReplacedStorage += 128;
            var item = new NavigationPageLinks { Page = old.Page, Links = old.Links,
                Storage = old.Storage, Nodes = old.Nodes, TextBytes = old.TextBytes };
            if (last is null) first = item; else last.Next = item; last = item;
        }
        plan.Links = first;
        for (var i = 0; i < context.Selection.Length; i++)
        {
            c.Operation.Charge(1); PdfPageLinks? source = null;
            foreach (var page in context.Source.PageLinks)
            { c.Operation.Charge(1); if (page.PageIndex == context.Selection[i]) { source = page; break; } }
            if (source is null || source.Links.Count == 0) continue;
            RequireCapacity(NavigationLinkLimit, source.Links.Count, "MaxLinksPerPage", c.Operation.Name);
            // Count retained links before allocating an exact owned array.
            var count = 0;
            for (var j = 0; j < source.Links.Count; j++)
            {
                c.Operation.Charge(1);
                if (NavigationImportTargetPage(context, source.Links[j].Target) is { } target && context.Pages![target].FirstPlusOne == 0)
                {
                    if (context.Options?.MissingTargets != PdfNavigationMissingTargetPolicy.DropReferences) throw context.Conflict();
                }
                else count++;
            }
            var start = NavigationImportFacts(context);
            c.Node(); c.Reserve(128);
            var result = new NavigationPageLinks { Page = context.Incoming[i], Links = c.Array<NavigationLink>(count, IntPtr.Size) };
            if (last is null) plan.Links = result; else last.Next = result; last = result;
            var next = 0;
            for (var j = 0; j < source.Links.Count; j++)
            {
                c.Operation.Charge(1); var link = source.Links[j];
                var target = NavigationImportTarget(context, link.Target, context.Selection[i], i, out var missing);
                if (missing is { } page)
                {
                    // Paths identify the pre-import source location, so a link
                    // omitted from repeated occurrences is reported once.
                    if (context.Pages![context.Selection[i]].FirstPlusOne == i + 1)
                        context.Missing(context.Path("/PageLinks/", context.Selection[i], "/Links/", j), page);
                    continue;
                }
                c.Node(); c.Reserve(192); var box = link.Rectangle;
                result.Links[next++] = new NavigationLink { Rectangle = new(box.Left, box.Bottom, box.Right, box.Top),
                    Target = target!, Contents = link.Contents is null ? null : c.Text(link.Contents, "Contents"), Print = link.Print,
                    SourcePageIndex = context.Selection[i], SourceLinkIndex = j };
            }
            var added = NavigationImportFacts(context) - start;
            result.Storage = added.Storage; result.Nodes = added.Nodes; result.TextBytes = added.Text;
        }
        return retiredNodes;
    }

    private static NavigationDestination NavigationImportDestination(NavigationImportContext context,
        PdfDestination source, int selected)
    {
        var c = context.Candidate; c.Node(); c.Reserve(192);
        return new(context.Incoming[selected], new(checked(context.Owner.pageCount + selected), source.Kind,
            source.Left, source.Bottom, source.Right, source.Top, source.Zoom));
    }

    private static int? NavigationImportTargetPage(NavigationImportContext context, PdfNavigationTarget? target)
    {
        switch (target)
        {
            case null: return null;
            case PdfPageDestinationTarget direct: return direct.Destination.PageIndex;
            case PdfUriTarget: return null;
            case PdfNamedDestinationTarget named:
                return context.Source.NamedDestinations[NavigationImportSourceName(context, named.Name)].Destination.PageIndex;
            default: throw new InvalidOperationException("Source navigation target was not admitted.");
        }
    }

    private static int NavigationImportSourceName(NavigationImportContext context, string name)
    {
        for (var i = 0; i < context.Source.NamedDestinations.Count; i++)
        {
            context.Candidate.Operation.Charge(1);
            if (NavigationTextEquals(name, context.Source.NamedDestinations[i].Name, context.Candidate.Operation.Charge)) return i;
        }
        throw new InvalidOperationException("Source named destination was not resolved.");
    }

    private static NavigationTarget? NavigationImportTarget(NavigationImportContext context, PdfNavigationTarget? source,
        int owningSourcePage, int selectedOccurrence, out int? missing)
    {
        missing = null;
        if (source is null) return null;
        var c = context.Candidate; c.Operation.Charge(1);
        PdfDestination? destination = null; NavigationName? named = null;
        switch (source)
        {
            case PdfUriTarget uri:
                c.Node(); c.Reserve(96); return new() { Uri = c.Text(uri.Uri, "Uri") };
            case PdfPageDestinationTarget direct: destination = direct.Destination; break;
            case PdfNamedDestinationTarget reference:
                var index = NavigationImportSourceName(context, reference.Name);
                destination = context.Source.NamedDestinations[index].Destination; named = context.Names![index]; break;
            default: throw new InvalidOperationException("Source navigation target was not admitted.");
        }
        var selected = context.Pages![destination.PageIndex].FirstPlusOne - 1;
        if (selected < 0) { missing = destination.PageIndex; return null; }
        if (destination.PageIndex == owningSourcePage && selectedOccurrence >= 0)
        {
            // A global name still identifies the first occurrence. A later
            // repeated self-link must instead bind its own page explicitly.
            if (selected != selectedOccurrence) named = null;
            selected = selectedOccurrence;
        }
        c.Node(); c.Reserve(96);
        if (named is not null) return new() { Name = c.Text(named.Name, "Name", true) };
        return new() { Destination = NavigationImportDestination(context, destination, selected) };
    }

    private static string NavigationImportPrefixedText(NavigationImportContext context, string prefix, string name)
    {
        var c = context.Candidate;
        var units = checked((long)prefix.Length + name.Length);
        if (units > int.MaxValue) throw ContentLimit("MaxNavigationTextBytes", c.Operation.Name);
        long bytes = 0;
        for (var part = 0; part < 2; part++)
        {
            var text = part == 0 ? prefix : name;
            for (var at = 0; at < text.Length; at++)
            {
                c.Operation.Charge(1); var value = text[at];
                if (char.IsHighSurrogate(value))
                {
                    if (++at >= text.Length || !char.IsLowSurrogate(text[at]))
                        throw new ArgumentException("Invalid Unicode navigation name.", "DestinationNamePrefix");
                    c.Operation.Charge(1); bytes += 4;
                }
                else if (char.IsLowSurrogate(value)) throw new ArgumentException("Invalid Unicode navigation name.", "DestinationNamePrefix");
                else bytes += value < 128 ? 1 : value < 2048 ? 2 : 3;
                RequireCapacity(context.Owner.NavigationTextLimit,
                    checked(context.Owner.navigationText + c.TextBytes + bytes), "MaxNavigationTextBytes", c.Operation.Name);
            }
        }
        c.Reserve(checked(128 + 2 * units)); c.TextBytes += bytes;
        return string.Create((int)units, (prefix, name, operation: c.Operation), static (output, state) =>
        {
            for (var part = 0; part < 2; part++)
            {
                var value = part == 0 ? state.prefix : state.name;
                var offset = part == 0 ? 0 : state.prefix.Length;
                for (var at = 0; at < value.Length;)
                {
                    var count = Math.Min(1024, value.Length - at); state.operation.Charge(count);
                    value.AsSpan(at, count).CopyTo(output.Slice(offset + at, count)); at += count;
                }
            }
        });
    }

    private readonly record struct NavigationImportAllocation(long Storage, long Nodes, long Text)
    {
        public static NavigationImportAllocation operator -(NavigationImportAllocation left, NavigationImportAllocation right)
            => new(left.Storage - right.Storage, left.Nodes - right.Nodes, left.Text - right.Text);
    }
    private static NavigationImportAllocation NavigationImportFacts(NavigationImportContext context)
        => new(context.Candidate.Storage - context.ReportStorage - context.PageReports.Storage
            - context.NameReports.Storage - context.Changes.Storage, context.Candidate.Nodes - context.ReportNodes,
            context.Candidate.TextBytes - context.ReportText);
    private static void NavigationImportReportFacts(NavigationImportContext context, long storage, long nodes, long text)
    {
        context.ReportStorage += context.Candidate.Storage - storage;
        context.ReportNodes += context.Candidate.Nodes - nodes;
        context.ReportText += context.Candidate.TextBytes - text;
    }
    private static long NavigationImportOuterArrayStorage(int count, long recordedStorage)
    {
        var storage = ImportArrayStorage(count, IntPtr.Size);
        return recordedStorage >= storage ? storage : 0;
    }
    private static void CopyNavigationImportArray<T>(T[] source, T[] destination, NavigationOperation operation)
    {
        for (var at = 0; at < source.Length;)
        {
            var n = Math.Min(1024, source.Length - at); operation.Charge(n);
            source.AsSpan(at, n).CopyTo(destination.AsSpan(at, n)); at += n;
        }
    }

    private static int NavigationImportDigits(int value)
    { var count = 1; while (value >= 10) { count++; value /= 10; } return count; }
}
