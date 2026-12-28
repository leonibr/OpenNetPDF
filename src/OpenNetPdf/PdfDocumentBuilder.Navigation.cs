namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Page objects are stable identities. Public indices are resolved only when
    // admitting a new value or producing a detached snapshot/output plan.
    private sealed class NavigationDestination(Page page, PdfDestination value)
    { internal Page Page = page; internal PdfDestination Value = value; internal int Object; }
    private sealed class NavigationTarget
    {
        internal NavigationDestination? Destination;
        internal string? Name, Uri;
    }
    private sealed class NavigationName(string name, NavigationDestination destination)
    { internal string Name = name; internal NavigationDestination Destination = destination; }
    private sealed class NavigationBookmark
    {
        internal string Title = "";
        internal NavigationTarget? Target;
        internal NavigationBookmark[] Children = [];
        internal bool Expanded, Bold, Italic;
        internal PdfBookmarkColor? Color;
        internal int Object, ParentObject, PreviousObject, NextObject, VisibleDescendants;
    }
    private sealed class NavigationLink
    {
        internal required PdfPageBox Rectangle;
        internal required NavigationTarget Target;
        internal string? Contents;
        internal bool Print;
        internal int Object;
        internal CopiedPdfValue? Native;
        internal CopiedPdfBatch? Batch;
        internal int SourcePageIndex = -1, SourceLinkIndex = -1;
        internal bool GeometryChanged;
        internal object? StructureIdentity;
        internal bool HasInertOptionalContent;
        internal OptionalContentBinding? OptionalContent;
        internal double[]? QuadPoints;
    }
    private sealed class NavigationPageLinks
    {
        internal required Page Page;
        internal NavigationLink[] Links = [];
        internal NavigationPageLinks? Next;
        internal long Storage, Nodes, TextBytes;
    }
    private sealed class NavigationLabel(Page page, PdfPageLabelStyle style, string prefix, long number)
    { internal Page Page = page; internal PdfPageLabelStyle Style = style; internal string Prefix = prefix; internal long Number = number; }

    private NavigationName[] navigationNames = [];
    private NavigationBookmark[] navigationBookmarks = [];
    private NavigationLabel[] navigationLabels = [];
    private NavigationPageLinks? navigationLinks;
    private long navigationNameStorage, navigationNameNodes, navigationNameText;
    private long navigationBookmarkStorage, navigationBookmarkNodes, navigationBookmarkText;
    private long navigationLabelStorage, navigationLabelNodes, navigationLabelText;
    private long navigationNodes, navigationText;
    private int navigationNamesObject, navigationLabelsObject, navigationOutlineObject;
    private NavigationResourceLimits? navigationOperationLimits;
    private int NavigationNodeLimit => navigationOperationLimits?.MaxNavigationNodes ?? options.MaxNavigationNodes;
    private long NavigationTextLimit => navigationOperationLimits?.MaxNavigationTextBytes ?? options.MaxNavigationTextBytes;
    private int NavigationDepthLimit => navigationOperationLimits?.MaxNavigationDepth ?? options.MaxNavigationDepth;
    private int NavigationLinkLimit => navigationOperationLimits?.MaxLinksPerPage ?? options.MaxLinksPerPage;

    private sealed class NavigationOperation(string name, Action<long> charge, Action<long> reserve, Action<long> release)
    {
        internal string Name = name;
        internal void Charge(long amount) => charge(amount);
        internal void Reserve(long amount) => reserve(amount);
        internal void Release(long amount) => release(amount);
    }
    private sealed class NavigationCandidate
    {
        internal readonly NavigationOperation Operation;
        private readonly PdfDocumentBuilder owner;
        private readonly long baseNodes, baseText;
        internal long Nodes, TextBytes, Storage;
        internal NavigationCandidate(PdfDocumentBuilder owner, PatternOperation operation, long replacedNodes = 0, long replacedText = 0)
            : this(owner, operation.Name, operation.Charge, operation.Reserve, operation.Release, replacedNodes, replacedText) { }
        internal NavigationCandidate(PdfDocumentBuilder owner, string operation, Action<long> charge, Action<long> reserve,
            Action<long> release, long replacedNodes = 0, long replacedText = 0)
        { this.owner = owner; Operation = new(operation, charge, reserve, release); baseNodes = owner.navigationNodes - replacedNodes; baseText = owner.navigationText - replacedText; }
        internal void Node(long count = 1)
        { Operation.Charge(count); RequireCapacity(owner.NavigationNodeLimit, checked(baseNodes + Nodes + count), "MaxNavigationNodes", Operation.Name); Nodes += count; }
        internal void Reserve(long count) { Operation.Reserve(count); Storage = checked(Storage + count); }
        internal void Release(long count) { Operation.Release(count); Storage -= count; }
        internal T[] Array<T>(int count, int size)
        {
            if (count < 0 || count > System.Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Operation.Name);
            var storage = ImportArrayStorage(count, size); Reserve(storage); Operation.Charge(count); return new T[count];
        }
        internal string Text(string value, string parameter, bool nonempty = false)
        {
            ArgumentNullException.ThrowIfNull(value, parameter);
            if (nonempty && value.Length == 0) throw new ArgumentException("Navigation text must not be empty.", parameter);
            long bytes = 0;
            for (var at = 0; at < value.Length; at++)
            {
                Operation.Charge(1); var c = value[at];
                if (char.IsHighSurrogate(c))
                {
                    if (++at >= value.Length || !char.IsLowSurrogate(value[at])) throw new ArgumentException("Invalid Unicode navigation text.", parameter);
                    Operation.Charge(1); bytes += 4;
                }
                else if (char.IsLowSurrogate(c)) throw new ArgumentException("Invalid Unicode navigation text.", parameter);
                else bytes += c < 128 ? 1 : c < 2048 ? 2 : 3;
                RequireCapacity(owner.NavigationTextLimit, checked(baseText + TextBytes + bytes), "MaxNavigationTextBytes", Operation.Name);
            }
            TextBytes += bytes;
            if (value.Length == 0) return string.Empty;
            Reserve(checked(128 + 2L * value.Length));
            return string.Create(value.Length, (value, Operation), static (output, state) =>
            {
                for (var at = 0; at < output.Length; at += 1024)
                { var n = Math.Min(1024, output.Length - at); state.Operation.Charge(n); state.value.AsSpan(at, n).CopyTo(output.Slice(at, n)); }
            });
        }
        internal NavigationDestination Destination(PdfDestination value, string parameter)
        {
            if (!NavigationValueData.ValidDestination(value, owner.pageCount, Operation.Charge)) throw new ArgumentException("Invalid local destination.", parameter);
            Node(); Reserve(192); return new(owner.pages[value.PageIndex], new(value.PageIndex, value.Kind, value.Left, value.Bottom, value.Right, value.Top, value.Zoom));
        }
        internal string NameText(string value, string parameter)
        {
            var result = Text(value, parameter);
            foreach (var c in result)
            { Operation.Charge(1); if (c < 32 || c == 127 || c is >= '\u0080' and <= '\u009f') throw new ArgumentException("Destination names must be displayable Unicode text.", parameter); }
            return result;
        }
        internal NavigationTarget Target(PdfNavigationTarget? value, string parameter)
        {
            ArgumentNullException.ThrowIfNull(value, parameter); Node(); Reserve(96);
            switch (value)
            {
                case PdfPageDestinationTarget page: return new() { Destination = Destination(page.Destination, parameter) };
                case PdfNamedDestinationTarget named:
                    var name = NameText(named.Name, parameter);
                    if (owner.FindNavigationName(name, Operation.Charge) is null) throw new ArgumentException("Unknown named destination.", parameter);
                    return new() { Name = name };
                case PdfUriTarget uri:
                    if (!NavigationValueData.ValidUri(uri.Uri, Operation.Charge)) throw new ArgumentException("Invalid URI target.", parameter);
                    return new() { Uri = Text(uri.Uri, parameter) };
                default: throw new ArgumentException("Unknown navigation target kind.", parameter);
            }
        }
    }

    private NavigationName? FindNavigationName(string name, Action<long> charge)
    {
        foreach (var item in navigationNames)
        { charge(1); if (NavigationTextEquals(item.Name, name, charge)) return item; }
        return null;
    }
    private static bool NavigationTextEquals(string left, string right, Action<long> charge)
    {
        charge(1); if (left.Length != right.Length) return false;
        for (var at = 0; at < left.Length; at += 1024)
        { var n = Math.Min(1024, left.Length - at); charge(n); if (!left.AsSpan(at, n).SequenceEqual(right.AsSpan(at, n))) return false; }
        return true;
    }
    private void PublishNavigationCounters(NavigationCandidate candidate, long oldNodes, long oldText, long oldStorage)
    {
        navigationNodes = checked(navigationNodes - oldNodes + candidate.Nodes);
        navigationText = checked(navigationText - oldText + candidate.TextBytes);
        liveStorage -= oldStorage;
    }
}
