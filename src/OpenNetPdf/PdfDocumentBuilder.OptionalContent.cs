namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private object? optionalContentIdentity;
    private long optionalContentIdentityStorage, optionalContentStorage, optionalContentNodes, optionalContentTextBytes;
    private long optionalInlineNodes, optionalInlineTextBytes;
    private long optionalNativeNodes, optionalNativeTextBytes;
    private PdfOptionalContent? optionalContent;
    private bool nativeOptionalCatalogActive;
    private bool HasActiveAuthoredOptionalContent => optionalContent is { } graph
        && (nativeOptionalCatalogActive || graph.Groups.Count != 0 || graph.Memberships.Count != 0 || graph.Configurations.Count != 0);

    /// <summary>Returns independently owned optional-content inventory.</summary>
    public PdfOptionalContent GetOptionalContent(CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetOptionalContent), cancellationToken, AuthorizationAccess.Extract);
        PdfOptionalContent? candidate = null;
        object? identity = optionalContentIdentity;
        try
        {
            if (optionalContent is { } graph)
            {
                operation.Reserve(256);
                candidate = OptionalContentGraphData.Copy(graph, OptionalContentResourceLimits.From(options),
                    operation.Charge, ChangeStorage, operation.Check, operation.Name, out _);
                candidate.BindIdentity(optionalContentIdentity!);
                operation.Check(); return candidate;
            }
            // Graph authoring and graph-changing imports are separate boundaries.
            // An untouched builder has one default configuration and no layer objects.
            RequireCapacity(options.MaxOptionalContentConfigurations, 1, "MaxOptionalContentConfigurations", operation.Name);
            RequireCapacity(options.MaxOptionalContentNodes, 1, "MaxOptionalContentNodes", operation.Name);
            operation.Reserve(2048); operation.Charge(32);
            var configuration = new PdfOptionalContentConfiguration("default", null, null,
                PdfOptionalContentBaseState.On, [], [], ["View"], [], [], [], [], PdfOptionalContentListMode.AllPages, true);
            candidate = new([], [], configuration, [], true);
            if (identity is null) { operation.Reserve(24); identity = new object(); }
            candidate.BindIdentity(identity);
            candidate.BindEvaluationGraphLimits(options.MaxOptionalContentGroups,
                options.MaxOptionalContentMemberships, options.MaxOptionalContentConfigurations,
                options.MaxOptionalContentNodes, options.MaxOptionalContentDepth, options.MaxOptionalContentTextBytes);
            operation.Check();
            operation.Release(2048); operation.Commit();
            optionalContentIdentity ??= identity;
            optionalContentIdentityStorage = 24;
            return candidate;
        }
        finally { candidate = null; identity = null; }

        void ChangeStorage(long amount)
        { if (amount >= 0) operation.Reserve(amount); else operation.Release(-amount); }
    }

    public void SetOptionalContent(PdfOptionalContent content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var operation = PatternOperation.Begin(this, nameof(SetOptionalContent), cancellationToken, AuthorizationAccess.General);

        PdfOptionalContent? candidate = null;
        OptionalRebind[]? rebindings = null;
        NativeOptionalSetPlan? nativePlan = null;
        try
        {
            operation.Reserve(256);
            var limits = OptionalContentResourceLimits.From(options);
            _ = PdfOptionalContent.ValidateForOwner(content, limits, operation.Charge, ChangeStorage, operation.Check, operation.Name);
            if (content.DefaultConfiguration.BaseState != PdfOptionalContentBaseState.On)
                throw new ArgumentException("An authored default configuration must use ON.", nameof(content));
            if (content.DefaultConfiguration.Intents.Count != 1
                || !OptionalIdEqual(content.DefaultConfiguration.Intents[0], "View", operation.Charge))
                throw new ArgumentException("An authored default configuration must use exactly the View intent.", nameof(content));
            var copyLimits = RemainingOptionalGraphLimits(limits,
                checked(optionalInlineNodes + optionalNativeNodes + VisitOptionalCommands(null, operation.Charge)),
                checked(optionalInlineTextBytes + optionalNativeTextBytes), operation.Reserve, operation.Name);
            candidate = OptionalContentGraphData.Copy(content, copyLimits, operation.Charge, ChangeStorage,
                operation.Check, operation.Name, out long ownedStorage);
            candidate.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups, limits.MaxOptionalContentMemberships,
                limits.MaxOptionalContentConfigurations, limits.MaxOptionalContentNodes, limits.MaxOptionalContentDepth, limits.MaxOptionalContentTextBytes);
            var facts = PdfOptionalContent.ValidateForOwner(candidate, limits, operation.Charge, ChangeStorage, operation.Check, operation.Name);
            RequireCanonicalEmptyOptionalGraph(candidate);
            if (candidate.Groups.Count != 0 || candidate.Memberships.Count != 0 || candidate.Configurations.Count != 0)
                RequireNoInertOptionalContentActivation(operation.Charge);
            long optionalObjects = candidate.Groups.Count == 0 && candidate.Memberships.Count == 0 && candidate.Configurations.Count == 0
                ? 0 : 1L + candidate.Groups.Count + candidate.Memberships.Count;
            rebindings = StageOptionalRebindings(candidate, operation, out long rebindStorage);
            if(formLifecycle is not null&&(candidate.Groups.Count!=0||candidate.Memberships.Count!=0))foreach(var part in formLifecycle.Parts)
            {operation.Charge(1);if(part.Batch.FormInertOptionalContent)throw new InvalidOperationException("The graph would activate retained formerly inert form appearance content.");}
            if(formLifecycle is not null)foreach(var part in formLifecycle.Parts)foreach(var widget in part.Widgets)
            {
                operation.Charge(1);var membership=FormEntry(widget.Native.Value,"OC");
                if(membership is null||FormResolve(membership).Kind==CopiedPdfKind.Null)continue;
                if(widget.Info.OptionalContentId is not { } id)
                {if(candidate.Groups.Count!=0||candidate.Memberships.Count!=0)throw new InvalidOperationException("The graph would activate a retained formerly inert widget membership.");continue;}
                var found=FindOptionalIdentity(candidate,id,operation.Charge);
                if(found.Id is null)throw new InvalidOperationException("The graph removes a retained widget optional-content binding.");
            }
            nativePlan = StageNativeOptionalSet(candidate, operation, cancellationToken);
            for (int p = 0; p < pageCount; p++) foreach (var slot in pages[p].AnnotationOrder)
            {
                operation.Charge(1); if (slot.Annotation is not { } annotation || annotation.Info.OptionalContentId is not { } id) continue;
                if (FindOptionalIdentity(candidate, id, operation.Charge).Id is null)
                    throw new InvalidOperationException("The graph removes a retained annotation optional-content binding.");
            }
            foreach (var definition in nativePlan.Definitions)
            { operation.Charge(1); if (definition.Id.Length != 0 && definition.Value.Kind == CopiedPdfKind.Reference) optionalObjects--; }
            RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + contentPageCount + usedFontObjectCount
                + usedImageObjectCount + copiedObjectCount + ScaleObjectCount + optionalObjects,
                "MaxIndirectObjects", operation.Name);
            RequireCapacity(options.MaxOptionalContentNodes, checked(facts.Nodes + rebindings.Length + optionalInlineNodes + optionalNativeNodes), "MaxOptionalContentNodes", operation.Name);
            RequireCapacity(options.MaxOptionalContentTextBytes, checked(facts.TextBytes + optionalInlineTextBytes + optionalNativeTextBytes), "MaxOptionalContentTextBytes", operation.Name);
            long previousStorage = optionalContentStorage + optionalContentIdentityStorage + nativeOptionalStorage;
            var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
                candidateOptionalDefinitions:nativePlan.Definitions,candidateOptionalCatalogs:nativePlan.Catalogs,
                keepImportedOptionalCatalogs:false);
            operation.Charge(rebindings.Length);
            operation.CommitRetained(checked(ownedStorage + nativePlan.Storage + rebindStorage + 256+(plaintext?.Storage??0)));
            foreach (var rebind in rebindings) rebind.Binding.Id = rebind.Id;
            optionalContent = candidate; optionalContentStorage = ownedStorage;
            optionalContentIdentity = candidate.IdentityToken; optionalContentIdentityStorage = 0;
            contentOptionalIdentity = candidate.IdentityToken;
            optionalContentNodes = facts.Nodes + optionalInlineNodes + optionalNativeNodes;
            optionalContentTextBytes = facts.TextBytes + optionalInlineTextBytes + optionalNativeTextBytes;
            nativeOptionalCatalogActive = false;
            nativeOptionalDefinitions = nativePlan.Definitions; nativeOptionalConfigurations = nativePlan.Configurations;
            nativeOptionalApplications = nativePlan.Applications; nativeOptionalPropertyDictionaries = nativePlan.Properties;
            nativeOptionalCatalogs = nativePlan.Catalogs;
            nativeOptionalStorage = nativePlan.Storage;
            nativePlan.Clear(); nativePlan = null;
            candidate = null;
            Array.Clear(rebindings); rebindings = null;
            operation.Release(rebindStorage + 256);
            liveStorage -= previousStorage;
            plaintext?.Apply();
        }
        finally { candidate = null; if (rebindings is not null) Array.Clear(rebindings); rebindings = null; nativePlan?.Clear(); nativePlan = null; }

        void ChangeStorage(long amount)
        { if (amount >= 0) operation.Reserve(amount); else operation.Release(-amount); }
    }

    private static void RequireCanonicalEmptyOptionalGraph(PdfOptionalContent graph)
    {
        if (graph.Groups.Count != 0 || graph.Memberships.Count != 0 || graph.Configurations.Count != 0) return;
        var value = graph.DefaultConfiguration;
        if (value.Name is not null || value.Creator is not null || value.OnGroupIds.Count != 0 || value.OffGroupIds.Count != 0
            || value.Intents.Count != 1 || value.Intents[0] != "View" || value.UsageApplications.Count != 0
            || value.Order.Count != 0 || value.RadioButtonGroups.Count != 0 || value.LockedGroupIds.Count != 0
            || value.ListMode != PdfOptionalContentListMode.AllPages)
            throw new ArgumentException("An empty graph requires its canonical default configuration.", "content");
    }

    private void ReleaseOptionalContent()
    {
        optionalContent = null; optionalContentIdentity = null;
        nativeOptionalCatalogActive = false;
        nativeOptionalDefinitions = []; nativeOptionalConfigurations = []; nativeOptionalCatalogs = []; nativeOptionalApplications = [];
        nativeOptionalPropertyDictionaries = [];
        liveStorage -= optionalContentStorage + optionalContentIdentityStorage + nativeOptionalStorage;
        nativeOptionalStorage = 0;
        optionalContentStorage = optionalContentIdentityStorage = optionalContentNodes = optionalContentTextBytes = 0;
        optionalInlineNodes = optionalInlineTextBytes = 0;
        optionalNativeNodes = optionalNativeTextBytes = 0;
    }
}
