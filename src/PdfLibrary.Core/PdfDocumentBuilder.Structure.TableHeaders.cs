namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces caller-supplied header IDs on one live authored TD element.</summary>
    public void SetStructureElementTableHeaders(PdfStructureElement element,
        IReadOnlyList<ReadOnlyMemory<byte>> headers, CancellationToken cancellationToken = default)
        => EditStructureElementTableHeaders(element, headers, false, cancellationToken);

    /// <summary>Clears caller-supplied header IDs on one live authored TD element.</summary>
    public void ClearStructureElementTableHeaders(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementTableHeaders(element, null, true, cancellationToken);

    private void EditStructureElementTableHeaders(PdfStructureElement element,
        IReadOnlyList<ReadOnlyMemory<byte>>? headers, bool clear, CancellationToken cancellationToken)
    {
        string name = clear ? nameof(ClearStructureElementTableHeaders) : nameof(SetStructureElementTableHeaders);
        using var operation = PatternOperation.Begin(this, name, cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        if (!clear) ArgumentNullException.ThrowIfNull(headers);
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
        if (node.Metadata.ResolvedRole != "TD")
            throw new InvalidOperationException("Table header references can be edited only on a TD element.");

        var attachments = node.Attributes;
        var table = FindDirectTableAttributes(operation, attachments);
        var previousHeaders = table?.Headers;
        if (clear && previousHeaders is null)
        {
            operation.Check(); operation.Commit(); return;
        }
        if (!clear && headers!.Count == 0)
            throw new ArgumentException("At least one table header ID is required.", nameof(headers));

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        int previousCount = previousHeaders?.Count ?? 0;
        int nextCount = clear ? 0 : headers!.Count;
        long previousHeaderNodes = checked(2L * previousCount);
        long nextHeaderNodes = checked(2L * nextCount);
        int previousProperties = TableAttributePropertyCount(table);
        long previousTableNodes = TableAttributeNodeCount(previousProperties);
        int nextProperties = checked(previousProperties + (clear ? -1 : previousHeaders is null ? 1 : 0));
        long nextTableNodes = TableAttributeNodeCount(nextProperties);
        if (previousHeaders is not null && previousProperties == 0)
            throw new InvalidOperationException("The retained Table header attribute is missing from its property count.");
        if (previousHeaderNodes + previousTableNodes > node.Metadata.Nodes
            || previousHeaderNodes + previousTableNodes > state.Nodes)
            throw new InvalidOperationException("The retained table header accounting is inconsistent.");
        long nextMetadataNodes = checked(node.Metadata.Nodes - previousHeaderNodes - previousTableNodes
            + nextHeaderNodes + nextTableNodes);
        long nextNodes = checked(state.Nodes - previousHeaderNodes - previousTableNodes
            + nextHeaderNodes + nextTableNodes);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);

        long previousTextBytes = 0;
        if (previousHeaders is not null)
            foreach (var previousHeader in previousHeaders)
            {
                operation.Charge(1);
                previousTextBytes = checked(previousTextBytes + previousHeader.Count);
            }
        if (previousTextBytes > node.Metadata.TextBytes || previousTextBytes > state.TextBytes)
            throw new InvalidOperationException("The retained table header text accounting is inconsistent.");

        long nextTextBytes = 0;
        IReadOnlyList<byte>[]? ownedHeaders = null;
        long nextHeaderStorage = 0;
        if (!clear)
        {
            for (int i = 0; i < nextCount; i++)
            {
                operation.Charge(1);
                var requested = headers![i];
                bool resolved = false;
                long candidateCount = 0;
                for (var candidate = state.FirstElement; candidate is not null; candidate = candidate.NextElement)
                {
                    operation.Charge(1);
                    if (candidateCount++ >= state.Elements)
                        throw new InvalidOperationException("The owned structure element chain is inconsistent.");
                    if (candidate.Metadata.ResolvedRole == "TH" && candidate.Metadata.ElementId is { } id
                        && EqualStructureId(operation, id, requested.Span))
                    { resolved = true; break; }
                }
                if (!resolved)
                    throw new ArgumentException("Each table header ID must identify a live authored TH element.", nameof(headers));
                for (int earlier = 0; earlier < i; earlier++)
                {
                    operation.Charge(1);
                    var prior = headers![earlier].Span;
                    if (prior.Length != requested.Length) continue;
                    int byteIndex = 0;
                    for (; byteIndex < prior.Length; byteIndex++)
                    {
                        operation.Charge(1);
                        if (prior[byteIndex] != requested.Span[byteIndex]) break;
                    }
                    if (byteIndex == prior.Length)
                        throw new ArgumentException("A table header ID cannot be repeated.", nameof(headers));
                }
                nextTextBytes = checked(nextTextBytes + requested.Length);
            }
            nextHeaderStorage = checked(128L + 16L * nextCount);
        }

        long nextMetadataTextBytes = checked(node.Metadata.TextBytes - previousTextBytes + nextTextBytes);
        long nextStateTextBytes = checked(state.TextBytes - previousTextBytes + nextTextBytes);
        RequireCapacity(limits.MaxStructureTextBytes, nextStateTextBytes, "MaxStructureTextBytes", operation.Name);

        if (!clear)
        {
            operation.Reserve(checked(128L + 16L * nextCount));
            ownedHeaders = new IReadOnlyList<byte>[nextCount];
            long copiedTextBytes = 0;
            for (int i = 0; i < nextCount; i++)
            {
                operation.Charge(1);
                byte[] copy = operation.Copy(headers![i]);
                bool resolved = false;
                long candidateCount = 0;
                for (var candidate = state.FirstElement; candidate is not null; candidate = candidate.NextElement)
                {
                    operation.Charge(1);
                    if (candidateCount++ >= state.Elements)
                        throw new InvalidOperationException("The owned structure element chain is inconsistent.");
                    if (candidate.Metadata.ResolvedRole == "TH" && candidate.Metadata.ElementId is { } id
                        && EqualStructureId(operation, id, copy))
                    { resolved = true; break; }
                }
                if (!resolved)
                    throw new ArgumentException("Each table header ID must identify a live authored TH element.", nameof(headers));
                for (int earlier = 0; earlier < i; earlier++)
                {
                    operation.Charge(1);
                    if (EqualStructureId(operation, (byte[])ownedHeaders[earlier], copy))
                        throw new ArgumentException("A table header ID cannot be repeated.", nameof(headers));
                }
                copiedTextBytes = checked(copiedTextBytes + copy.Length);
                nextHeaderStorage = checked(nextHeaderStorage + ImportArrayStorage(copy.Length, sizeof(byte)));
                ownedHeaders[i] = copy;
            }
            if (copiedTextBytes != nextTextBytes)
                throw new ArgumentException("The table header list changed while it was being copied.", nameof(headers));
        }

        PdfStructureAttributeAttachmentsInfo? updatedAttachments;
        var updatedTable = clear
            ? new PdfStructureTableAttributesInfo(table?.Index, table?.RowSpan, table?.ColSpan,
                null, table?.Scope, table?.Summary)
            : new PdfStructureTableAttributesInfo(table?.Index, table?.RowSpan, table?.ColSpan,
                ownedHeaders, table?.Scope, table?.Summary);
        if (clear && nextProperties == 0)
            updatedAttachments = RemoveDirectTableAttributes(operation, attachments, table, true);
        else
            updatedAttachments = ReplaceDirectTableAttributes(operation, attachments, updatedTable);

        long previousHeaderStorage = previousHeaders is null ? 0 : checked(128L + 16L * previousCount);
        if (previousHeaders is not null)
            foreach (var previousHeader in previousHeaders)
                previousHeaderStorage = checked(previousHeaderStorage + ImportArrayStorage(previousHeader.Count, sizeof(byte)));
        long previousBlockStorage = table is null ? 0 : 1024;
        long retainedBlockStorage = nextProperties == 0 ? 0 : previousBlockStorage == 0 ? 1024 : previousBlockStorage;
        if (checked(previousHeaderStorage + previousBlockStorage) > liveStorage)
            throw new InvalidOperationException("The retained table header storage is inconsistent.");
        long retainedStorage = checked(nextHeaderStorage + (previousBlockStorage == 0 ? retainedBlockStorage : 0));
        if (previousBlockStorage == 0 && retainedBlockStorage != 0) operation.Reserve(retainedBlockStorage);
        var updated = node.Metadata with { Nodes = nextMetadataNodes, TextBytes = nextMetadataTextBytes };

        operation.Check();
        operation.CommitRetained(retainedStorage);
        liveStorage -= previousHeaderStorage;
        if (previousBlockStorage != 0 && retainedBlockStorage == 0) liveStorage -= previousBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.TextBytes = nextStateTextBytes;
        state.Snapshot = null;
    }
}
