namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces the caller-supplied table summary on one live authored Table element.</summary>
    public void SetStructureElementTableSummary(PdfStructureElement element, string summary,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureElementTableSummary),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(summary);
        var (state, node) = RequireAuthoredTableElement(operation, element);
        var limits = StructureResourceLimits.From(options);
        limits.Validate();

        var previous = node.Metadata;
        var attachments = node.Attributes;
        var table = FindDirectTableAttributes(operation, attachments);
        if (!string.Equals(previous.TableSummary, table?.Summary, StringComparison.Ordinal))
            throw new InvalidOperationException("The retained table summary metadata is inconsistent.");

        long previousBytes = StructureElementTableSummaryTextBytes(operation, previous.TableSummary);
        long nextBytes = StructureElementTableSummaryTextBytes(operation, summary);
        int previousTextNodes = previous.TableSummary is null ? 0 : 1;
        int previousTableProperties = TableAttributePropertyCount(table);
        long previousTableNodes = TableAttributeNodeCount(previousTableProperties);
        int nextTableProperties = checked(previousTableProperties + (previous.TableSummary is null ? 1 : 0));
        long nextTableNodes = TableAttributeNodeCount(nextTableProperties);
        int nextTextNodes = 1;

        if (previousBytes > previous.TextBytes || previousTextNodes > previous.Nodes
            || previousBytes > state.TextBytes || previousTextNodes + previousTableNodes > previous.Nodes
            || previousTextNodes + previousTableNodes > state.Nodes)
            throw new InvalidOperationException("The retained table summary accounting is inconsistent.");

        long nextMetadataNodes = checked(previous.Nodes - previousTextNodes - previousTableNodes
            + nextTextNodes + nextTableNodes);
        long nextNodes = checked(state.Nodes - previousTextNodes - previousTableNodes
            + nextTextNodes + nextTableNodes);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousBytes + nextBytes);
        long nextTextBytes = checked(state.TextBytes - previousBytes + nextBytes);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        operation.Reserve(160);
        var updatedTable = new PdfStructureTableAttributesInfo(table?.Index, table?.RowSpan, table?.ColSpan,
            CopyTableHeaders(operation, table?.Headers), table?.Scope, summary);
        var updatedAttachments = ReplaceDirectTableAttributes(operation, attachments, updatedTable);
        long oldTextStorage = previous.TableSummary is null ? 0 : checked(64L + 2L * previous.TableSummary.Length);
        long newTextStorage = checked(64L + 2L * summary.Length);
        long oldBlockStorage = attachments is null ? 0 : 1024;
        long newBlockStorage = updatedAttachments is null ? 0 : 1024;
        long retainedStorage = checked(newTextStorage + (oldBlockStorage == 0 ? newBlockStorage : 0));
        if (checked(oldTextStorage + oldBlockStorage) > liveStorage)
            throw new InvalidOperationException("The retained table summary storage is inconsistent.");

        operation.Reserve(retainedStorage);
        var updated = previous with
        {
            TableSummary = summary,
            Nodes = nextMetadataNodes,
            TextBytes = nextMetadataTextBytes
        };
        operation.Check();
        operation.CommitRetained(retainedStorage);

        liveStorage -= oldTextStorage;
        if (oldBlockStorage != 0 && newBlockStorage == 0) liveStorage -= oldBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    /// <summary>Clears the caller-supplied table summary on one live authored Table element.</summary>
    public void ClearStructureElementTableSummary(PdfStructureElement element,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ClearStructureElementTableSummary),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        var (state, node) = RequireAuthoredTableElement(operation, element);
        var previous = node.Metadata;
        var attachments = node.Attributes;
        var table = FindDirectTableAttributes(operation, attachments);
        if (!string.Equals(previous.TableSummary, table?.Summary, StringComparison.Ordinal))
            throw new InvalidOperationException("The retained table summary metadata is inconsistent.");
        if (previous.TableSummary is null)
        {
            operation.Check();
            return;
        }

        long previousBytes = StructureElementTableSummaryTextBytes(operation, previous.TableSummary);
        int previousProperties = TableAttributePropertyCount(table);
        long previousTableNodes = TableAttributeNodeCount(previousProperties);
        if (previousProperties <= 0 || previous.Nodes < previousTableNodes + 1
            || state.Nodes < previousTableNodes + 1 || previousBytes > previous.TextBytes
            || previousBytes > state.TextBytes)
            throw new InvalidOperationException("The retained table summary accounting is inconsistent.");

        int nextProperties = previousProperties - 1;
        long nextTableNodes = TableAttributeNodeCount(nextProperties);
        long nextNodes = checked(state.Nodes - previousTableNodes - 1 + nextTableNodes);
        long nextMetadataNodes = checked(previous.Nodes - previousTableNodes - 1 + nextTableNodes);
        long nextTextBytes = checked(state.TextBytes - previousBytes);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousBytes);
        long previousTextStorage = checked(64L + 2L * previous.TableSummary.Length);
        long previousBlockStorage = attachments is null ? 0 : 1024;
        long retainedBlockStorage = nextProperties == 0 && attachments?.Entries.Count == 1 ? 0 : previousBlockStorage;
        if (checked(previousTextStorage + previousBlockStorage) > liveStorage)
            throw new InvalidOperationException("The retained table summary storage is inconsistent.");

        PdfStructureAttributeAttachmentsInfo? updatedAttachments;
        if (nextProperties == 0)
            updatedAttachments = RemoveDirectTableAttributes(operation, attachments, table, true);
        else
        {
            operation.Reserve(160);
            var updatedTable = new PdfStructureTableAttributesInfo(table!.Index, table.RowSpan, table.ColSpan,
                CopyTableHeaders(operation, table.Headers), table.Scope, null);
            updatedAttachments = ReplaceDirectTableAttributes(operation, attachments, updatedTable);
        }
        var updated = previous with { TableSummary = null, Nodes = nextMetadataNodes, TextBytes = nextMetadataTextBytes };
        operation.Check();
        operation.CommitRetained(0);

        liveStorage -= previousTextStorage;
        liveStorage -= previousBlockStorage - retainedBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    private (AuthoredStructureState State, AuthoredStructureNode Node) RequireAuthoredTableElement(
        PatternOperation operation, PdfStructureElement element)
    {
        var state = authoredStructure ?? throw new ArgumentException(
            "The element is not a live element of this builder.", nameof(element));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));
        bool found = false;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (ReferenceEquals(current, node)) { found = true; break; }
        }
        if (!found)
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));
        if (node.Metadata.ResolvedRole != "Table")
            throw new InvalidOperationException("Table summaries can be edited only on a Table element.");
        return (state, node);
    }

    private static int TableAttributePropertyCount(PdfStructureTableAttributesInfo? table) => table is null ? 0
        : (table.RowSpan is null ? 0 : 1) + (table.ColSpan is null ? 0 : 1)
            + (table.Headers is null ? 0 : 1) + (table.Scope is null ? 0 : 1) + (table.Summary is null ? 0 : 1);

    private static long TableAttributeNodeCount(int properties) => properties == 0 ? 0
        : checked(9L + 2L * (properties - 1));

    private static PdfStructureTableAttributesInfo? FindDirectTableAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? attachments)
    {
        PdfStructureTableAttributesInfo? result = null;
        if (attachments is null) return null;
        foreach (var entry in attachments.Entries)
        {
            operation.Charge(1);
            if (entry.AttributeObject is not PdfStructureTableAttributesInfo table) continue;
            if (result is not null)
                throw new InvalidOperationException("The authored element has duplicate direct Table attributes.");
            result = table;
        }
        return result;
    }

    private static IReadOnlyList<byte>[]? CopyTableHeaders(PatternOperation operation,
        IReadOnlyList<IReadOnlyList<byte>>? source)
    {
        if (source is null) return null;
        operation.Reserve(checked(96L + 16L * source.Count));
        var result = new IReadOnlyList<byte>[source.Count];
        for (int i = 0; i < result.Length; i++)
        {
            operation.Charge(1);
            result[i] = source[i];
        }
        return result;
    }

    private static PdfStructureAttributeAttachmentsInfo ReplaceDirectTableAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? source,
        PdfStructureTableAttributesInfo replacement)
    {
        int count = source?.Entries.Count ?? 0, tableIndex = -1;
        if (source is not null)
        {
            for (int i = 0; i < count; i++)
            {
                operation.Charge(1);
                if (source.Entries[i].AttributeObject is PdfStructureTableAttributesInfo)
                {
                    if (tableIndex >= 0) throw new InvalidOperationException("The authored element has duplicate direct Table attributes.");
                    tableIndex = i;
                }
            }
        }
        int length = tableIndex >= 0 ? count : checked(count + 1);
        operation.Reserve(checked(128L + 32L * length));
        var entries = new PdfStructureAttributeBindingInfo[length];
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            var old = source!.Entries[i];
            entries[i] = i == tableIndex ? new(replacement, old.Revision) : old;
        }
        if (tableIndex < 0) entries[^1] = new(replacement, null);
        return new(source?.IsArray ?? false, entries);
    }

    private static PdfStructureAttributeAttachmentsInfo? RemoveDirectTableAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? source,
        PdfStructureTableAttributesInfo? table, bool removeTable)
    {
        if (source is null || table is null || !removeTable) return source;
        int count = source.Entries.Count, tableIndex = -1;
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            if (!ReferenceEquals(source.Entries[i].AttributeObject, table)) continue;
            if (tableIndex >= 0) throw new InvalidOperationException("The authored element has duplicate direct Table attributes.");
            tableIndex = i;
        }
        if (tableIndex < 0) throw new InvalidOperationException("The retained Table attribute binding is missing.");
        if (count == 1) return null;
        operation.Reserve(checked(128L + 32L * (count - 1)));
        var entries = new PdfStructureAttributeBindingInfo[count - 1];
        for (int old = 0, next = 0; old < count; old++)
        {
            operation.Charge(1);
            if (old == tableIndex) continue;
            entries[next++] = source.Entries[old];
        }
        return new(source.IsArray, entries);
    }

    private static long StructureElementTableSummaryTextBytes(PatternOperation operation, string? value)
    {
        if (value is null) return 0;
        long bytes = 0;
        for (int i = 0; i < value.Length; i++)
        {
            operation.Charge(1);
            int scalar = value[i];
            if (char.IsHighSurrogate(value[i]))
            {
                operation.Charge(1);
                if (++i >= value.Length || !char.IsLowSurrogate(value[i]))
                    throw new ArgumentException("The table summary contains an invalid Unicode scalar.", "summary");
                scalar = 65536;
            }
            else if (char.IsLowSurrogate(value[i]))
                throw new ArgumentException("The table summary contains an invalid Unicode scalar.", "summary");
            bytes = checked(bytes + (scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4));
        }
        return bytes;
    }
}
