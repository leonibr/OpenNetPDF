namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Clears the document-level language for an existing structure tree.</summary>
    public void ClearStructureDocumentLanguage(CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ClearStructureDocumentLanguage),
            cancellationToken, AuthorizationAccess.General);
        var state = authoredStructure ?? throw new InvalidOperationException("No owned structure exists.");
        operation.Check();
        if (state.DocumentLanguage is not { } language) return;

        long previousTextBytes = StructureLanguageTextBytes(operation, language);
        if (previousTextBytes > state.TextBytes)
            throw new InvalidOperationException("The retained structure language text accounting is inconsistent.");
        long nextNodes = checked(state.Nodes - 1);
        long nextTextBytes = checked(state.TextBytes - previousTextBytes);
        long previousStorage = checked(64L + 2L * language.Length);
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure language storage is inconsistent.");

        operation.Commit();
        liveStorage -= previousStorage;
        state.DocumentLanguage = null;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }
}
