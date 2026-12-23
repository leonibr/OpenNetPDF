namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces the caller-supplied title of one live authored structure element.</summary>
    public void SetStructureElementTitle(PdfStructureElement element, string title,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureElementTitle),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(title);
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
        long nextTitleTextBytes = StructureElementTitleTextBytes(operation, title);
        var previous = node.Metadata;
        long previousTextBytes = StructureElementTitleTextBytes(operation, previous.Title);
        long previousNodes = previous.Title is null ? 0 : 1;
        if (previousTextBytes > previous.TextBytes || previousNodes > previous.Nodes
            || previousTextBytes > state.TextBytes || previousNodes > state.Nodes)
            throw new InvalidOperationException("The retained structure element title accounting is inconsistent.");

        long nextMetadataNodes = checked(previous.Nodes - previousNodes + 1);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousTextBytes + nextTitleTextBytes);
        long nextNodes = checked(state.Nodes - previousNodes + 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes + nextTitleTextBytes);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        long retainedStorage = checked(256L + 64L + 2L * title.Length);
        long previousStorage = checked(256L + (previous.Title is null ? 0 : 64L + 2L * previous.Title.Length));
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure element title storage is inconsistent.");
        operation.Reserve(retainedStorage);
        var updated = previous with
        {
            Title = title,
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

    /// <summary>Clears the caller-supplied title of one live authored structure element.</summary>
    public void ClearStructureElementTitle(PdfStructureElement element,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ClearStructureElementTitle),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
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

        var previous = node.Metadata;
        if (previous.Title is null)
        {
            operation.Check();
            return;
        }

        long previousTextBytes = StructureElementTitleTextBytes(operation, previous.Title);
        if (previous.Nodes < 1 || previousTextBytes > previous.TextBytes
            || state.Nodes < 1 || previousTextBytes > state.TextBytes)
            throw new InvalidOperationException("The retained structure element title accounting is inconsistent.");

        long previousStorage = checked(64L + 2L * previous.Title.Length);
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure element title storage is inconsistent.");
        long nextNodes = checked(state.Nodes - 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes);
        long nextMetadataNodes = checked(previous.Nodes - 1);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousTextBytes);
        operation.Check();
        operation.Commit();

        liveStorage -= previousStorage;
        node.Metadata = previous with
        {
            Title = null,
            Nodes = nextMetadataNodes,
            TextBytes = nextMetadataTextBytes
        };
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    private static long StructureElementTitleTextBytes(PatternOperation operation, string? value)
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
                    throw new ArgumentException("The structure element title contains an invalid Unicode scalar.", "title");
                scalar = 65536;
            }
            else if (char.IsLowSurrogate(value[i]))
                throw new ArgumentException("The structure element title contains an invalid Unicode scalar.", "title");

            bytes = checked(bytes + (scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4));
        }
        return bytes;
    }
}
