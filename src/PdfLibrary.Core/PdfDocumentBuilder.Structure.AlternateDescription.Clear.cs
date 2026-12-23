namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Clears the caller-supplied alternate description of one live authored structure element.</summary>
    public void ClearStructureElementAlternateDescription(PdfStructureElement element,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ClearStructureElementAlternateDescription),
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
        if (previous.AlternateDescription is null)
        {
            operation.Check();
            return;
        }

        long previousTextBytes = StructureAlternateDescriptionTextBytes(operation, previous.AlternateDescription);
        if (previous.Nodes < 1 || previousTextBytes > previous.TextBytes
            || state.Nodes < 1 || previousTextBytes > state.TextBytes)
            throw new InvalidOperationException("The retained alternate description accounting is inconsistent.");

        long previousStorage = checked(64L + 2L * previous.AlternateDescription.Length);
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained alternate description storage is inconsistent.");
        long nextNodes = checked(state.Nodes - 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes);
        long nextMetadataNodes = checked(previous.Nodes - 1);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousTextBytes);
        operation.Check();
        operation.Commit();

        liveStorage -= previousStorage;
        node.Metadata = previous with
        {
            AlternateDescription = null,
            Nodes = nextMetadataNodes,
            TextBytes = nextMetadataTextBytes
        };
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }
}
