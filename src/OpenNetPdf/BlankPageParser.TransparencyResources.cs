namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class TransparencyResourceNode(Reference identity, Dictionary? inherited, TransparencyResourceNode? next)
    {
        internal readonly Reference Identity = identity;
        internal readonly Dictionary? Inherited = inherited;
        internal readonly TransparencyResourceNode? Next = next;
        internal TransparencyResourceEdge? Edges;
        internal bool Processed, MaskSource;
        internal bool InertOptionalContent;
        internal byte GraphState;
        internal int PatternTailDepth = 1, PatternLongest = 1;
    }
    private sealed record TransparencyResourceEdge(TransparencyResourceNode Target, TransparencyResourceEdge? Next, int PatternDepth);
    private sealed record TransparencyResourceFrame(TransparencyResourceNode Node, TransparencyResourceEdge? Edge, TransparencyResourceFrame? Parent, int Depth);
    private TransparencyResourceNode? transparencyResourceNodes, currentTransparencyResource;

    private void ResetTransparencyResourceGraph()
    {
        long storage = 0;
        for (var node = transparencyResourceNodes; node is not null; node = node.Next)
        {
            budget.Work(1); storage = checked(storage + 512);
            for (var edge = node.Edges; edge is not null; edge = edge.Next) { budget.Work(1); storage = checked(storage + 128); }
        }
        transparencyResourceNodes = currentTransparencyResource = null; budget.ReleaseStorage(storage);
    }

    private void QueueTransparencyResource(Reference identity, Dictionary? inherited, bool mask, long origin)
    {
        if(mask)RefuseSourceStructureNonordinaryTarget(identity);
        TransparencyResourceNode? selected = null;
        for (var node = transparencyResourceNodes; node is not null; node = node.Next)
        { budget.Work(1, origin); if (node.Identity == identity && ReferenceEquals(node.Inherited, inherited)) { selected = node; break; } }
        if (selected is null)
        {
            budget.Check(); budget.Storage(512, origin); budget.Work(1, origin);
            selected = new(identity, inherited, transparencyResourceNodes); transparencyResourceNodes = selected;
        }
        selected.MaskSource |= mask;
        if (selected.GraphState == 2) selected.GraphState = 0;
        if (currentTransparencyResource is { } parent)
        {
            budget.Check(); budget.Storage(128, origin); budget.Work(1, origin);
            parent.Edges = new(selected, parent.Edges, checked((mask ? 2 : 1) + patternTransparencyExtraDepth));
            parent.GraphState = 0;
        }
    }

    private void MarkTransparencyResourceValidated(Reference identity, long origin)
    {
        for (var node = transparencyResourceNodes; node is not null; node = node.Next)
        { budget.Work(1, origin); if (node.Identity == identity && (ReferenceEquals(node, currentTransparencyResource) || ReferenceEquals(node.Inherited, textResources))) { node.Processed = true; return; } }
    }

    private TransparencyResourceNode? EnterTransparencyResourceOrigin(long origin, bool asynchronous)
    {
        var previous = currentTransparencyResource;
        for (var node = transparencyResourceNodes; node is not null; node = node.Next)
        {
            budget.Work(1, origin);
            var found = asynchronous ? TryAsyncEntry(node.Identity.Object, out var entry) : index.TryGetValue(node.Identity.Object, out entry);
            if (found && entry.Generation == node.Identity.Generation && entry.Offset == origin
                && (ReferenceEquals(node, previous) || ReferenceEquals(node.Inherited, textResources))) { currentTransparencyResource = node; break; }
        }
        return previous;
    }

    private void ValidateQueuedTransparencyResources()
    {
        while (true)
        {
            TransparencyResourceNode? selected = null;
            for (var node = transparencyResourceNodes; node is not null; node = node.Next)
            { budget.Work(1); if (!node.Processed) { selected = node; break; } }
            if (selected is null) break;
            selected.Processed = true;
            if (formAppearanceContext is not null)
            {
                var formAdmission = AdmitFormAppearanceResource(selected.Identity, false);
                if (!formAdmission.IsCompleted) throw new InvalidOperationException("Synchronous form appearance admission suspended.");
                formAdmission.GetAwaiter().GetResult();
            }
            var previousNode = currentTransparencyResource;
            var previousProgram = textProgram; var previousResources = textResources; var previousRoot = rootTextResources;
            var previousExtract = extractCurrentPage; var previousMask = maskTextDepth;
            var previousCursor = objectCursor; var previousDecoder = liveTextDecoder;
            ContentLease? lease = null; Exception? primary = null;
            budget.Check(); budget.Storage(4608);
            try
            {
                currentTransparencyResource = selected; textProgram = null; extractCurrentPage = false;
                maskTextDepth = 1; textResources = rootTextResources = selected.Inherited;
                lease = new ContentLease(this, selected.Identity, form: true);
                if (lease.IsImage)
                {
                    if (selected.MaskSource) throw budget.Malformed();
                    lease.ContinueImage(); lease.Close(null, seal: true); lease = null;
                    continue;
                }
                lease.ContinueForm(); var definition = lease.Form!;
                if (selected.MaskSource && !definition.Transparency) throw budget.Malformed();
                textResources = rootTextResources = definition.Resources ?? selected.Inherited;
                var cursor = new TextFormCursor(this, lease);
                objectCursor = new ForwardObjectCursor(budget, lexer, lease.Start, 0, cursor, untilDecodedEnd: true);
                liveTextDecoder = new(cursor, lease.Start, previousDecoder);
                budget.Check(); budget.Storage(8192L + 96L * Math.Max(17, budget.Limits.MaxCompatibilityOperands));
                textProgram = new TextProgram(Math.Max(17, budget.Limits.MaxCompatibilityOperands)) { Compatibility = new CompatibilityTracking(budget), CTM = definition.Matrix, UncoloredPattern = definition.Uncolored };
                int structureNonordinaryBefore=structureNonordinaryResourceDepth;
                if(selected.MaskSource)structureNonordinaryResourceDepth++;
                try{ReadRawTextContent(selected.Identity, formRoot: true, transparencyRoot: definition.Transparency); FinishTextProgram();}
                finally{structureNonordinaryResourceDepth=structureNonordinaryBefore;}
                lease.Close(null, seal: true); lease = null;
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                try { lease?.Close(primary, seal: false); }
                finally
                {
                    lease = null; currentTransparencyResource = previousNode;
                    ClearSourceMarkerState(textProgram);
                    textProgram = previousProgram; textResources = previousResources; rootTextResources = previousRoot;
                    extractCurrentPage = previousExtract; maskTextDepth = previousMask;
                    objectCursor = previousCursor; liveTextDecoder = previousDecoder;
                    budget.ReleaseStorage(4608); RefreshLiveTextAllowances();
                }
            }
        }
        ValidateTransparencyResourceGraph();
    }

    private async ValueTask ValidateQueuedTransparencyResourcesAsync()
    {
        while (true)
        {
            TransparencyResourceNode? selected = null;
            for (var node = transparencyResourceNodes; node is not null; node = node.Next)
            { budget.Work(1); if (!node.Processed) { selected = node; break; } }
            if (selected is null) break;
            selected.Processed = true;
            if (formAppearanceContext is not null)
                await AdmitFormAppearanceResource(selected.Identity, true).ConfigureAwait(false);
            var previousNode = currentTransparencyResource; var previousProgram = textProgram;
            var previousExtract = extractCurrentPage; var previousMask = maskTextDepth;
            AsyncRawVectorLease? header = null; Exception? primary = null;
            budget.Check(); budget.Storage(1024);
            try
            {
                currentTransparencyResource = selected; textProgram = null; extractCurrentPage = false; maskTextDepth = 1;
                header = await ReadAsyncXObjectHeader(selected.Identity).ConfigureAwait(false);
                if (header.IsImage)
                {
                    if (selected.MaskSource) throw budget.Malformed();
                    await ReadAsyncImage(header, selected.Identity).ConfigureAwait(false); header = null;
                    continue;
                }
                await header.CloseAsync(true, null).ConfigureAwait(false); header = null;
                int structureNonordinaryBefore=structureNonordinaryResourceDepth;
                if(selected.MaskSource)structureNonordinaryResourceDepth++;
                try{await ReadAsyncTextProgram(selected.Identity, selected.Inherited, selected.Inherited, formRoot: true, requireGroup: selected.MaskSource).ConfigureAwait(false);}
                finally{structureNonordinaryResourceDepth=structureNonordinaryBefore;}
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                try { if (header is not null && !header.IsClosed) await header.CloseAsync(true, primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                finally
                {
                    header = null; currentTransparencyResource = previousNode;
                    try { ClearSourceMarkerState(textProgram); }
                    finally { textProgram?.ReleaseOperandBuffers(); textProgram = previousProgram; }
                    extractCurrentPage = previousExtract; maskTextDepth = previousMask; selected = null;
                    budget.ReleaseStorage(1024);
                }
            }
        }
        ValidateTransparencyResourceGraph();
    }

    private void ValidateTransparencyResourceGraph()
    {
        for (var root = transparencyResourceNodes; root is not null; root = root.Next)
        {
            budget.Work(1); if (root.GraphState == 2) continue;
            TransparencyResourceFrame? frame = null;
            try
            {
                Push(root, null, 1);
                while (frame is not null)
                {
                    budget.Work(1);
                    if (frame.Edge is not { } edge)
                    {
                        var longest = frame.Node.PatternTailDepth;
                        for (var child = frame.Node.Edges; child is not null; child = child.Next)
                        { budget.Work(1); longest = Math.Max(longest, checked(child.PatternDepth + child.Target.PatternLongest)); }
                        if (longest > budget.Limits.MaxPatternDepth) throw budget.Limit("MaxPatternDepth");
                        frame.Node.PatternLongest = longest; sourcePatternMaximumDepth = Math.Max(sourcePatternMaximumDepth, longest);
                        frame.Node.GraphState = 2; frame = frame.Parent; budget.ReleaseStorage(256); continue;
                    }
                    var parent = frame;
                    // The replacement frame coexists with its old immutable frame until publication.
                    budget.Check(); budget.Storage(256); frame = new(parent.Node, edge.Next, parent.Parent, parent.Depth); parent = null;
                    budget.ReleaseStorage(256);
                    if (edge.Target.GraphState == 1) throw budget.Malformed();
                    if (edge.Target.GraphState == 2) continue;
                    Push(edge.Target, frame, checked(frame.Depth + 1));
                }
            }
            finally { while (frame is not null) { frame = frame.Parent; budget.ReleaseStorage(256); } }

            void Push(TransparencyResourceNode node, TransparencyResourceFrame? parent, int depth)
            {
                budget.Work(1);
                if (depth > budget.Limits.MaxPatternDepth) throw budget.Limit("MaxPatternDepth");
                if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                budget.Check(); budget.Storage(256); frame = new(node, node.Edges, parent, depth); node.GraphState = 1;
            }
        }
    }
}
