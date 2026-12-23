namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfStructure? GetStructure(CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetStructure), cancellationToken, AuthorizationAccess.Extract);
        if (authoredStructure is null) return null;
        var result = CreateOwnedStructureSnapshot(operation, StructureResourceLimits.From(options));
        operation.Commit(); authoredStructure.Snapshot = result; return result;
    }

    public PdfStructureElement AddStructureElement(PdfStructureElementDefinition definition,
        PdfStructureElement? parent = null, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(AddStructureElement), cancellationToken, AuthorizationAccess.General);
        var limits = StructureResourceLimits.From(options);
        var meaning = CreateStructureRoleMeaningValidator(limits, authoredStructure?.RoleMap ?? [], operation.Reserve, operation.Charge, operation.Check, operation.Name);
        var addition = StageStructureElement(operation, limits, default, definition, parent, _ => false, meaning);
        var revisions=StageStructureAttributeRevisions(operation,addition.Parent,addition.Nodes);
        operation.Commit(); PublishStructureElement(addition);revisions?.Apply(); return addition.Handle;
    }

    internal void AppendStructureMarker(object identity, PdfStructureElement? element, bool end, CancellationToken token)
    {
        using var operation = PatternOperation.Begin(this, end ? "EndStructure" : "BeginStructure", token, AuthorizationAccess.General);
        if (identity is not Page page || ResolveDrawingSurface(identity) is not Page)
            throw new InvalidOperationException("Structure items belong to a live page.");
        if (!end)
        {
            ArgumentNullException.ThrowIfNull(element);
            if (page.HasFrame && (patternCount != 0 || copiedPatternCount != 0)
                && (page.Copied is not null || !UsePatternPageScope(page)))
                throw StructureBoundary(operation.Name, "I46-structure-stream-relocation");
        }
        if (page.Content?.ArtifactDepth > 0)
            throw new InvalidOperationException("A structure sequence cannot start or end inside an artifact.");
        var plan = StageStructureMarker(operation, StructureResourceLimits.From(options), default, page, element, end, 0, false);
        var revisions=StageStructureAttributeRevisions(operation,plan.Element,plan.Nodes);
        if (page.Content?.HasPath == true) throw new InvalidOperationException("Structure boundaries require terminated paths.");
        RequireCapacity(options.MaxContentCommandsPerPage, PageCommandCount(page) + 1, "MaxContentCommandsPerPage", operation.Name);
        operation.Reserve(1024 + (page.Content is null ? 512 : 0) + (page.Content?.Last is null || page.Content.Last.Count == 32 ? 8192 : 0));
        var content = page.Content ?? new PageContent(); var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
        var command = new VectorCommand(end ? VectorOperator.StructureEnd : VectorOperator.StructureBegin, 0, 0, default, 0, 0, 0, 0,
            StructureRole: plan.Element?.Metadata.Role, StructureMcid: plan.Item?.Mcid ?? 0);
        operation.Commit();
        if (chunk != content.Last) { if (content.Last is null) content.First = chunk; else content.Last.Next = chunk; content.Last = chunk; }
        chunk.Commands[chunk.Count++] = command; content.Count++;
        if (page.Content is null) contentPageCount++;
        page.Content = content; PublishStructureMarker(plan);revisions?.Apply();
        InvalidateStructureAuthoringClaim();
    }

    private void InvalidateStructurePageIndices()
    { if (authoredStructure is { } state) state.Snapshot = null; }
}
