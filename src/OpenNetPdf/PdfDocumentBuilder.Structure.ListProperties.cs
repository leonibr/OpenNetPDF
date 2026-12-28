namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets the caller-supplied numbering style on one live authored List element.</summary>
    public void SetStructureElementListNumbering(PdfStructureElement element,
        PdfStructureAttributeListNumbering numbering, CancellationToken cancellationToken = default)
    {
        string? name = ListNumberingName(numbering);
        if (name is null) throw new ArgumentOutOfRangeException(nameof(numbering));
        EditStructureElementListNumbering(element, name, cancellationToken);
    }

    /// <summary>Clears the caller-supplied numbering style on one live authored List element.</summary>
    public void ClearStructureElementListNumbering(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementListNumbering(element, null, cancellationToken);

    private void EditStructureElementListNumbering(PdfStructureElement element, string? name,
        CancellationToken cancellationToken)
    {
        using var operation = PatternOperation.Begin(this,
            name is null ? nameof(ClearStructureElementListNumbering) : nameof(SetStructureElementListNumbering),
            cancellationToken, AuthorizationAccess.General);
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
        if (node.Metadata.ResolvedRole != "L")
            throw new InvalidOperationException("List numbering can be edited only on an L element.");

        var previous = node.Metadata;
        var attachments = node.Attributes;
        var list = FindDirectListAttributes(operation, attachments);
        string? previousName = list?.ListNumberingName;
        if ((name is not null && string.Equals(previousName, name, StringComparison.Ordinal))
            || (name is null && list is null))
        {
            operation.Check(); operation.Commit(); return;
        }

        const long listAttributeNodes = 9;
        if (list is not null && (previous.Nodes < listAttributeNodes || state.Nodes < listAttributeNodes))
            throw new InvalidOperationException("The retained List attribute node accounting is inconsistent.");
        bool remove = name is null;
        long nextNodes = checked(state.Nodes + (remove ? -listAttributeNodes : list is null ? listAttributeNodes : 0));
        long nextMetadataNodes = checked(previous.Nodes + (remove ? -listAttributeNodes : list is null ? listAttributeNodes : 0));
        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);

        PdfStructureAttributeAttachmentsInfo? updatedAttachments;
        if (name is null)
            updatedAttachments = RemoveDirectListAttributes(operation, attachments, list);
        else
        {
            var updatedList = new PdfStructureListAttributesInfo(list?.Index, name, ParseListNumbering(name));
            updatedAttachments = ReplaceDirectListAttributes(operation, attachments, updatedList);
        }

        long previousBlockStorage = attachments is null ? 0 : 1024;
        long nextBlockStorage = updatedAttachments is null ? 0 : 1024;
        if (previousBlockStorage > liveStorage)
            throw new InvalidOperationException("The retained List attribute storage is inconsistent.");
        if (previousBlockStorage == 0 && nextBlockStorage != 0) operation.Reserve(nextBlockStorage);
        operation.Check();
        operation.CommitRetained(previousBlockStorage == 0 ? nextBlockStorage : 0);
        if (previousBlockStorage != 0 && nextBlockStorage == 0) liveStorage -= previousBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = previous with { Nodes = nextMetadataNodes };
        state.Nodes = nextNodes;
        state.Snapshot = null;
    }

    private static string? ListNumberingName(PdfStructureAttributeListNumbering value) => value switch
    {
        PdfStructureAttributeListNumbering.None => "None",
        PdfStructureAttributeListNumbering.Disc => "Disc",
        PdfStructureAttributeListNumbering.Circle => "Circle",
        PdfStructureAttributeListNumbering.Square => "Square",
        PdfStructureAttributeListNumbering.Decimal => "Decimal",
        PdfStructureAttributeListNumbering.UpperRoman => "UpperRoman",
        PdfStructureAttributeListNumbering.LowerRoman => "LowerRoman",
        PdfStructureAttributeListNumbering.UpperAlpha => "UpperAlpha",
        PdfStructureAttributeListNumbering.LowerAlpha => "LowerAlpha",
        _ => null
    };

    private static PdfStructureAttributeListNumbering? ParseListNumbering(string value) => value switch
    {
        "None" => PdfStructureAttributeListNumbering.None,
        "Disc" => PdfStructureAttributeListNumbering.Disc,
        "Circle" => PdfStructureAttributeListNumbering.Circle,
        "Square" => PdfStructureAttributeListNumbering.Square,
        "Decimal" => PdfStructureAttributeListNumbering.Decimal,
        "UpperRoman" => PdfStructureAttributeListNumbering.UpperRoman,
        "LowerRoman" => PdfStructureAttributeListNumbering.LowerRoman,
        "UpperAlpha" => PdfStructureAttributeListNumbering.UpperAlpha,
        "LowerAlpha" => PdfStructureAttributeListNumbering.LowerAlpha,
        _ => null
    };

    private static PdfStructureListAttributesInfo? FindDirectListAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? attachments)
    {
        PdfStructureListAttributesInfo? result = null;
        if (attachments is null) return null;
        foreach (var entry in attachments.Entries)
        {
            operation.Charge(1);
            if (entry.AttributeObject is not PdfStructureListAttributesInfo list) continue;
            if (result is not null)
                throw new InvalidOperationException("The authored element has duplicate direct List attributes.");
            result = list;
        }
        return result;
    }

    private static PdfStructureAttributeAttachmentsInfo ReplaceDirectListAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? source,
        PdfStructureListAttributesInfo replacement)
    {
        int count = source?.Entries.Count ?? 0, listIndex = -1;
        if (source is not null)
        {
            for (int i = 0; i < count; i++)
            {
                operation.Charge(1);
                if (source.Entries[i].AttributeObject is not PdfStructureListAttributesInfo) continue;
                if (listIndex >= 0)
                    throw new InvalidOperationException("The authored element has duplicate direct List attributes.");
                listIndex = i;
            }
        }
        int length = listIndex >= 0 ? count : checked(count + 1);
        operation.Reserve(checked(128L + 32L * length));
        var entries = new PdfStructureAttributeBindingInfo[length];
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            var old = source!.Entries[i];
            entries[i] = i == listIndex ? new(replacement, old.Revision) : old;
        }
        if (listIndex < 0) entries[^1] = new(replacement, null);
        return new(source?.IsArray ?? false, entries);
    }

    private static PdfStructureAttributeAttachmentsInfo? RemoveDirectListAttributes(
        PatternOperation operation, PdfStructureAttributeAttachmentsInfo? source,
        PdfStructureListAttributesInfo? list)
    {
        if (source is null || list is null) return source;
        int count = source.Entries.Count, listIndex = -1;
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            if (!ReferenceEquals(source.Entries[i].AttributeObject, list)) continue;
            if (listIndex >= 0)
                throw new InvalidOperationException("The authored element has duplicate direct List attributes.");
            listIndex = i;
        }
        if (listIndex < 0) throw new InvalidOperationException("The retained List attribute binding is missing.");
        if (count == 1) return null;
        operation.Reserve(checked(128L + 32L * (count - 1)));
        var entries = new PdfStructureAttributeBindingInfo[count - 1];
        for (int old = 0, next = 0; old < count; old++)
        {
            operation.Charge(1);
            if (old == listIndex) continue;
            entries[next++] = source.Entries[old];
        }
        return new(source.IsArray, entries);
    }
}
