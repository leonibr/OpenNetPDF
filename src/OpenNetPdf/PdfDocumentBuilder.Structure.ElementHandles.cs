namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private struct StructureSnapshotTraversalFrame
    {
        internal PdfStructureElementInfo Element;
        internal int NextChild;

        internal StructureSnapshotTraversalFrame(PdfStructureElementInfo element)
        { Element = element; NextChild = 0; }
    }

    /// <summary>Resolves an exact element in this builder's current structure snapshot to its live editing handle.</summary>
    /// <remarks>The snapshot and element must be the exact current objects returned by this builder. Any builder
    /// mutation invalidates the snapshot; call <see cref="GetStructure(CancellationToken)"/> again before resolving
    /// another element.</remarks>
    public PdfStructureElement GetStructureElementHandle(PdfStructure snapshot,
        PdfStructureElementInfo element, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetStructureElementHandle),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(element);

        var state = authoredStructure;
        if (state is null || !ReferenceEquals(state.Snapshot, snapshot))
            throw new ArgumentException("The structure snapshot is not current in this builder.", nameof(snapshot));

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        long admittedElements = state.Elements;
        if (admittedElements < 0 || admittedElements > Array.MaxLength)
            throw new InvalidOperationException("The owned structure element count is inconsistent.");
        if (admittedElements == 0)
            throw new ArgumentException("The element is not contained in the supplied structure snapshot.", nameof(element));

        int frameCountLimit = checked((int)Math.Min(admittedElements, limits.MaxStructureDepth));
        operation.Reserve(checked(256L + 128L + 32L * frameCountLimit));
        var frames = new StructureSnapshotTraversalFrame[frameCountLimit];
        long visitedElements = 0;
        bool found = false;

        for (int rootIndex = 0; rootIndex < snapshot.RootElements.Count && !found; rootIndex++)
        {
            operation.Charge(1);
            var root = snapshot.RootElements[rootIndex];
            visitedElements++;
            if (visitedElements > admittedElements)
                throw new InvalidOperationException("The owned structure snapshot exceeds its admitted element count.");
            if (ReferenceEquals(root, element)) { found = true; break; }

            int frameCount = 0;
            if (root.Children.Count != 0) frames[frameCount++] = new(root);
            while (frameCount != 0 && !found)
            {
                ref var frame = ref frames[frameCount - 1];
                PdfStructureElementInfo? childElement = null;
                while (frame.NextChild < frame.Element.Children.Count)
                {
                    operation.Charge(1);
                    var child = frame.Element.Children[frame.NextChild++];
                    if (child is PdfStructureElementInfo candidate)
                    {
                        childElement = candidate;
                        break;
                    }
                }

                if (childElement is null)
                {
                    frameCount--;
                    continue;
                }

                visitedElements++;
                if (visitedElements > admittedElements)
                    throw new InvalidOperationException("The owned structure snapshot exceeds its admitted element count.");
                if (ReferenceEquals(childElement, element)) { found = true; break; }
                if (childElement.Children.Count != 0)
                {
                    if (frameCount >= frames.Length)
                        throw new InvalidOperationException("The owned structure snapshot exceeds its admitted depth.");
                    frames[frameCount++] = new(childElement);
                }
            }
        }

        if (!found)
            throw new ArgumentException("The element is not contained in the supplied structure snapshot.", nameof(element));

        int requestedIndex = element.Index;
        if ((uint)requestedIndex >= (uint)admittedElements)
            throw new InvalidOperationException("The owned structure snapshot index is inconsistent.");

        AuthoredStructureNode? node = state.FirstElement;
        for (int index = 0; index < requestedIndex; index++)
        {
            operation.Charge(1);
            node = node?.NextElement;
        }
        if (node is null || !ReferenceEquals(node.State, state))
            throw new InvalidOperationException("The owned structure element chain is inconsistent.");

        operation.Check();
        return new PdfStructureElement(this, node);
    }
}
