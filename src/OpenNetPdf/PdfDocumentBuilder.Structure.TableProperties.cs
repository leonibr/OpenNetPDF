namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets the caller-supplied scope of one live authored TH element.</summary>
    public void SetStructureElementTableScope(PdfStructureElement element,
        PdfStructureAttributeTableScope scope, CancellationToken cancellationToken = default)
    {
        if (scope is not (PdfStructureAttributeTableScope.Row or PdfStructureAttributeTableScope.Column
            or PdfStructureAttributeTableScope.Both))
            throw new ArgumentOutOfRangeException(nameof(scope));
        EditStructureElementTableProperties(element, scope, null, null, true, false, cancellationToken);
    }

    /// <summary>Clears the caller-supplied scope of one live authored TH element.</summary>
    public void ClearStructureElementTableScope(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementTableProperties(element, null, null, null, true, true, cancellationToken);

    /// <summary>Replaces caller-supplied row and column spans on one live authored TH or TD element.</summary>
    public void SetStructureElementTableCellSpans(PdfStructureElement element, long? rowSpan,
        long? columnSpan, CancellationToken cancellationToken = default)
    {
        if (rowSpan is null && columnSpan is null)
            throw new ArgumentException("At least one table cell span must be supplied.");
        if (rowSpan is <= 0) throw new ArgumentOutOfRangeException(nameof(rowSpan));
        if (columnSpan is <= 0) throw new ArgumentOutOfRangeException(nameof(columnSpan));
        EditStructureElementTableProperties(element, null, rowSpan, columnSpan, false, false, cancellationToken);
    }

    /// <summary>Clears caller-supplied row and column spans on one live authored TH or TD element.</summary>
    public void ClearStructureElementTableCellSpans(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementTableProperties(element, null, null, null, false, true, cancellationToken);

    private void EditStructureElementTableProperties(PdfStructureElement element,
        PdfStructureAttributeTableScope? scope, long? rowSpan, long? columnSpan,
        bool editScope, bool clear, CancellationToken cancellationToken)
    {
        string name = editScope
            ? clear ? nameof(ClearStructureElementTableScope) : nameof(SetStructureElementTableScope)
            : clear ? nameof(ClearStructureElementTableCellSpans) : nameof(SetStructureElementTableCellSpans);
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
        if (editScope ? node.Metadata.ResolvedRole != "TH" : node.Metadata.ResolvedRole is not ("TH" or "TD"))
            throw new InvalidOperationException(editScope
                ? "Table scope can be edited only on a TH element."
                : "Table cell spans can be edited only on a TH or TD element.");

        var previous = node.Metadata;
        var attachments = node.Attributes;
        var table = FindDirectTableAttributes(operation, attachments);
        if (previous.TableScope != table?.Scope || previous.RowSpan != table?.RowSpan
            || previous.ColumnSpan != table?.ColSpan)
            throw new InvalidOperationException("The retained Table attribute metadata is inconsistent.");

        var nextScope = editScope ? clear ? null : scope : previous.TableScope;
        var nextRowSpan = editScope ? previous.RowSpan : clear ? null : rowSpan;
        var nextColumnSpan = editScope ? previous.ColumnSpan : clear ? null : columnSpan;
        if (previous.TableScope == nextScope && previous.RowSpan == nextRowSpan
            && previous.ColumnSpan == nextColumnSpan)
        {
            operation.Check(); operation.Commit(); return;
        }

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        int previousProperties = TableAttributePropertyCount(table);
        long previousTableNodes = TableAttributeNodeCount(previousProperties);
        int nextProperties = (nextScope is null ? 0 : 1)
            + (table?.Headers is null ? 0 : 1)
            + (nextRowSpan is null ? 0 : 1)
            + (nextColumnSpan is null ? 0 : 1)
            + (table?.Summary is null ? 0 : 1);
        long nextTableNodes = TableAttributeNodeCount(nextProperties);
        if (previousTableNodes > previous.Nodes || previousTableNodes > state.Nodes)
            throw new InvalidOperationException("The retained Table attribute node accounting is inconsistent.");
        long nextNodes = checked(state.Nodes - previousTableNodes + nextTableNodes);
        long nextMetadataNodes = checked(previous.Nodes - previousTableNodes + nextTableNodes);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);

        PdfStructureAttributeAttachmentsInfo? updatedAttachments;
        if (nextProperties == 0)
            updatedAttachments = RemoveDirectTableAttributes(operation, attachments, table, true);
        else
        {
            var updatedTable = new PdfStructureTableAttributesInfo(table?.Index, nextRowSpan,
                nextColumnSpan, table?.Headers?.ToArray(), nextScope, table?.Summary);
            updatedAttachments = ReplaceDirectTableAttributes(operation, attachments, updatedTable);
        }

        long previousBlockStorage = table is null ? 0 : 1024;
        long nextBlockStorage = nextProperties == 0 ? 0 : previousBlockStorage == 0 ? 1024 : previousBlockStorage;
        if (previousBlockStorage > liveStorage)
            throw new InvalidOperationException("The retained Table attribute storage is inconsistent.");
        if (previousBlockStorage == 0 && nextBlockStorage != 0) operation.Reserve(nextBlockStorage);
        var updated = previous with
        {
            TableScope = nextScope,
            RowSpan = nextRowSpan,
            ColumnSpan = nextColumnSpan,
            Nodes = nextMetadataNodes
        };

        operation.Check();
        operation.CommitRetained(previousBlockStorage == 0 ? nextBlockStorage : 0);
        if (previousBlockStorage != 0 && nextBlockStorage == 0) liveStorage -= previousBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.Snapshot = null;
    }
}
