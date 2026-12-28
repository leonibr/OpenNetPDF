namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets the document-level language for an existing structure tree.</summary>
    public void SetStructureDocumentLanguage(string language, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureDocumentLanguage),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(language);
        var state = authoredStructure ?? throw new InvalidOperationException("No owned structure exists.");
        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        ValidateStructureLanguage(operation, language, nameof(language));

        long previousTextBytes = StructureLanguageTextBytes(operation, state.DocumentLanguage);
        if (previousTextBytes > state.TextBytes)
            throw new InvalidOperationException("The retained structure language text accounting is inconsistent.");
        long nextNodes = checked(state.Nodes + (state.DocumentLanguage is null ? 1 : 0));
        long nextTextBytes = checked(state.TextBytes - previousTextBytes + language.Length);
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        long retainedStorage = checked(64L + 2L * language.Length);
        long previousStorage = state.DocumentLanguage is null ? 0
            : checked(64L + 2L * state.DocumentLanguage.Length);
        if (previousStorage > liveStorage) throw new InvalidOperationException("The retained structure language storage is inconsistent.");
        operation.Reserve(retainedStorage);
        operation.Check();
        operation.CommitRetained(retainedStorage);

        liveStorage -= previousStorage;
        state.DocumentLanguage = language;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    private static long StructureLanguageTextBytes(PatternOperation operation, string? value)
    {
        if (value is null) return 0;
        operation.Charge(value.Length);
        return System.Text.Encoding.UTF8.GetByteCount(value);
    }
}
