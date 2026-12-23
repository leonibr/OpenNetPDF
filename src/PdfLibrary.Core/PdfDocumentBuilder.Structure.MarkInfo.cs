namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Sets or clears the caller-supplied structure MarkInfo claim.</summary>
    public void SetStructureMarkInfo(bool? marked, bool? suspects, bool? userProperties,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureMarkInfo),
            cancellationToken, AuthorizationAccess.General);
        var state = authoredStructure ?? throw new InvalidOperationException("No owned structure exists.");
        var limits = StructureResourceLimits.From(options);
        limits.Validate();

        bool hasMarkInfo = marked is not null || suspects is not null || userProperties is not null;
        long nextNodes = hasMarkInfo ? marked == true ? 8 : 4 : 0;
        long nextStorage = hasMarkInfo ? marked == true ? 192 : 96 : 0;

        if (state.MarkInfoNodes < 0 || state.MarkInfoStorage < 0
            || state.MarkInfoNodes > state.Nodes || state.MarkInfoStorage > liveStorage)
            throw new InvalidOperationException("The retained structure MarkInfo accounting is inconsistent.");
        long updatedNodes = checked(state.Nodes - state.MarkInfoNodes + nextNodes);
        RequireCapacity(limits.MaxStructureNodes, updatedNodes, "MaxStructureNodes", operation.Name);
        operation.Reserve(nextStorage);
        PdfStructureMarkInfo? next = hasMarkInfo ? new(marked, suspects, userProperties) : null;
        PdfStructureMarkInfo? nextAfterAuthoring = marked == true
            ? new(false, suspects, userProperties) : next;
        operation.Check();
        operation.CommitRetained(nextStorage);

        liveStorage -= state.MarkInfoStorage;
        state.MarkInfo = next;
        state.MarkInfoAfterAuthoring = nextAfterAuthoring;
        state.MarkInfoNodes = nextNodes;
        state.MarkInfoStorage = nextStorage;
        state.Nodes = updatedNodes;
        state.Snapshot = null;
    }
}
