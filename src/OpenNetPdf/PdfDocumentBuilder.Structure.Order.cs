namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct AuthoredStructureDepthChange(AuthoredStructureNode Node, int Depth);

    /// <summary>Moves one live structure element immediately before a direct sibling.</summary>
    public void MoveStructureElementBefore(PdfStructureElement element,
        PdfStructureElement beforeElement, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(MoveStructureElementBefore),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(beforeElement);
        var state = authoredStructure ?? throw new ArgumentException(
            "The elements are not live elements of this builder.", nameof(element));

        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));
        if (!ReferenceEquals(beforeElement.Owner, this)
            || beforeElement.Identity is not AuthoredStructureNode beforeNode
            || !ReferenceEquals(beforeNode.State, state))
            throw new ArgumentException("The target is not a live element of this builder.", nameof(beforeElement));

        bool foundElement = false, foundTarget = false;
        long elementsVisited = 0;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (elementsVisited >= state.Elements)
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
            elementsVisited++;
            if (ReferenceEquals(current, node)) foundElement = true;
            if (ReferenceEquals(current, beforeNode)) foundTarget = true;
        }
        if (elementsVisited != state.Elements)
            throw new InvalidOperationException("The owned structure element chain is inconsistent.");
        if (!foundElement)
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));
        if (!foundTarget)
            throw new ArgumentException("The target is not a live element of this builder.", nameof(beforeElement));
        if (!ReferenceEquals(node.Parent, beforeNode.Parent))
            throw new ArgumentException("The elements must have the same direct parent.", nameof(beforeElement));

        var parent = node.Parent;
        AuthoredStructureItem? first = parent is null ? state.FirstRoot : parent.FirstChild;
        AuthoredStructureItem? last = parent is null ? state.LastRoot : parent.LastChild;
        AuthoredStructureItem? previous = null;
        AuthoredStructureItem? nodePrevious = null, targetPrevious = null;
        bool sawNode = false, sawTarget = false;
        long itemsVisited = 0;
        for (var current = first; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (itemsVisited >= state.Nodes)
                throw new InvalidOperationException("The owned structure sibling order is inconsistent.");
            itemsVisited++;
            if (ReferenceEquals(current, node)) { nodePrevious = previous; sawNode = true; }
            if (ReferenceEquals(current, beforeNode)) { targetPrevious = previous; sawTarget = true; }
            previous = current;
        }
        if (!sawNode || !sawTarget || !ReferenceEquals(previous, last))
            throw new InvalidOperationException("The owned structure sibling order is inconsistent.");

        // The same element and an already adjacent element are valid no-ops.
        operation.Check();
        if (ReferenceEquals(node, beforeNode) || ReferenceEquals(node.Next, beforeNode))
        {
            operation.Commit();
            return;
        }

        operation.Check();
        operation.Commit();

        if (nodePrevious is null) first = node.Next;
        else nodePrevious.Next = node.Next;
        if (ReferenceEquals(last, node)) last = nodePrevious;

        if (targetPrevious is null) first = node;
        else targetPrevious.Next = node;
        node.Next = beforeNode;

        if (parent is null)
        {
            state.FirstRoot = first;
            state.LastRoot = last;
        }
        else
        {
            parent.FirstChild = first;
            parent.LastChild = last;
        }
        state.Snapshot = null;
    }

    /// <summary>Moves one live authored structure element under a new parent or to the root sequence.</summary>
    public void MoveStructureElementToParent(PdfStructureElement element,
        PdfStructureElement? newParent, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(MoveStructureElementToParent),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        var state = authoredStructure ?? throw new ArgumentException(
            "The element is not live in this builder.", nameof(element));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));

        AuthoredStructureNode? parentNode = null;
        if (newParent is not null)
        {
            if (!ReferenceEquals(newParent.Owner, this) || newParent.Identity is not AuthoredStructureNode candidate
                || !ReferenceEquals(candidate.State, state))
                throw new ArgumentException("The new parent is not live in this builder.", nameof(newParent));
            parentNode = candidate;
        }

        bool foundNode = false, foundParent = parentNode is null;
        long identityCount = 0;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (identityCount++ >= state.Elements)
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
            if (ReferenceEquals(current, node)) foundNode = true;
            if (ReferenceEquals(current, parentNode)) foundParent = true;
        }
        if (identityCount != state.Elements || !foundNode)
            throw new ArgumentException("The element is not live in this builder.", nameof(element));
        if (!foundParent)
            throw new ArgumentException("The new parent is not live in this builder.", nameof(newParent));
        if (ReferenceEquals(node.Parent, parentNode))
        {
            operation.Check(); operation.Commit(); return;
        }
        if (parentNode?.Metadata.ResolvedRole == "Form")
            throw new InvalidOperationException("An authored Form element cannot contain structure children.");
        if (parentNode is null && node.Metadata.Language is null)
            throw new InvalidOperationException("A structure root requires an explicit language.");

        long ancestryCount = 0;
        for (var ancestor = parentNode; ancestor is not null; ancestor = ancestor.Parent)
        {
            operation.Charge(1);
            if (ancestryCount++ >= state.Elements)
                throw new InvalidOperationException("The owned structure parent chain is inconsistent.");
            if (ReferenceEquals(ancestor, node))
                throw new ArgumentException("An element cannot be moved beneath itself or one of its descendants.", nameof(newParent));
        }

        var oldParent = node.Parent;
        AuthoredStructureItem? oldFirst = oldParent is null ? state.FirstRoot : oldParent.FirstChild;
        AuthoredStructureItem? oldLast = oldParent is null ? state.LastRoot : oldParent.LastChild;
        AuthoredStructureItem? oldPrevious = null;
        AuthoredStructureItem? previous = null;
        bool foundInOldSequence = false;
        long oldCount = 0;
        for (var current = oldFirst; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (oldCount++ >= state.Nodes)
                throw new InvalidOperationException("The owned structure sibling sequence is inconsistent.");
            if (current is AuthoredStructureNode sibling && !ReferenceEquals(sibling.Parent, oldParent))
                throw new InvalidOperationException("The owned structure sibling parent is inconsistent.");
            if (ReferenceEquals(current, node)) { oldPrevious = previous; foundInOldSequence = true; }
            previous = current;
        }
        if (!foundInOldSequence || !ReferenceEquals(previous, oldLast))
            throw new InvalidOperationException("The owned structure sibling sequence is inconsistent.");

        AuthoredStructureItem? newFirst = parentNode is null ? state.FirstRoot : parentNode.FirstChild;
        AuthoredStructureItem? newLast = parentNode is null ? state.LastRoot : parentNode.LastChild;
        previous = null;
        long newCount = 0;
        for (var current = newFirst; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (newCount++ >= state.Nodes)
                throw new InvalidOperationException("The destination structure sibling sequence is inconsistent.");
            if (current is AuthoredStructureNode sibling && !ReferenceEquals(sibling.Parent, parentNode))
                throw new InvalidOperationException("The destination structure sibling parent is inconsistent.");
            if (ReferenceEquals(current, node))
                throw new InvalidOperationException("The element is already linked in its destination structure sequence.");
            previous = current;
        }
        if (!ReferenceEquals(previous, newLast))
            throw new InvalidOperationException("The destination structure sibling sequence is inconsistent.");

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        int depthDelta = checked((parentNode?.Depth ?? 0) + 1 - node.Depth);
        long subtreeCount = 0;
        VisitAuthoredStructureSubtree(node, current =>
        {
            if (subtreeCount++ >= state.Elements)
                throw new InvalidOperationException("The authored structure subtree is inconsistent.");
            if (current.Depth < node.Depth)
                throw new InvalidOperationException("The authored structure depth is inconsistent.");
            int nextDepth = checked(current.Depth + depthDelta);
            if (nextDepth < 1)
                throw new InvalidOperationException("The authored structure depth is inconsistent.");
            RequireCapacity(limits.MaxStructureDepth, nextDepth, "MaxStructureDepth", operation.Name);
        }, operation);

        long depthScratchStorage = checked(128L + 24L * subtreeCount);
        operation.Reserve(depthScratchStorage);
        var depthChanges = new AuthoredStructureDepthChange[checked((int)subtreeCount)];
        int depthIndex = 0;
        VisitAuthoredStructureSubtree(node, current =>
        {
            operation.Charge(1);
            depthChanges[depthIndex++] = new(current, checked(current.Depth + depthDelta));
        }, operation);
        if (depthIndex != depthChanges.Length)
            throw new InvalidOperationException("The authored structure subtree changed during preflight.");

        var attributeContext = new StructureImportContext(limits, operation.Reserve, operation.Charge,
            operation.Check, operation.Name);
        var revisions = StageStructureAttributeRevisions(attributeContext, state, current =>
        {
            for (var ancestor = current; ancestor is not null; ancestor = ancestor.Parent)
            {
                operation.Charge(1);
                if (ReferenceEquals(ancestor, node)) return true;
            }
            return ReferenceEquals(current, oldParent) || ReferenceEquals(current, parentNode);
        }, state.Nodes);

        operation.Check();
        operation.Commit();

        if (oldPrevious is null) oldFirst = node.Next;
        else oldPrevious.Next = node.Next;
        if (ReferenceEquals(oldLast, node)) oldLast = oldPrevious;
        node.Next = null;
        if (oldParent is null) { state.FirstRoot = oldFirst; state.LastRoot = oldLast; }
        else { oldParent.FirstChild = oldFirst; oldParent.LastChild = oldLast; }

        if (newLast is null) newFirst = node;
        else newLast.Next = node;
        newLast = node;
        node.Parent = parentNode;
        if (parentNode is null) { state.FirstRoot = newFirst; state.LastRoot = newLast; }
        else { parentNode.FirstChild = newFirst; parentNode.LastChild = newLast; }
        foreach (var change in depthChanges) change.Node.Depth = change.Depth;
        operation.Release(depthScratchStorage);
        revisions?.Apply();
        InvalidateStructureAuthoringClaim();
    }

    private static void VisitAuthoredStructureSubtree(AuthoredStructureNode root,
        Action<AuthoredStructureNode> visit, PatternOperation operation)
    {
        var current = root;
        while (true)
        {
            operation.Charge(1);
            visit(current);
            var child = NextStructureNode(current.FirstChild, operation);
            if (child is not null)
            {
                if (!ReferenceEquals(child.Parent, current) || child.Depth != checked(current.Depth + 1))
                    throw new InvalidOperationException("The authored structure child link is inconsistent.");
                current = child;
                continue;
            }

            while (!ReferenceEquals(current, root))
            {
                var sibling = NextStructureNode(current.Next, operation);
                if (sibling is not null)
                {
                    if (!ReferenceEquals(sibling.Parent, current.Parent)
                        || sibling.Depth != checked((current.Parent?.Depth ?? 0) + 1))
                        throw new InvalidOperationException("The authored structure sibling link is inconsistent.");
                    current = sibling;
                    break;
                }
                current = current.Parent
                    ?? throw new InvalidOperationException("The authored structure parent link is inconsistent.");
            }
            if (ReferenceEquals(current, root)) return;
        }
    }

    private static AuthoredStructureNode? NextStructureNode(AuthoredStructureItem? item,
        PatternOperation operation)
    {
        for (var current = item; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (current is AuthoredStructureNode node) return node;
        }
        return null;
    }
}
