namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AuthoredStructurePage(Page page, int nextMcid, bool hasParentKey, object? stream = null)
    {
        internal readonly Page Page = page;
        internal object? Stream = stream;
        internal object? AppearanceOwner;
        internal PdfStructureAppearanceKind? AppearanceKind;
        internal byte[]? AppearanceStateName;
        internal bool GeneratedWidgetNormalAppearance;
        internal bool GeneratedWidgetAlternateAppearance;
        internal bool GeneratedLinkNormalAppearance;
        internal bool GeneratedMarkupNormalAppearance;
        internal AuthoredStructureMarkedItem? AppearanceItem;
        internal DrawingSurface Surface => Stream as DrawingSurface ?? Page;
        internal int NextMcid = nextMcid;
        internal bool HasParentKey = hasParentKey;
        internal AuthoredStructureNode? Active;
        internal int BoundaryOptionalDepth;
        internal AuthoredStructurePage? Next;
    }

    private sealed class AuthoredStructureMarkedItem(Page page, int mcid, object? stream = null,bool streamOwner=false) : AuthoredStructureItem
    {
        internal readonly Page Page = page;
        internal readonly int Mcid = mcid;
        internal object? Stream = stream;
        internal readonly bool StreamOwner=streamOwner;
        internal bool GeneratedWidgetNormalAppearance;
        internal bool GeneratedWidgetAlternateAppearance;
        internal bool GeneratedLinkNormalAppearance;
        internal bool GeneratedMarkupNormalAppearance;
    }

    private sealed record StructureMarkerPlan(AuthoredStructureState State,
        AuthoredStructurePage Scope, bool NewScope, AuthoredStructureNode? Element,
        AuthoredStructureMarkedItem? Item, int NextMcid, long Nodes, long ContentItems, long ParentTreeEntries);

    // NativeNextMcid is the funded native inverse-array length, not an unchecked
    // source maximum. Native key/slot ownership remains counted in other usage.
    // This only stages semantic bookkeeping; the caller must stage the actual
    // Begin/End command and its content quotas before publishing both together.
    private StructureMarkerPlan StageStructureMarker(PatternOperation operation,
        StructureResourceLimits limits, StructureOtherUsage other, Page page,
        PdfStructureElement? element, bool end, int nativeNextMcid, bool nativeHasParentKey, object? stream = null)
    {
        operation.Check();
        var state = authoredStructure;
        if (state is null)
            throw new InvalidOperationException("No authored structure element exists.");
        AuthoredStructurePage? scope = null;
        for (var candidate = state.FirstPage; candidate is not null; candidate = candidate.Next)
        { operation.Charge(1); if (ReferenceEquals(candidate.Page, page) && ReferenceEquals(candidate.Stream, stream)) { scope = candidate; break; } }
        var surface = stream as DrawingSurface ?? page;
        if (end)
        {
            if (scope?.Active is null)
                throw new InvalidOperationException("No structure sequence is open on this page.");
            if (surface.OptionalContentDepth != scope.BoundaryOptionalDepth)
                throw new InvalidOperationException("Structure and optional-content sequences must not cross.");
            operation.Reserve(128);
            return new(state, scope, false, null, null, scope.NextMcid, state.Nodes,
                state.ContentItems, state.ParentTreeEntries);
        }
        ArgumentNullException.ThrowIfNull(element);
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));
        if (node.Metadata.ResolvedRole=="Form")throw new InvalidOperationException("An authored Form element has only its widget object child.");
        if (scope?.Active is not null)
            throw new InvalidOperationException("Structural content items must not nest.");
        bool newScope = scope is null;
        if (scope is null)
        {
            if (nativeNextMcid < 0) throw new InvalidOperationException("Invalid native structure domain.");
            operation.Reserve(128); scope = new(page, nativeNextMcid, nativeHasParentKey, stream);
        }
        if (scope.NextMcid == int.MaxValue)
            throw ContentLimit("MaxStructureParentTreeEntries", operation.Name);
        long contentItems = checked(state.ContentItems + 1);
        long parentEntries = checked(state.ParentTreeEntries + 1 + (scope.HasParentKey ? 0 : 1));
        long nodes = checked(state.Nodes + (stream is null ? 3 : 4) + (scope.HasParentKey ? 0 : 1));
        RequireCapacity(limits.MaxStructureContentItems, checked(other.ContentItems + contentItems),
            "MaxStructureContentItems", operation.Name);
        RequireCapacity(limits.MaxStructureParentTreeEntries, checked(other.ParentTreeEntries + parentEntries),
            "MaxStructureParentTreeEntries", operation.Name);
        RequireCapacity(limits.MaxStructureNodes, checked(other.Nodes + nodes), "MaxStructureNodes", operation.Name);
        operation.Reserve(192);
        var item = new AuthoredStructureMarkedItem(page, scope.NextMcid, stream);
        operation.Check();
        return new(state, scope, newScope, node, item, scope.NextMcid + 1, nodes, contentItems, parentEntries);
    }

    private static void PublishStructureMarker(StructureMarkerPlan plan)
    {
        if (plan.Item is null)
        { plan.Scope.Active = null; return; }
        if (plan.NewScope)
        {
            if (plan.State.LastPage is null) plan.State.FirstPage = plan.Scope;
            else plan.State.LastPage.Next = plan.Scope;
            plan.State.LastPage = plan.Scope;
        }
        var element = plan.Element!;
        if (element.LastChild is null) element.FirstChild = plan.Item;
        else element.LastChild.Next = plan.Item;
        element.LastChild = plan.Item;
        plan.Scope.Active = element;
        plan.Scope.BoundaryOptionalDepth = plan.Scope.Surface.OptionalContentDepth;
        plan.Scope.NextMcid = plan.NextMcid; plan.Scope.HasParentKey = true;
        plan.State.Nodes = plan.Nodes; plan.State.ContentItems = plan.ContentItems;
        plan.State.ParentTreeEntries = plan.ParentTreeEntries;
        plan.State.Snapshot = null;
    }

    // Wire before an OC End append: closing an outer sequence while a structural
    // item is active would cross even if later operations restored the depth.
    private void RequireStructureOptionalEnd(DrawingSurface page, PatternOperation operation)
    {
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(scope.Surface, page) && scope.Active is not null
                && page.OptionalContentDepth <= scope.BoundaryOptionalDepth)
                throw new InvalidOperationException("Structure and optional-content sequences must not cross.");
        }
    }

    private void RequireStructureBalance(PatternOperation operation)
    {
        RequireStructureStreamPlacement(operation.Charge, operation.Name);
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (scope.Page.Index >= 0 && scope.Active is not null)
                throw new InvalidOperationException("Structure sequences must be balanced before saving.");
        }
    }
}
