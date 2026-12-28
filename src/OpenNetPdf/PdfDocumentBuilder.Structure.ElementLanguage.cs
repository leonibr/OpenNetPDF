namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets the language of one live, authored structure element.</summary>
    public void SetStructureElementLanguage(PdfStructureElement element, string language,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureElementLanguage),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(language);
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
        ValidateStructureLanguage(operation, language, nameof(language));
        var previous = node.Metadata;
        long previousTextBytes = StructureLanguageTextBytes(operation, previous.Language);
        long previousNodes = previous.Language is null ? 0 : 1;
        if (previousTextBytes > previous.TextBytes || previousNodes > previous.Nodes
            || previousTextBytes > state.TextBytes || previousNodes > state.Nodes)
            throw new InvalidOperationException("The retained structure element language accounting is inconsistent.");

        long nextMetadataNodes = checked(previous.Nodes - previousNodes + 1);
        long nextMetadataTextBytes = checked(previous.TextBytes - previousTextBytes + language.Length);
        long nextNodes = checked(state.Nodes - previousNodes + 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes + language.Length);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        long retainedStorage = checked(256L + 64L + 2L * language.Length);
        long previousStorage = checked(256L + (previous.Language is null ? 0 : 64L + 2L * previous.Language.Length));
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure element language storage is inconsistent.");
        operation.Reserve(retainedStorage);
        var updated = previous with { Language = language, Nodes = nextMetadataNodes, TextBytes = nextMetadataTextBytes };
        operation.Check();
        operation.CommitRetained(retainedStorage);

        liveStorage -= previousStorage;
        node.Metadata = updated;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }
}
