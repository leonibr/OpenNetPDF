namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private object? extractionOptionalIdentity;
    private PdfOptionalContent? extractionOptionalGraph;
    private PdfOptionalContentState? extractionOptionalState;
    private long extractionOptionalStateStorage;
    private int extractionOptionalMemberCount = -1;
    private long extractionOptionalGraphShellStorage;
    private int extractionOptionalGraphShellNodes;
    private Action<long>? extractionOptionalWork, extractionOptionalStorage;
    private Action? extractionOptionalCheck;

    private bool ExtractOptionalMembership(string? membership, long origin)
    {
        if (!renderingOptionalEnabled&&(extractionPage < 0 || extractionLimits.OptionalContentMode == PdfOptionalContentMode.AllContent))
            return true;
        if(renderingOptionalEnabled)extractionOptionalIdentity=renderingOptionalIdentity;
        var context = sourceOptionalContent ?? throw OptionalMalformed(origin);
        if (extractionOptionalWork is null)
        {
            context.Reserve(256);
            extractionOptionalWork = ExtractionOptionalWork;
            extractionOptionalStorage = ExtractionOptionalStorage;
            extractionOptionalCheck = ExtractionOptionalCheck;
        }
        if (extractionOptionalGraph is null || extractionOptionalMemberCount != context.Members.Count)
        {
            // Memberships can be discovered in a later Form's own lexical Properties.
            // Drop only the replaced root arrays; all shared model leaves stay funded.
            extractionOptionalGraph = null;
            context.Snapshot = null;
            context.Storage -= extractionOptionalGraphShellStorage;
            context.SnapshotStorage -= extractionOptionalGraphShellStorage;
            context.Nodes -= extractionOptionalGraphShellNodes;
            budget.ReleaseStorage(extractionOptionalGraphShellStorage);
            extractionOptionalGraphShellStorage = 0; extractionOptionalGraphShellNodes = 0;
            long before = context.Storage; int beforeNodes = context.Nodes;
            bool hadDefault = context.Default is not null;
            extractionOptionalGraph = SnapshotSourceOptionalContent(origin);
            extractionOptionalGraphShellStorage = context.Storage - before - (hadDefault ? 0 : 1024);
            extractionOptionalGraphShellNodes = context.Nodes - beforeNodes;
            extractionOptionalMemberCount = context.Members.Count;
            if (extractionOptionalIdentity is not null) extractionOptionalGraph.BindIdentity(extractionOptionalIdentity);
            else extractionOptionalIdentity = extractionOptionalGraph.IdentityToken;
            var limits = context.Limits;
            extractionOptionalGraph.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups,
                limits.MaxOptionalContentMemberships, limits.MaxOptionalContentConfigurations,
                limits.MaxOptionalContentNodes, limits.MaxOptionalContentDepth, limits.MaxOptionalContentTextBytes);
        }
        extractionOptionalState ??= (renderingOptionalEnabled?renderingOptionalInput:extractionLimits.OptionalContentState)
            ?? extractionOptionalGraph.EvaluateForOwner(extractionOptionalWork, extractionOptionalStorage!,
                extractionOptionalCheck!, budget.OperationName, out extractionOptionalStateStorage);
        if (membership is null) return true;
        return extractionOptionalGraph.IsVisibleForOwner(membership, extractionOptionalState,
            extractionOptionalWork, extractionOptionalStorage!, extractionOptionalCheck!, budget.OperationName);
    }

    private void ExtractionOptionalWork(long amount) => budget.Work(amount);
    private void ExtractionOptionalStorage(long amount)
    { if (amount >= 0) budget.Storage(amount); else budget.ReleaseStorage(-amount); }
    private void ExtractionOptionalCheck() => budget.Check();

    private bool SourceTextVisible(TextProgram state, long origin)
    {
        if (extractionLimits.OptionalContentMode == PdfOptionalContentMode.AllContent) return true;
        _ = ExtractOptionalMembership(null, origin);
        bool visible = state.OptionalObjectVisible;
        for (int i = 0; i < state.MarkerDepth; i++)
        { budget.Work(1, origin); visible &= state.Markers[i].Visible; }
        return visible;
    }

    private bool AdmitOptionalTextEmission(TextProgram state, long origin, bool objectVisible = true)
    {
        bool visible = SourceTextVisible(state, origin) & objectVisible;
        if (state.ActualText is not null)
        {
            state.ActualTextVisible |= visible;
            state.ActualTextHidden |= !visible;
            if (state.ActualTextVisible && state.ActualTextHidden) throw OptionalUnsupported(origin);
        }
        return visible;
    }

    private void ObserveOptionalActualText(TextProgram state, long origin, string? membership = null)
    {
        if (extractCurrentPage && maskTextDepth == 0 && state.ActualText is not null)
            _ = AdmitOptionalTextEmission(state, origin, ExtractOptionalMembership(membership, origin));
    }

    private void ClearOptionalTextEvaluation()
    {
        extractionOptionalGraph = null; extractionOptionalState = null;
        extractionOptionalMemberCount = -1;
        extractionOptionalGraphShellStorage = 0; extractionOptionalGraphShellNodes = 0;
        extractionOptionalWork = extractionOptionalStorage = null; extractionOptionalCheck = null;
        long storage = extractionOptionalStateStorage; extractionOptionalStateStorage = 0;
        budget.ReleaseStorage(storage);
    }
}
