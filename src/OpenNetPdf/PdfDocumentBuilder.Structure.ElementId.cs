namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets the caller-supplied identifier of one live authored structure element.</summary>
    public void SetStructureElementId(PdfStructureElement element, ReadOnlyMemory<byte> id,
        CancellationToken cancellationToken = default)
        => EditStructureElementId(element, id, false, cancellationToken);

    /// <summary>Clears the identifier of one live authored structure element.</summary>
    public void ClearStructureElementId(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementId(element, null, true, cancellationToken);

    private void EditStructureElementId(PdfStructureElement element, ReadOnlyMemory<byte>? id,
        bool clear, CancellationToken cancellationToken)
    {
        string name = clear ? nameof(ClearStructureElementId) : nameof(SetStructureElementId);
        using var operation = PatternOperation.Begin(this, name, cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        var state = authoredStructure ?? throw new ArgumentException(
            "The element is not live in this builder.", nameof(element));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));

        bool found = false;
        long elementCount = 0;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (elementCount++ >= state.Elements)
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
            if (ReferenceEquals(current, node)) found = true;
        }
        if (elementCount != state.Elements || !found)
            throw new ArgumentException("The element is not live in this builder.", nameof(element));

        byte[]? previousId = node.Metadata.ElementId;
        if (clear && previousId is null) { operation.Check(); operation.Commit(); return; }
        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        long previousNodes = previousId is null ? 0 : 1;
        long nextNodes = clear ? 0 : 1;
        if (previousNodes > node.Metadata.Nodes || previousNodes > state.Nodes
            || (previousId?.LongLength ?? 0) > node.Metadata.TextBytes
            || (previousId?.LongLength ?? 0) > state.TextBytes)
            throw new InvalidOperationException("The retained structure identifier accounting is inconsistent.");
        long nextMetadataNodes = checked(node.Metadata.Nodes - previousNodes + nextNodes);
        long nextStateNodes = checked(state.Nodes - previousNodes + nextNodes);
        long previousBytes = previousId?.LongLength ?? 0;
        long nextBytes = clear ? 0 : id!.Value.Length;
        long nextMetadataTextBytes = checked(node.Metadata.TextBytes - previousBytes + nextBytes);
        long nextStateTextBytes = checked(state.TextBytes - previousBytes + nextBytes);
        RequireCapacity(limits.MaxStructureNodes, nextStateNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextStateTextBytes, "MaxStructureTextBytes", operation.Name);

        byte[]? replacement = clear ? null : operation.Copy(id!.Value);
        if (previousId is { } prior && replacement is { } requested
            && EqualStructureId(operation, prior, requested))
        { operation.CommitRetained(0); return; }

        if (previousId is not null && StructureHeadersReference(operation, state, previousId))
            throw new InvalidOperationException("The element identifier is referenced by a retained table Headers value.");

        if (replacement is { } nextId)
        {
            long collisionScan = 0;
            for (var current = state.FirstElement; current is not null; current = current.NextElement)
            {
                operation.Charge(1);
                if (collisionScan++ >= state.Elements)
                    throw new InvalidOperationException("The owned structure element chain is inconsistent.");
                if (ReferenceEquals(current, node) || current.Metadata.ElementId is not { } existing) continue;
                if (EqualStructureId(operation, existing, nextId))
                    throw new ArgumentException("The structure identifier is already in use.", nameof(id));
            }
            if (collisionScan != state.Elements)
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
        }

        long previousStorage = previousId is null ? 0 : ImportArrayStorage(previousId.Length, sizeof(byte));
        long replacementStorage = replacement is null ? 0 : ImportArrayStorage(replacement.Length, sizeof(byte));
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure identifier storage is inconsistent.");
        var updated = node.Metadata with
        {
            ElementId = replacement,
            Nodes = nextMetadataNodes,
            TextBytes = nextMetadataTextBytes
        };
        operation.Check();
        operation.CommitRetained(replacementStorage);

        liveStorage -= previousStorage;
        node.Metadata = updated;
        state.Nodes = nextStateNodes;
        state.TextBytes = nextStateTextBytes;
        state.Snapshot = null;
    }

    private static bool StructureHeadersReference(PatternOperation operation,
        AuthoredStructureState state, byte[] id)
    {
        for (var node = state.FirstElement; node is not null; node = node.NextElement)
        {
            operation.Charge(1);
            if (node.Attributes is { } attributes)
                foreach (var entry in attributes.Entries)
                    if (StructureHeadersReference(operation, entry.AttributeObject, id)) return true;
        }
        if (state.ClassMap is { } classes)
            foreach (var definition in classes)
                foreach (var attributes in definition.AttributeObjects)
                    if (StructureHeadersReference(operation, attributes, id)) return true;
        return false;
    }

    private static bool StructureHeadersReference(PatternOperation operation,
        PdfStructureAttributeObjectInfo attributes, byte[] id)
    {
        if (attributes is not PdfStructureTableAttributesInfo { Headers: { } headers }) return false;
        foreach (var header in headers)
        {
            operation.Charge(1);
            if (header.Count != id.Length) continue;
            int index = 0;
            for (; index < header.Count; index++)
            {
                operation.Charge(1);
                if (header[index] != id[index]) break;
            }
            if (index == header.Count) return true;
        }
        return false;
    }

}
