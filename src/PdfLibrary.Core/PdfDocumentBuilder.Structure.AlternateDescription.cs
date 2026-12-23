namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces the caller-supplied alternate description of one live authored structure element.</summary>
    public void SetStructureElementAlternateDescription(PdfStructureElement element, string description,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureElementAlternateDescription),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(description);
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
        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        bool isFigure = node.Metadata.ResolvedRole == "Figure";
        long nextDescriptionTextBytes = ValidateStructureAlternateDescription(operation, description, isFigure);
        var previous = node.Metadata;
        long previousTextBytes = StructureAlternateDescriptionTextBytes(operation, previous.AlternateDescription);
        long previousNodes = previous.AlternateDescription is null ? 0 : 1;
        if (previousTextBytes > previous.TextBytes || previousNodes > previous.Nodes
            || previousTextBytes > state.TextBytes || previousNodes > state.Nodes)
            throw new InvalidOperationException("The retained alternate description accounting is inconsistent.");

        long nextMetadataNodes = checked(previous.Nodes - previousNodes + 1);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousTextBytes + nextDescriptionTextBytes);
        long nextNodes = checked(state.Nodes - previousNodes + 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes + nextDescriptionTextBytes);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        long retainedStorage = checked(256L + 64L + 2L * description.Length);
        long previousStorage = checked(256L + (previous.AlternateDescription is null
            ? 0 : 64L + 2L * previous.AlternateDescription.Length));
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained alternate description storage is inconsistent.");
        operation.Reserve(retainedStorage);
        var updated = previous with
        {
            AlternateDescription = description,
            Nodes = nextMetadataNodes,
            TextBytes = nextMetadataTextBytes
        };
        operation.Check();
        operation.CommitRetained(retainedStorage);

        liveStorage -= previousStorage;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    private static long ValidateStructureAlternateDescription(PatternOperation operation, string value,
        bool requireNonWhitespace)
    {
        long bytes = 0;
        bool hasNonWhitespace = false;
        for (int i = 0; i < value.Length; i++)
        {
            operation.Charge(1);
            int scalar = value[i];
            if (char.IsHighSurrogate(value[i]))
            {
                operation.Charge(1);
                if (++i >= value.Length || !char.IsLowSurrogate(value[i]))
                    throw new ArgumentException("The alternate description contains an invalid Unicode scalar.", "description");
                scalar = 65536;
                hasNonWhitespace = true;
            }
            else if (char.IsLowSurrogate(value[i]))
                throw new ArgumentException("The alternate description contains an invalid Unicode scalar.", "description");
            else if (!char.IsWhiteSpace(value[i]))
                hasNonWhitespace = true;

            bytes = checked(bytes + (scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4));
        }
        if (requireNonWhitespace && !hasNonWhitespace)
            throw new ArgumentException("The Figure description must not be empty or whitespace.", "description");
        return bytes;
    }

    private static long StructureAlternateDescriptionTextBytes(PatternOperation operation, string? value)
    {
        if (value is null) return 0;
        operation.Charge(value.Length);
        return System.Text.Encoding.UTF8.GetByteCount(value);
    }
}
