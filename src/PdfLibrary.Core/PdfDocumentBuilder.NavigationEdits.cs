using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class NavigationRemovalPlan
    {
        internal NavigationName[] Names = [];
        internal NavigationBookmark[] Bookmarks = [];
        internal NavigationLabel[] Labels = [];
        internal NavigationPageLinks? Links;
        internal PdfNavigationEditReport Report = null!;
        internal long Storage, ReplacedStorage, Nodes, TextBytes, ReportStorage;
        internal long NameStorage, NameNodes, NameText;
        internal long BookmarkStorage, BookmarkNodes, BookmarkText;
        internal long LabelStorage, LabelNodes, LabelText;
        internal void Clear() { Names = []; Bookmarks = []; Labels = []; Links = null; Report = null!; }
    }

    private sealed class NavigationEditBuffer<T>(NavigationCandidate candidate, int size)
    {
        private T[] items = [];
        private long storage;
        internal int Count;
        internal long Storage => storage;
        internal T this[int index] => items[index];
        internal void Add(T value)
        {
            if (Count == items.Length)
            {
                var capacity = Math.Max(4L, 2L * items.Length);
                if (capacity > Array.MaxLength) capacity = Array.MaxLength;
                if (capacity <= Count) throw ContentLimit("MaxAccountedStorageBytes", candidate.Operation.Name);
                var next = candidate.Array<T>((int)capacity, size);
                for (var i = 0; i < Count; i++) { candidate.Operation.Charge(1); next[i] = items[i]; }
                Array.Clear(items); items = next; candidate.Release(storage);
                storage = ImportArrayStorage((int)capacity, size);
            }
            items[Count++] = value;
        }
        internal T[] Snapshot()
        {
            if (Count == 0) return [];
            var result = candidate.Array<T>(Count, size);
            for (var i = 0; i < Count; i++) { candidate.Operation.Charge(1); result[i] = items[i]; }
            return result;
        }
        internal void Clear() { Array.Clear(items); items = []; candidate.Release(storage); storage = 0; Count = 0; }
    }

    private readonly record struct NavigationEditString(string Source, string Copy);
    private struct NavigationEditFrame
    {
        internal NavigationBookmark[]? Source, Output;
        internal int Next, Current;
    }
    private readonly record struct NavigationEditFacts(long Storage, long Nodes, long Text);

    private sealed class NavigationRemovalContext
    {
        internal readonly PdfDocumentBuilder Owner;
        internal readonly Page Removed;
        internal readonly PdfNavigationMissingTargetPolicy Policy;
        internal readonly NavigationCandidate Candidate;
        internal readonly NavigationEditBuffer<PdfNavigationChange> Changes;
        internal readonly NavigationEditBuffer<NavigationEditString> Strings;
        internal long ReportStorage, ReportNodes, ReportText;
        internal NavigationRemovalContext(PdfDocumentBuilder owner, Page removed, PdfNavigationMissingTargetPolicy policy, NavigationCandidate candidate)
        {
            Owner = owner; Removed = removed; Policy = policy; Candidate = candidate;
            Changes = new(candidate, IntPtr.Size); Strings = new(candidate, 16);
        }
        internal NavigationEditFacts Facts() => new(Candidate.Storage - ReportStorage - Changes.Storage, Candidate.Nodes - ReportNodes, Candidate.TextBytes - ReportText);
        internal string Text(string source)
        {
            for (var i = 0; i < Strings.Count; i++)
            { Candidate.Operation.Charge(1); var item = Strings[i]; if (ReferenceEquals(source, item.Source)) return item.Copy; }
            var copy = Candidate.Text(source, "navigation"); Strings.Add(new(source, copy)); return copy;
        }
        internal bool TargetsRemoved(NavigationTarget target)
        {
            Candidate.Operation.Charge(1);
            if (target.Destination is { } destination) return ReferenceEquals(destination.Page, Removed);
            if (target.Name is { } name)
            {
                var definition = Owner.FindNavigationName(name, Candidate.Operation.Charge)
                    ?? throw new InvalidOperationException("A retained navigation name is unresolved.");
                return ReferenceEquals(definition.Destination.Page, Removed);
            }
            return false;
        }
        internal void Change(string prefix, int first, int? second = null)
        {
            Refuse();
            Span<char> buffer = stackalloc char[96];
            Candidate.Operation.Charge(buffer.Length);
            var length = Append(buffer, 0, prefix); length = AppendNumber(buffer, length, first);
            if (second is { } index) { length = Append(buffer, length, "/Links/"); length = AppendNumber(buffer, length, index); }
            var storage = checked(128 + 2L * length);
            Candidate.Reserve(storage); AdmitReportText(length);
            var path = new string(buffer[..length]); AddChange(path, storage);
        }
        internal void BookmarkChange(NavigationEditFrame[] frames, int depth)
        {
            Refuse(); var length = "/Bookmarks/".Length;
            for (var i = 0; i <= depth; i++)
            { Candidate.Operation.Charge(1); length = checked(length + DecimalLength(frames[i].Current) + (i == 0 ? 0 : "/Children/".Length)); }
            var storage = checked(128 + 2L * length); Candidate.Reserve(storage); AdmitReportText(length);
            var path = string.Create(length, (frames, depth, Candidate.Operation), static (output, state) =>
            {
                var at = 0;
                for (var i = 0; i <= state.depth; i++)
                {
                    state.Operation.Charge(32); var prefix = i == 0 ? "/Bookmarks/" : "/Children/";
                    prefix.AsSpan().CopyTo(output[at..]); at += prefix.Length;
                    state.frames[i].Current.TryFormat(output[at..], out var written, provider: CultureInfo.InvariantCulture); at += written;
                }
            });
            AddChange(path, storage);
        }
        private void AdmitReportText(int length)
        {
            RequireCapacity(Owner.NavigationTextLimit, checked(Candidate.TextBytes + length), "MaxNavigationTextBytes", Candidate.Operation.Name);
            Candidate.TextBytes += length; ReportText += length;
        }
        private void AddChange(string path, long storage)
        {
            Candidate.Node(); Candidate.Reserve(64); ReportNodes++; ReportStorage = checked(ReportStorage + storage + 64);
            Changes.Add(new(path, "RemovedPageTarget", Removed.Index));
        }
        private void Refuse()
        {
            if (Policy != PdfNavigationMissingTargetPolicy.DropReferences)
                throw new PdfException("UnsupportedFeature", Candidate.Operation.Name, featureId: "PDF-022");
        }
        private static int DecimalLength(int number)
        { var length = 1; while (number >= 10) { number /= 10; length++; } return length; }
        internal NavigationDestination Destination(NavigationDestination source)
        {
            Candidate.Node(); Candidate.Reserve(192); var value = source.Value;
            return new(source.Page, new(value.PageIndex, value.Kind, value.Left, value.Bottom, value.Right, value.Top, value.Zoom));
        }
        internal NavigationTarget Target(NavigationTarget source)
        {
            Candidate.Node(); Candidate.Reserve(96);
            return new() { Destination = source.Destination is null ? null : Destination(source.Destination),
                Name = source.Name is null ? null : Text(source.Name), Uri = source.Uri is null ? null : Text(source.Uri) };
        }
    }

    private NavigationRemovalPlan StageNavigationRemoval(Page removed, PdfNavigationMissingTargetPolicy policy,
        Action<long> charge, Action<long> reserve, Action<long> release, string operation)
    {
        if (policy is not PdfNavigationMissingTargetPolicy.Refuse and not PdfNavigationMissingTargetPolicy.DropReferences)
            throw new ArgumentOutOfRangeException(nameof(policy));
        var candidate = new NavigationCandidate(this, operation, charge, reserve, release, navigationNodes, navigationText);
        candidate.Reserve(640); // Plan, context and their bounded buffer wrappers.
        var plan = new NavigationRemovalPlan(); var context = new NavigationRemovalContext(this, removed, policy, candidate);
        context.ReportStorage = 640; // Temporary staging wrappers leave with the detached report debit.
        NavigationEditFrame[]? frames = null;
        try
        {
            plan.ReplacedStorage = checked(navigationNameStorage + navigationBookmarkStorage + navigationLabelStorage);
            for (var entry = navigationLinks; entry is not null; entry = entry.Next)
            { charge(1); plan.ReplacedStorage = checked(plan.ReplacedStorage + entry.Storage); }

            var before = context.Facts(); var names = 0;
            foreach (var item in navigationNames) { charge(1); if (!ReferenceEquals(item.Destination.Page, removed)) names++; }
            plan.Names = candidate.Array<NavigationName>(names, IntPtr.Size); var at = 0;
            for (var i = 0; i < navigationNames.Length; i++)
            {
                charge(1); var item = navigationNames[i];
                if (ReferenceEquals(item.Destination.Page, removed)) { context.Change("/NamedDestinations/", i); continue; }
                candidate.Node(); candidate.Reserve(64); plan.Names[at++] = new(context.Text(item.Name), context.Destination(item.Destination));
            }
            context.Strings.Clear(); var after = context.Facts();
            plan.NameStorage = after.Storage - before.Storage; plan.NameNodes = after.Nodes - before.Nodes; plan.NameText = after.Text - before.Text;

            before = context.Facts();
            var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
            var frameStorage = ImportArrayStorage(capacity, 32); candidate.Reserve(frameStorage); charge(capacity);
            frames = new NavigationEditFrame[capacity];
            plan.Bookmarks = candidate.Array<NavigationBookmark>(navigationBookmarks.Length, IntPtr.Size);
            frames[0] = new() { Source = navigationBookmarks, Output = plan.Bookmarks }; var depth = 0;
            while (depth >= 0)
            {
                charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Source!.Length) { frame = default; depth--; continue; }
                var index = frame.Next++; frame.Current = index; var source = frame.Source[index];
                candidate.Node(); candidate.Reserve(192);
                NavigationTarget? target = null;
                if (source.Target is { } value)
                {
                    if (context.TargetsRemoved(value)) context.BookmarkChange(frames, depth);
                    else target = context.Target(value);
                }
                var children = candidate.Array<NavigationBookmark>(source.Children.Length, IntPtr.Size);
                PdfBookmarkColor? color = null;
                if (source.Color is { } c) { candidate.Reserve(64); color = new(c.Red, c.Green, c.Blue); }
                frame.Output![index] = new() { Title = context.Text(source.Title), Target = target, Children = children,
                    Expanded = source.Expanded, Bold = source.Bold, Italic = source.Italic, Color = color };
                if (children.Length == 0) continue;
                if (++depth >= frames.Length) throw ContentLimit("MaxNavigationDepth", operation);
                frames[depth] = new() { Source = source.Children, Output = children };
            }
            Array.Clear(frames); frames = null; candidate.Release(frameStorage); context.Strings.Clear();
            after = context.Facts(); plan.BookmarkStorage = after.Storage - before.Storage;
            plan.BookmarkNodes = after.Nodes - before.Nodes; plan.BookmarkText = after.Text - before.Text;

            before = context.Facts(); var labelCount = 0;
            foreach (var label in navigationLabels) { charge(1); if (!ReferenceEquals(label.Page, removed)) labelCount++; }
            plan.Labels = candidate.Array<NavigationLabel>(labelCount, IntPtr.Size); at = 0;
            foreach (var source in navigationLabels)
            {
                charge(1); if (ReferenceEquals(source.Page, removed)) continue;
                candidate.Node(); candidate.Reserve(96); var prefix = context.Text(source.Prefix);
                var displayed = NavigationValueData.FormatLabel(source.Style, prefix, source.Number,
                    NavigationTextLimit - candidate.TextBytes, charge,
                    amount => { if (amount >= 0) candidate.Reserve(amount); else candidate.Release(-amount); },
                    name => ContentLimit(name, operation), out var storage, out var bytes);
                displayed = null!; candidate.Release(storage); candidate.TextBytes += bytes;
                plan.Labels[at++] = new(source.Page, source.Style, prefix, source.Number);
            }
            context.Strings.Clear(); after = context.Facts(); plan.LabelStorage = after.Storage - before.Storage;
            plan.LabelNodes = after.Nodes - before.Nodes; plan.LabelText = after.Text - before.Text;

            NavigationPageLinks? last = null;
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                charge(1); var page = pages[pageIndex]; if (ReferenceEquals(page, removed)) continue;
                var source = NavigationLinksFor(page, charge); if (source is null) continue;
                before = context.Facts(); var count = 0;
                foreach (var link in source.Links) { charge(1); if (!context.TargetsRemoved(link.Target)) count++; }
                candidate.Node(); candidate.Reserve(128);
                var links = candidate.Array<NavigationLink>(count, IntPtr.Size);
                var entry = new NavigationPageLinks { Page = page, Links = links };
                if (last is null) plan.Links = entry; else last.Next = entry; last = entry; at = 0;
                for (var i = 0; i < source.Links.Length; i++)
                {
                    charge(1); var link = source.Links[i];
                    if (context.TargetsRemoved(link.Target)) { context.Change("/PageLinks/", pageIndex, i); continue; }
                    candidate.Node(); candidate.Reserve(192);
                    OptionalContentBinding? optional = null;
                    if (link.OptionalContent is { } binding)
                    { candidate.Reserve(128); optional = new(binding.Id, binding.Group, ""); }
                    links[at++] = new() { Rectangle = new(link.Rectangle.Left, link.Rectangle.Bottom, link.Rectangle.Right, link.Rectangle.Top),
                        Target = context.Target(link.Target), Contents = link.Contents is null ? null : context.Text(link.Contents), Print = link.Print,
                        Native = link.Native, Batch = link.Batch, SourcePageIndex = link.SourcePageIndex, SourceLinkIndex = link.SourceLinkIndex,
                        GeometryChanged = link.GeometryChanged, StructureIdentity=link.StructureIdentity??link, HasInertOptionalContent = link.HasInertOptionalContent,
                        OptionalContent = optional,
                        QuadPoints = CopyQuads(link.QuadPoints) };
                }
                context.Strings.Clear(); after = context.Facts();
                entry.Storage = after.Storage - before.Storage; entry.Nodes = after.Nodes - before.Nodes; entry.TextBytes = after.Text - before.Text;
            }
            var changes = context.Changes.Snapshot();
            context.ReportStorage += changes.Length == 0 ? 0 : ImportArrayStorage(changes.Length, IntPtr.Size);
            candidate.Reserve(128); context.ReportStorage += 128;
            plan.Report = new(changes); context.Changes.Clear();
            plan.ReportStorage = context.ReportStorage;
            plan.Storage = candidate.Storage - context.ReportStorage;
            plan.Nodes = candidate.Nodes - context.ReportNodes; plan.TextBytes = candidate.TextBytes - context.ReportText;
            return plan;
        }
        catch { plan.Clear(); throw; }
        finally
        {
            if (frames is not null) Array.Clear(frames); frames = null;
            context.Strings.Clear(); context.Changes.Clear();
        }
        double[]? CopyQuads(double[]? input)
        {
            if (input is null) return null;
            var result = candidate.Array<double>(input.Length, sizeof(double));
            for (var i = 0; i < input.Length; i++) { charge(1); result[i] = input[i]; }
            return result;
        }
    }

    private readonly record struct NavigationDestinationResize(NavigationDestination Target, PdfDestination Value);
    private readonly record struct NavigationLinkResize(NavigationPageLinks Owner, NavigationLink Target, PdfPageBox Rectangle,
        double[]? QuadPoints, long StorageDelta);
    private sealed class NavigationResizePlan
    {
        internal NavigationDestinationResize[] Destinations = [];
        internal NavigationLinkResize[] Links = [];
        internal long Storage, ReplacedStorage, PlanStorage;
        internal void Apply()
        {
            foreach (var item in Destinations) item.Target.Value = item.Value;
            foreach (var item in Links)
            { item.Target.Rectangle = item.Rectangle; item.Target.GeometryChanged = true; item.Target.QuadPoints = item.QuadPoints; item.Owner.Storage += item.StorageDelta; }
        }
        internal void Clear() { Destinations = []; Links = []; }
    }

    private NavigationResizePlan StageNavigationResize(Page page, PageScale delta,
        Action<long> charge, Action<long> reserve, Action<long> release, string operation)
    {
        var candidate = new NavigationCandidate(this, operation, charge, reserve, release, navigationNodes, navigationText);
        candidate.Reserve(256); var plan = new NavigationResizePlan();
        var destinations = new NavigationEditBuffer<NavigationDestinationResize>(candidate, 16);
        var links = new NavigationEditBuffer<NavigationLinkResize>(candidate, 40);
        NavigationEditFrame[]? frames = null;
        try
        {
            foreach (var name in navigationNames) { charge(1); Destination(name.Destination); }
            var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
            var frameStorage = ImportArrayStorage(capacity, 32); candidate.Reserve(frameStorage); charge(capacity);
            frames = new NavigationEditFrame[capacity]; frames[0].Source = navigationBookmarks; var depth = 0;
            while (depth >= 0)
            {
                charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Source!.Length) { frame = default; depth--; continue; }
                var item = frame.Source[frame.Next++];
                if (item.Target?.Destination is { } destination) Destination(destination);
                if (item.Children.Length == 0) continue;
                if (++depth >= frames.Length) throw ContentLimit("MaxNavigationDepth", operation);
                frames[depth].Source = item.Children;
            }
            Array.Clear(frames); frames = null; candidate.Release(frameStorage);
            for (var entry = navigationLinks; entry is not null; entry = entry.Next)
            foreach (var link in entry.Links)
            {
                charge(1); if (link.Target.Destination is { } destination) Destination(destination);
                if (!ReferenceEquals(entry.Page, page)) continue;
                var value = link.Rectangle;
                var left = Coordinate(value.Left, true); var right = Coordinate(value.Right, true);
                var bottom = Coordinate(value.Bottom, false); var top = Coordinate(value.Top, false);
                if (right <= left || top <= bottom) throw InvalidGeometry();
                candidate.Reserve(64);
                var quads = TransformQuads(link);
                var newQuadStorage = quads is null ? 0 : ImportArrayStorage(quads.Length, sizeof(double));
                var oldQuadStorage = link.QuadPoints is null ? 0 : ImportArrayStorage(link.QuadPoints.Length, sizeof(double));
                links.Add(new(entry, link, new(left, bottom, right, top), quads, newQuadStorage - oldQuadStorage));
                plan.Storage += 64 + newQuadStorage; plan.ReplacedStorage += 64 + oldQuadStorage;
            }
            plan.Destinations = destinations.Snapshot(); plan.Links = links.Snapshot();
            destinations.Clear(); links.Clear(); plan.PlanStorage = candidate.Storage - plan.Storage;
            // Apply has no callbacks or allocations; charge its complete bounded loops before publication.
            charge(checked((long)plan.Destinations.Length + plan.Links.Length));
            return plan;
        }
        catch { plan.Clear(); throw; }
        finally { if (frames is not null) Array.Clear(frames); frames = null; destinations.Clear(); links.Clear(); }

        void Destination(NavigationDestination target)
        {
            charge(1); if (!ReferenceEquals(target.Page, page)) return;
            for (var i = 0; i < destinations.Count; i++) { charge(1); if (ReferenceEquals(destinations[i].Target, target)) return; }
            var value = target.Value;
            var left = NullableCoordinate(value.Left, true); var right = NullableCoordinate(value.Right, true);
            var bottom = NullableCoordinate(value.Bottom, false); var top = NullableCoordinate(value.Top, false);
            if (value.Kind == PdfDestinationKind.FitR && (right <= left || top <= bottom)) throw InvalidGeometry();
            candidate.Reserve(128);
            destinations.Add(new(target, new(value.PageIndex, value.Kind, left, bottom, right, top, value.Zoom)));
            plan.Storage += 128; plan.ReplacedStorage += 128;
        }
        double? NullableCoordinate(double? value, bool x) => value is null ? null : Coordinate(value.Value, x);
        double[]? TransformQuads(NavigationLink link)
        {
            CopiedPdfValue? original = null;
            if (link.QuadPoints is null && link.Native is { } native)
            {
                foreach (var field in CopiedDereference(native, charge).Entries)
                {
                    charge(1); if (!CopiedKey(field.Name, "QuadPoints", charge)) continue;
                    var value = CopiedDereference(field.Value, charge); if (value.Kind != CopiedPdfKind.Null) original = value; break;
                }
            }
            var count = link.QuadPoints?.Length ?? original?.Items.Length ?? 0;
            if (count == 0) return null;
            var result = candidate.Array<double>(count, sizeof(double));
            for (var i = 0; i < count; i++)
            {
                charge(1); var component=link.QuadPoints is null?CopiedDereference(original!.Items[i],charge):null;
                var value = link.QuadPoints is { } current ? current[i] : component!.Integer is { } integer?integer:component.Real;
                result[i] = Coordinate(value, (i & 1) == 0);
            }
            original = null; return result;
        }
        double Coordinate(double value, bool x)
        {
            charge(2); var result = x ? delta.X * value + delta.TranslateX : delta.Y * value + delta.TranslateY;
            if (!double.IsFinite(result)) throw InvalidGeometry(); return result;
        }
        PdfException InvalidGeometry() => new("UnsupportedFeature", operation, featureId: "PDF-022");
    }
}
