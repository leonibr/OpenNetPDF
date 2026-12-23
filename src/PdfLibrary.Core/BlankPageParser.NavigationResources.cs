namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Semantic navigation is separate from the native resource DAG: outline
    // Parent/Prev links are topology, never recursively copied resources.
    private sealed class SourceNavigationData : IDisposable
    {
        private BlankPageParser? owner;
        private long storage, snapshotStorage;
        internal PdfNavigation Navigation = null!;
        internal Value[][] OriginalPageLinks = [];
        internal bool[][] OriginalPageInertOptionalContent = [];
        internal Dictionary?[] OriginalPageResources = [];
        internal SourceAnnotationPage[] AnnotationPages = [];
        internal readonly System.Collections.Generic.Dictionary<Reference, long> AnnotationGeometry = new();
        internal readonly HashSet<Reference> AnnotationGeometryComplete = new();
        internal readonly System.Collections.Generic.Dictionary<Reference, long> AnnotationDecoded = new();
        internal bool HasDocumentNavigation;
        internal long SnapshotStorage => snapshotStorage;

        internal SourceNavigationData(BlankPageParser owner, long origin)
        { owner.budget.Storage(1024, origin); this.owner = owner; storage = 1024; }
        internal void Reserve(long bytes, long origin, bool snapshot = false)
        {
            owner!.budget.Storage(bytes, origin); storage = checked(storage + bytes);
            if (snapshot) snapshotStorage = checked(snapshotStorage + bytes);
        }
        internal void AdoptSnapshot(long bytes)
        { storage = checked(storage + bytes); snapshotStorage = checked(snapshotStorage + bytes); }
        internal PdfNavigation DetachNavigation()
        {
            var result = Navigation; Navigation = null!;
            var released = snapshotStorage; snapshotStorage = 0; storage -= released;
            owner!.budget.ReleaseStorage(released);
            return result;
        }
        public void Dispose()
        {
            var parser = owner; if (parser is null) return;
            owner = null; Navigation = null!; OriginalPageLinks = []; OriginalPageResources = [];
            OriginalPageInertOptionalContent = []; AnnotationPages = [];
            var released = storage; storage = snapshotStorage = 0;
            parser.budget.ReleaseStorage(released);
        }
    }

    private sealed class SourceNavigationContext
    {
        internal readonly BlankPageParser Owner;
        internal readonly SourceNavigationData Data;
        internal readonly NavigationResourceLimits Limits;
        internal readonly long Origin;
        internal readonly bool Asynchronous;
        internal int Nodes;
        internal long AnnotationNodes, AnnotationTextBytes, AnnotationAppearanceBytes, AnnotationPoints;
        internal int AppearancePage = -1;
        internal long TextBytes;
        internal readonly List<SourceNavigationPage> Pages = new();
        internal readonly List<SourceNavigationName> Names = new();
        internal readonly SortedDictionary<string, SourceNavigationName> NameIndex;
        internal readonly System.Collections.Generic.Dictionary<(long, int), int> PageIndex = new();
        internal bool IsFlatTwoPageTree;
        internal bool IsFlatOnePageTree;

        internal SourceNavigationContext(BlankPageParser owner, SourceNavigationData data, long origin, bool asynchronous)
        {
            Owner = owner; Data = data; Origin = origin; Asynchronous = asynchronous;
            Limits = NavigationResourceLimits.From(owner.budget.Limits, owner.budget.ImportNavigationLimits);
            data.Reserve(2048, origin);
            NameIndex = new(new SourceNavigationStringComparer(this));
        }
        internal ValueTask<Value> Resolve(Value value) => Asynchronous
            ? Owner.PatternResolveAsync(value) : ValueTask.FromResult(Owner.PatternResolve(value));
        internal void Node()
        {
            Owner.budget.Work(1, Origin);
            if (Nodes >= Limits.MaxNavigationNodes) throw Owner.budget.Limit("MaxNavigationNodes", Origin);
            Nodes++;
        }
        internal void Depth(int depth)
        { if (depth > Limits.MaxNavigationDepth) throw Owner.budget.Limit("MaxNavigationDepth", Origin); }
        internal void Reserve(long bytes, bool snapshot = false) => Data.Reserve(bytes, Origin, snapshot);
        internal void Add<T>(List<T> list, T value, int maximum)
        {
            if (list.Count >= maximum) throw Owner.budget.Limit("MaxNavigationNodes", Origin);
            if (list.Count == list.Capacity)
            {
                int capacity = (int)Math.Min(maximum, Math.Max(4L, 2L * list.Capacity));
                Reserve(checked(64L + 16L * capacity));
                list.Capacity = capacity;
            }
            list.Add(value);
        }
        internal T[] Snapshot<T>(List<T> list)
        {
            Reserve(checked(128L + 16L * list.Count), true);
            var result = new T[list.Count];
            for (int i = 0; i < result.Length; i++) { Owner.budget.Work(1, Origin); result[i] = list[i]; }
            return result;
        }
        internal void Clear()
        { Pages.Clear(); Names.Clear(); NameIndex.Clear(); PageIndex.Clear(); }
    }

    private sealed class SourceNavigationStringComparer(SourceNavigationContext context) : IComparer<string>
    {
        public int Compare(string? left, string? right)
        {
            if (ReferenceEquals(left, right)) return 0;
            if (left is null) return -1; if (right is null) return 1;
            int count = Math.Min(left.Length, right.Length);
            for (int i = 0; i < count; i++)
            { context.Owner.budget.Work(1, context.Origin); int order = left[i].CompareTo(right[i]); if (order != 0) return order; }
            return left.Length.CompareTo(right.Length);
        }
    }

    private sealed record SourceNavigationPage(Reference Reference, Dictionary Dictionary, Dictionary? Resources);
    private sealed class SourceNavigationName(string name, byte[] bytes, Value raw)
    {
        internal string Name = name;
        internal byte[] Bytes = bytes;
        internal Value Raw = raw;
        internal PdfDestination? Destination;
        internal int State;
    }

    private SourceNavigationData ReadSourceNavigation(Dictionary catalog, long origin)
        => ReadSourceNavigationCore(catalog, origin, false).GetAwaiter().GetResult();
    private ValueTask<SourceNavigationData> ReadSourceNavigationAsync(Dictionary catalog, long origin)
        => ReadSourceNavigationCore(catalog, origin, true);

    private async ValueTask<SourceNavigationData> ReadSourceNavigationCore(Dictionary catalog, long origin, bool asynchronous)
    {
        SourceNavigationData? data = new(this, origin);
        SourceNavigationContext? context = null;
        try
        {
            context = new(this, data, origin, asynchronous);
            if (sanitizationActionsSelected)
            {
                await CaptureSanitizationOpenAction(context, catalog).ConfigureAwait(false);
                CaptureSanitizationCatalogAdditionalActions(catalog, origin);
            }
            else await SourceNavigationReject(context, catalog, "OpenAction", "AA").ConfigureAwait(false);
            if (await SourceNavigationOptional(context, catalog, "URI").ConfigureAwait(false) is { } uriValue)
            {
                if (uriValue is not Dictionary uri) throw NavigationMalformed(origin);
                if (await SourceNavigationOptional(context, uri, "Base").ConfigureAwait(false) is not null)
                    throw NavigationUnsupported(origin);
            }
            await SourceNavigationPages(context, catalog).ConfigureAwait(false);
            await SourceNavigationNames(context, catalog).ConfigureAwait(false);
            var ranges = await SourceNavigationLabels(context, catalog).ConfigureAwait(false);
            PdfBookmark[] bookmarks;
            try { bookmarks = await SourceNavigationBookmarks(context, catalog).ConfigureAwait(false); }
            catch (PdfException error) when (redactionOperation is IPdfSanitizationOperation
                && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-022")
            { throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin); }
            var links = await SourceNavigationLinks(context).ConfigureAwait(false);
            await ReadSourceAnnotations(context, links).ConfigureAwait(false);
            var destinations = new List<PdfNamedDestination>();
            foreach (var name in context.Names)
            {
                context.Node(); context.Reserve(128, true);
                context.Add(destinations, new PdfNamedDestination(name.Name, name.Destination!), context.Limits.MaxNavigationNodes);
            }
            var labels = SourceNavigationDisplayLabels(context, ranges);
            context.Reserve(512, true);
            data.Navigation = new PdfNavigation(labels, ranges, context.Snapshot(destinations), bookmarks, links);
            data.HasDocumentNavigation = destinations.Count != 0 || bookmarks.Length != 0 || ranges.Length != 0;
            budget.Check(origin);
            var result = data; data = null;
            return result;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-022" or "PDF-023" or "PDF-040" or "PDF-041" or "PDF-043" or "PDF-055" or "PDF-050") && error.Code is "MalformedInput" or "UnsupportedFeature")
        { throw new PdfException(error.Code, budget.OperationName, featureId: "PDF-022", sourceOffset: origin); }
        finally
        {
            context?.Clear(); context = null; catalog = null!;
            data?.Dispose(); data = null;
        }
    }

    private PdfException NavigationMalformed(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-022", sourceOffset: origin);
    private PdfException NavigationUnsupported(long origin)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-022", sourceOffset: origin);

    private async ValueTask<Value?> SourceNavigationOptional(SourceNavigationContext context, Dictionary dictionary, string key)
    {
        if (!TryGet(dictionary, key, out var raw)) return null;
        var value = await context.Resolve(raw).ConfigureAwait(false);
        return value is Null ? null : value;
    }

    private async ValueTask SourceNavigationReject(SourceNavigationContext context, Dictionary dictionary, params string[] keys)
    {
        foreach (string key in keys)
            if (await SourceNavigationOptional(context, dictionary, key).ConfigureAwait(false) is not null)
                throw NavigationUnsupported(context.Origin);
    }
}
