namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void AppendGroupStructureMarker(object identity, PdfStructureElement? element, int pageIndex, bool end, CancellationToken token)
    {
        using var operation = PatternOperation.Begin(this, end ? "EndStructure" : "BeginStructure", token, AuthorizationAccess.General);
        if (ResolveDrawingSurface(identity) is not GroupRecording group)
            throw new InvalidOperationException("Structure stream markers require a live group recording.");
        AuthoredStructurePage? existing = null;
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        { operation.Charge(1); if (ReferenceEquals(scope.Stream, group)) { existing = scope; break; } }
        Page page;
        if (end) page = existing?.Page ?? throw new InvalidOperationException("No structure sequence is open in this group.");
        else
        {
            if ((uint)pageIndex >= (uint)pageCount) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            page = pages[pageIndex];
            if (existing is not null && !ReferenceEquals(existing.Page, page))
                throw new InvalidOperationException("A structured Form has one declared rendering page.");
            for (var binding = authoredStructure?.FirstObject; binding is not null; binding = binding.Next)
            { operation.Charge(1); if (ReferenceEquals(binding.Target, group)) throw new InvalidOperationException("A whole-object Form cannot contain structural sequences."); }
        }
        if (group.Content?.ArtifactDepth > 0)
            throw new InvalidOperationException("A structure sequence cannot start or end inside an artifact.");
        var plan = StageStructureMarker(operation, StructureResourceLimits.From(options), default, page, element, end, 0, false, group);
        var revisions=StageStructureAttributeRevisions(operation,plan.Element,plan.Nodes);
        if (group.Content?.HasPath == true) throw new InvalidOperationException("Structure boundaries require terminated paths.");
        RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(group) + 1, "MaxContentCommandsPerPage", operation.Name);
        operation.Reserve(1024 + (group.Content is null ? 512 : 0) + (group.Content?.Last is null || group.Content.Last.Count == 32 ? 8192 : 0));
        var content = group.Content ?? new PageContent();
        var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
        var command = new VectorCommand(end ? VectorOperator.StructureEnd : VectorOperator.StructureBegin, 0, 0, default, 0, 0, 0, 0,
            StructureRole: plan.Element?.Metadata.Role, StructureMcid: plan.Item?.Mcid ?? 0);
        operation.Commit();
        if (chunk != content.Last) { if (content.Last is null) content.First = chunk; else content.Last.Next = chunk; content.Last = chunk; }
        chunk.Commands[chunk.Count++] = command; content.Count++; group.Content = content;
        PublishStructureMarker(plan);revisions?.Apply(); InvalidateStructureAuthoringClaim();
    }

    private struct StructureStreamFrame
    {
        internal CommandChunk? Chunk;
        internal int Index, MarkedDepth;
    }

    // Replay actual calls without graph deduplication: two calls to the same
    // nested group are two executions even when all resource identities match.
    private int CountStructureStreamCalls(DrawingSurface root, GroupRecording target, Action<long> work, string operation, bool includeRoot = false)
    {
        int capacity = checked(transparencyGroupCount + 1);
        long storage = ImportArrayStorage(capacity, 32);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        work(capacity); liveStorage += storage;
        StructureStreamFrame[]? frames = null;
        try
        {
            frames = new StructureStreamFrame[capacity]; int depth = 0, count = includeRoot && ReferenceEquals(root, target) ? 1 : 0;
            frames[0].Chunk = root.Content?.First;
            while (depth >= 0)
            {
                work(1); ref var frame = ref frames[depth];
                if (frame.Chunk is null) { depth--; continue; }
                if (frame.Index == frame.Chunk.Count) { frame.Chunk = frame.Chunk.Next; frame.Index = 0; continue; }
                var command = frame.Chunk.Commands[frame.Index++];
                if (command.Operator is VectorOperator.StructureBegin or VectorOperator.ArtifactBegin) frame.MarkedDepth = checked(frame.MarkedDepth + 1);
                else if (command.Operator is VectorOperator.StructureEnd or VectorOperator.ArtifactEnd) frame.MarkedDepth--;
                if (command.Group is not { } child) continue;
                if (ReferenceEquals(child, target))
                {
                    if (frame.MarkedDepth != 0 || ++count > 1) throw StructureBoundary(operation, "I46-stream-rendering-domain");
                }
                if (depth + 1 == capacity) throw ContentLimit("MaxTransparencyGroups", operation);
                int inheritedDepth = frame.MarkedDepth;
                frames[++depth] = new() { Chunk = child.Content?.First, MarkedDepth = inheritedDepth };
            }
            return count;
        }
        finally { if (frames is not null) Array.Clear(frames); liveStorage -= storage; }
    }

    private void RequireStructureStreamPlacement(Action<long> work, string operation)
    {
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            work(1); if (scope.Stream is not GroupRecording group) continue;
            if (scope.Active is not null || group.Handle is null) throw new InvalidOperationException("Structured groups must be completed and placed before a structure snapshot or save.");
            int total = 0;
            for (int p = 0; p < pageCount; p++)
            {
                int calls = CountStructureStreamCalls(pages[p], group, work, operation);
                if (calls != 0 && (!ReferenceEquals(pages[p], scope.Page) || total != 0)) throw StructureBoundary(operation, "I46-stream-rendering-domain");
                total += calls;
            }
            if (total != 1) throw new InvalidOperationException("A structured group requires exactly one placement on its declared page.");
        }
    }

    private void RequireStructureStreamAppend(DrawingSurface surface, object target, Action<long> work, string operation)
    {
        if (target is not GroupRecording incoming) return;
        RequireNoRetiredStructureGroup(incoming,work,operation);
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            work(1); if (scope.Stream is not GroupRecording group) continue;
            int added = CountStructureStreamCalls(incoming, group, work, operation, true);
            if (added == 0) continue;
            if (surface is Page page)
            {
                if (!ReferenceEquals(page, scope.Page)) throw StructureBoundary(operation, "I46-stream-rendering-domain");
                for (var active = authoredStructure!.FirstPage; active is not null; active = active.Next)
                { work(1); if (ReferenceEquals(active.Surface, surface) && active.Active is not null) throw StructureBoundary(operation, "I46-stream-rendering-domain"); }
                for (int p = 0; p < pageCount; p++)
                    if (CountStructureStreamCalls(pages[p], group, work, operation) != 0) throw StructureBoundary(operation, "I46-stream-rendering-domain");
            }
            else if (surface is GroupRecording)
            {
                for (var active = authoredStructure!.FirstPage; active is not null; active = active.Next)
                { work(1); if (ReferenceEquals(active.Surface, surface) && active.Active is not null) throw StructureBoundary(operation, "I46-stream-rendering-domain"); }
            }
            else throw StructureBoundary(operation, "I46-stream-rendering-domain");
        }
    }
}
