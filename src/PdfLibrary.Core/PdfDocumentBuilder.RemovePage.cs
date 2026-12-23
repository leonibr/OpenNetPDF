using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class RemovedBatchPlan(CopiedPdfBatch batch)
    {
        internal readonly CopiedPdfBatch Batch = batch;
        internal CopiedPdfObject[] Objects = [];
        internal CopiedPdfFontUse[] Fonts = [];
        internal int Images, Masks;
        internal int TransparencyStates, TransparencyGroups, SoftMasks;
        internal CopiedPatternCounts PatternCounts;
        internal CopiedColorCounts ColorCounts;
        internal bool Keep;
        internal RemovedBatchPlan? Next;
    }

    private struct RemovalFrame
    {
        internal CopiedPdfValue Value;
        internal int Next;
    }

    private struct RemovalComparison
    {
        internal CopiedPdfValue Left, Right;
        internal int Next;
    }

    public void RemovePage(int pageIndex, CancellationToken cancellationToken = default)
        => RemovePageCore(pageIndex, PdfNavigationMissingTargetPolicy.Refuse, false, cancellationToken);

    public PdfNavigationEditReport RemovePage(int pageIndex, PdfNavigationRemovalOptions navigationOptions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(navigationOptions);
        return RemovePageCore(pageIndex, navigationOptions.MissingTargets, true, cancellationToken)!;
    }

    /// <summary>Atomically removes a page using the selected logical-structure and navigation policies.</summary>
    /// <remarks>Projection retains empty elements and metadata. It does not securely erase references to the removed page in human-readable metadata.</remarks>
    public PdfNavigationEditReport RemovePage(int pageIndex,PdfStructurePageRemovalMode structureMode,
        PdfNavigationRemovalOptions? navigationOptions=null,CancellationToken cancellationToken=default)
    {
        if(!Enum.IsDefined(structureMode))throw new ArgumentOutOfRangeException(nameof(structureMode));
        return RemovePageCore(pageIndex,navigationOptions?.MissingTargets??PdfNavigationMissingTargetPolicy.Refuse,true,cancellationToken,structureMode)!;
    }

    private PdfNavigationEditReport? RemovePageCore(int pageIndex, PdfNavigationMissingTargetPolicy policy, bool reportRequested, CancellationToken cancellationToken,
        PdfStructurePageRemovalMode structureMode=PdfStructurePageRemovalMode.RefuseAssociated)
    {
        const string operation = "RemovePage";
        EnterOperation(operation, AuthorizationAccess.Assembly); var started = Stopwatch.GetTimestamp();
        long work = 0, reserved = 0, retained = 0, released = 0;
        NavigationRemovalPlan? navigationPlan = null;
        FormLifecycle? formPlan=null;
        StructureProjectionRemovalPlan? structurePlan=null;
        StructureProjectionResourceRemovalPlan? structureResources=null;
        StructureProjectionOutputPlan? structureOutputs=null;
        PdfImage[] unusedImageAliases = [];
        PdfImage[]? imageRegistrations = null;
        try
        {
            ThrowIfDisposed(); Charge(1);
            var removed = PageAt(pageIndex);
            RequireGeneratedMarkupAppearanceGeometryCompatibility(Charge, operation, removed);
            if (removed.Content?.ArtifactDepth > 0)
                throw new InvalidOperationException("A page with an open artifact sequence cannot be removed.");
            VisitPageAnnotations(removed, formLifecycle?.Parts ?? [], (_, _, _) =>
                RequireAuthorization(AuthorizationAccess.Annotation, operation), Charge);
            if (formLifecycle is { } currentForms)
                foreach (var part in currentForms.Parts) foreach (var widget in part.Widgets)
                { Charge(1); if (ReferenceEquals(widget.Page, removed)) RequireAuthorization(AuthorizationAccess.General, operation); }
            if (structureMode == PdfStructurePageRemovalMode.ProjectRemainingPages && authoredStructure is not null)
                RequireAuthorization(AuthorizationAccess.General, operation);
            if(structureMode==PdfStructurePageRemovalMode.RefuseAssociated)RequireStructurePageRemoval(removed, Charge, operation);
            if (policy is < PdfNavigationMissingTargetPolicy.Refuse or > PdfNavigationMissingTargetPolicy.DropReferences)
                throw new ArgumentOutOfRangeException(nameof(policy));
            if (HasNavigation || reportRequested) navigationPlan = StageNavigationRemoval(removed, policy, Charge, Reserve, Release, operation);
            if(navigationPlan is not null&&structureMode==PdfStructurePageRemovalMode.RefuseAssociated)RequireStructureNavigationRetention(navigationPlan.Links,Charge,operation);
            var count = pageCount - 1;
            var inventoryStorage = ImportArrayStorage(count, 8);
            Reserve(inventoryStorage); Charge(count);
            var candidate = new Page[count];
            for (var i = 0; i < count; i++) { Charge(1); candidate[i] = pages[i < pageIndex ? i : i + 1]; }
            if(structureMode==PdfStructurePageRemovalMode.ProjectRemainingPages)
            {
                if(policy==PdfNavigationMissingTargetPolicy.DropReferences)
                {
                    using var guard=PatternOperation.Borrow(this,operation,Charge,Reserve,Release,()=>Charge(0));
                    var annotations=new AnnotationCandidate(this,guard);
                    foreach(var page in candidate)
                    {
                        Charge(1);var slots=CurrentAnnotationSlots(annotations,page);
                        for(int i=0;i<slots.Length;i++)
                        {
                            Charge(1);if(slots[i].Link is not { } link||KeepAnnotation(link.StructureIdentity??link))continue;
                            if((SnapshotAnnotation(annotations,slots,i).Flags&(PdfAnnotationFlags.Locked|PdfAnnotationFlags.LockedContents))!=0)
                                throw new InvalidOperationException("A surviving locked link cannot be removed by navigation projection.");
                        }
                    }
                }
                RequireStructureStreamPlacement(Charge,operation);
                structurePlan=StageStructureProjectionRemoval(removed,StructureResourceLimits.From(options),Reserve,Charge,()=>Charge(0),operation,KeepAnnotation);
                if(structurePlan is not null)
                {
                    structureResources=StageStructureProjectionResourceRemoval(candidate,structurePlan,Reserve,Release,Charge,operation);
                    structureOutputs=StageStructureProjectionOutput(structurePlan,candidate,StructureResourceLimits.From(options),Reserve,Release,Charge,()=>Charge(0),operation,
                        obj=>structureResources.ValueFor(obj),obj=>structureResources.OutputFor(obj));
                }
            }
            if(formLifecycle is not null)formPlan=StageFormLifecycle(formLifecycle.Parts,candidate,Reserve,Charge,operation,removed:removed);
            var painted = CollectRemovalPaintedClosure(candidate, Charge, Reserve, Release);
            bool hasLiveForm = false;
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            { Charge(1); if (batch.FormRoot is not null) hasLiveForm = true; }
            var registeredFonts = 0; var registeredImages = 0;
            for (var use = usedFonts; use is not null; use = use.Next) { Charge(1); registeredFonts++; }
            for (var use = usedImages; use is not null; use = use.Next) { Charge(1); registeredImages++; }
            Reserve(ImportArrayStorage(registeredFonts, 8)); Charge(registeredFonts);
            var fontUses = new FontUse[registeredFonts]; var fontCount = 0;
            Reserve(ImportArrayStorage(registeredImages, 8)); Charge(registeredImages);
            var imageUses = new ImageUse[registeredImages]; var imageCount = 0; var imageObjects = 0;
            for (var use = usedFonts; use is not null; use = use.Next)
            {
                Charge(1); var found = false;
                if (hasLiveForm) foreach(var pin in authoredFormFontUses){Charge(1);if(ReferenceEquals(pin,use))found=true;}
                if (!found) found = RemovalPaintUsesFont(painted.Objects, painted.Count, use, Charge);
                foreach (var page in candidate)
                {
                    Charge(1);
                    for (var entry = page.Fonts; entry is not null; entry = entry.Next)
                    { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                    if (found) break;
                }
                for (var group = transparencyGroups; !found && group is not null; group = group.Next)
                for (var entry = group.Fonts; entry is not null; entry = entry.Next)
                { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                for (var pattern = patterns; !found && pattern is not null; pattern = pattern.Next)
                for (var entry = pattern.Fonts; entry is not null; entry = entry.Next)
                { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                if (found) fontUses[fontCount++] = use; else released += 256;
            }
            for (var use = usedImages; use is not null; use = use.Next)
            {
                Charge(1); var found = AnnotationClosureUsesImage(painted.Objects,painted.Count,use.Image,Charge);
                foreach (var page in candidate)
                {
                    Charge(1);
                    for (var entry = page.Images; entry is not null; entry = entry.Next)
                    { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                    if (found) break;
                }
                for (var group = transparencyGroups; !found && group is not null; group = group.Next)
                for (var entry = group.Images; entry is not null; entry = entry.Next)
                { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                for (var pattern = patterns; !found && pattern is not null; pattern = pattern.Next)
                for (var entry = pattern.Images; entry is not null; entry = entry.Next)
                { Charge(1); if (ReferenceEquals(entry.Use, use)) { found = true; break; } }
                if (found) { imageUses[imageCount++] = use; imageObjects = checked(imageObjects + use.Image.ObjectCount); }
                else released += 256;
            }

            Reserve(ImportArrayStorage(CopiedEmitFrameCapacity, 16)); Charge(CopiedEmitFrameCapacity);
            var frames = new RemovalFrame[CopiedEmitFrameCapacity];
            Reserve(ImportArrayStorage(CopiedEmitFrameCapacity, 24)); Charge(CopiedEmitFrameCapacity);
            var comparison = new RemovalComparison[CopiedEmitFrameCapacity];
            RemovedBatchPlan? first = null, last = null; var batchCount = 0;
            var copiedObjects = 0; var copiedFonts = 0; var copiedImages = 0;
            var copiedStates = 0; var copiedGroups = 0; var copiedMasks = 0;
            var retainedPatterns = 0; var retainedShadings = 0; var retainedFunctions = 0; long retainedPatternData = 0;
            var retainedColorSpaces = 0; var retainedProfiles = 0; var retainedDevices = 0; long retainedColorData = 0;
            unusedImageAliases = StageUnusedImageEditAliases(candidate, Charge, Reserve, out int unusedImageAliasCount,painted.Objects,painted.Count);
            for (int i = 0; i < unusedImageAliasCount; i++)
            { Charge(1); released = checked(released + unusedImageAliases[i].ContentEditBindingStorage); }
            if (unusedImageAliasCount != 0)
            {
                imageRegistrations = StageImageEditRegistrations(unusedImageAliases, unusedImageAliasCount, Charge, Reserve, out long registrationStorage);
                retained = checked(retained + registrationStorage);
                released = checked(released + ArrayStorage(images.Length, IntPtr.Size) + unusedImageAliasCount * ImageStorage);
            }
            long unusedImageAliasStorage = ImportArrayStorage(unusedImageAliases.Length, IntPtr.Size);
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            {
                Charge(1); Reserve(128); batchCount++;
                var plan = new RemovedBatchPlan(batch);
                if (last is null) first = plan; else last.Next = plan;
                last = plan;
                var scratch = checked(ImportArrayStorage(batch.Objects.Length, 1)
                    + ImportArrayStorage(batch.Objects.Length, 4) + ImportArrayStorage(batch.Fonts.Length, 1));
                Reserve(scratch); Charge(batch.Objects.Length * 2L + batch.Fonts.Length);
                var reachable = new bool[batch.Objects.Length];
                var pending = new int[batch.Objects.Length]; var pendingCount = 0;
                var liveFonts = new bool[batch.Fonts.Length];
                for (int i = 0; i < batch.Objects.Length; i++)
                {
                    Charge(1); if (!RemovalPaintContains(painted.Objects, painted.Count, batch.Objects[i], Charge)) continue;
                    plan.Keep = true; reachable[i] = true; pending[pendingCount++] = i;
                }
                if(batch.FormRoot is { } formRoot){plan.Keep=true;Visit(formRoot);}
                if (batch.OptionalCatalog is { } optionalCatalog)
                {
                    plan.Keep = true; Visit(optionalCatalog);
                    foreach (var value in batch.OptionalGroups) { Charge(1); Visit(value); }
                    foreach (var value in batch.OptionalMemberships) { Charge(1); Visit(value); }
                }
                for (var intent = outputIntents; intent is not null; intent = intent.Next)
                {
                    Charge(1); if (!ReferenceEquals(intent.CopiedBatch, batch)) continue;
                    plan.Keep = true; Visit(intent.Native!);
                }
                foreach (var page in candidate)
                {
                    Charge(1);
                    if (page.Copied is not { } copied || !ReferenceEquals(copied.Batch, batch)) continue;
                    plan.Keep = true;
                    Visit(structureResources?.ResourcesFor(page)??copied.Resources); Visit(copied.Contents);
                    if (page.Geometry?.ImportedTransparencyGroup is { } group) Visit(group);
                }
                foreach (var page in candidate)
                {
                    Charge(1);
                    for (var entry = page.Images; entry is not null; entry = entry.Next)
                    {
                        Charge(1);
                        if (entry.Use.Image.OptionalContentIdentity is not NativeImageOptionalBinding binding) continue;
                        var target = binding.Reference.Target ?? throw new InvalidOperationException("Unbound native image membership.");
                        if ((uint)target.Index >= (uint)batch.Objects.Length || !ReferenceEquals(batch.Objects[target.Index], target)) continue;
                        plan.Keep = true; Visit(binding.Reference);
                    }
                }
                for (var links = navigationPlan is null ? navigationLinks : navigationPlan.Links; links is not null; links = links.Next)
                {
                    Charge(1); if (ReferenceEquals(links.Page, removed)) continue;
                    foreach (var link in links.Links)
                    { Charge(1); if (link.Native is { } native && ReferenceEquals(link.Batch, batch)) { plan.Keep = true; Visit(native); } }
                }
                for (var i = 0; i < pendingCount; i++) { Charge(1); Visit(CandidateValue(batch.Objects[pending[i]])); }
                var liveCount = 0; var liveFontCount = 0;
                for (var i = 0; i < reachable.Length; i++) { Charge(1); if (reachable[i]) liveCount++; }
                for (var i = 0; i < liveFonts.Length; i++) { Charge(1); if (liveFonts[i]) liveFontCount++; }
                if (plan.Keep)
                {
                    var storage = checked(ImportArrayStorage(liveCount, 8) + ImportArrayStorage(liveFontCount, 16));
                    Reserve(storage); retained += storage; Charge(liveCount + (long)liveFontCount);
                    plan.Objects = new CopiedPdfObject[liveCount]; plan.Fonts = new CopiedPdfFontUse[liveFontCount];
                    for (int i = 0, at = 0; i < reachable.Length; i++)
                    {
                        Charge(1); if (!reachable[i]) continue;
                        var obj = batch.Objects[i]; plan.Objects[at++] = obj;
                        if (obj.BaseImage) plan.Images++;
                        if (obj.MaskImage) plan.Masks++;
                    }
                    for (int i = 0, at = 0; i < liveFonts.Length; i++)
                    { Charge(1); if (liveFonts[i]) plan.Fonts[at++] = batch.Fonts[i]; }
                    copiedObjects = checked(copiedObjects + liveCount);
                    copiedFonts = checked(copiedFonts + liveFontCount);
                    copiedImages = checked(copiedImages + plan.Images);
                    StageRemovedTransparency(plan, candidate, Charge, Reserve, Release);
                    var scopeCount = 0;
                    foreach (var page in candidate) { Charge(1); if (page.Copied is { } source && ReferenceEquals(source.Batch, batch)) scopeCount++; }
                    var scopesStorage = ImportArrayStorage(scopeCount, IntPtr.Size); Reserve(scopesStorage); Charge(scopeCount);
                    var patternScopes = new CopiedPdfValue[scopeCount]; var scopeAt = 0;
                    foreach (var page in candidate) { Charge(1); if (page.Copied is { } source && ReferenceEquals(source.Batch, batch)) patternScopes[scopeAt++] = source.Resources; }
                    plan.PatternCounts = CountCopiedPatterns(plan.Objects, patternScopes, Charge, Reserve, Release, false, operation);
                    var sourceDeviceMask = 0;
                    foreach (var page in candidate)
                    { Charge(1); if (page.Copied is { } source && ReferenceEquals(source.Batch, batch)) sourceDeviceMask |= source.ColorDeviceMask; }
                    plan.ColorCounts = CountCopiedColors(plan.Objects, patternScopes, Charge, Reserve, Release, false, operation, sourceDeviceMask, batch.OutputIntentSnapshotBytes);
                    retainedColorSpaces = checked(retainedColorSpaces + plan.ColorCounts.Spaces);
                    retainedProfiles = checked(retainedProfiles + plan.ColorCounts.Profiles); retainedDevices |= plan.ColorCounts.Devices;
                    retainedColorData = checked(retainedColorData + plan.ColorCounts.Data);
                    Charge(scopeCount); Array.Clear(patternScopes); patternScopes = []; Release(scopesStorage);
                    retainedPatterns = checked(retainedPatterns + plan.PatternCounts.Patterns); retainedShadings = checked(retainedShadings + plan.PatternCounts.Shadings);
                    retainedFunctions = checked(retainedFunctions + plan.PatternCounts.Functions); retainedPatternData = checked(retainedPatternData + plan.PatternCounts.Data);
                    copiedStates = checked(copiedStates + plan.TransparencyStates);
                    copiedGroups = checked(copiedGroups + plan.TransparencyGroups);
                    copiedMasks = checked(copiedMasks + plan.SoftMasks);
                }
                else if(!AnnotationOwnsBatch(batch,Charge)) released += 128;
                released = checked(released + ImportArrayStorage(batch.Objects.Length, 8) + ImportArrayStorage(batch.Fonts.Length, 16));
                for (var i = 0; i < reachable.Length; i++)
                {
                    Charge(1);
                    if (!reachable[i])
                    {
                        // Authored annotation generations own their payload and header
                        // independently; the complete staged union below refunds each once.
                        if(AnnotationOwnsObject(batch.Objects[i],Charge))continue;
                        released += 128 + batch.Objects[i].ContentEditStorage;
                        if (!batch.Objects[i].ContentEditOwnsNumericStorage&&!AnnotationOwnsPayload(batch.Objects[i].Value,Charge))
                            released = checked(released + CopiedNumericStorage(batch.Objects[i].Value, frames, Charge));
                        if (batch.Objects[i].Stream is { } bytes&&!AnnotationOwnsPayload(bytes,Charge)) released += ImportArrayStorage(bytes.Length, 1);
                    }
                }
                // Only scratch is released here; the candidate graph remains reserved until publication.
                reachable = []; pending = []; liveFonts = [];
                liveStorage -= scratch; reserved -= scratch;

                void Visit(CopiedPdfValue root)
                {
                    var depth = 1; frames[0] = new() { Value = root };
                    try
                    {
                        while (depth != 0)
                        {
                            Charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                            if (frame.Next == 0)
                            {
                                for (var f = 0; f < liveFonts.Length; f++)
                                { Charge(1); if (!liveFonts[f] && SameValue(value, batch.Fonts[f].Font, comparison, Charge)) liveFonts[f] = true; }
                                if (value.Kind == CopiedPdfKind.Reference)
                                {
                                    var target = value.Target ?? throw new InvalidOperationException("Unbound copied reference.");
                                    int index = target.Index;
                                    if ((uint)index >= (uint)reachable.Length || !ReferenceEquals(batch.Objects[index], target))
                                    {
                                        if (!RemovalPaintContains(painted.Objects, painted.Count, target, Charge))
                                            throw new InvalidOperationException("Copied reference crosses its batch.");
                                        index = -1;
                                        for (int i = 0; i < batch.Objects.Length; i++)
                                        { Charge(1); if (ReferenceEquals(batch.Objects[i], target)) { index = i; break; } }
                                        // The typed painted closure has already been seeded under
                                        // every actual owner, including a shared cross-batch proxy.
                                        if (index < 0) { frames[--depth] = default; continue; }
                                    }
                                    if (!reachable[index]) { reachable[index] = true; pending[pendingCount++] = index; }
                                }
                            }
                            CopiedPdfValue? child = value.Kind switch
                            {
                                CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                                CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                                _ => null
                            };
                            if (child is null) { frames[--depth] = default; continue; }
                            if (depth == frames.Length) throw new InvalidOperationException("Copied direct depth exceeds its admitted profile.");
                            frames[depth++] = new() { Value = child };
                        }
                    }
                    finally { if (depth > 0) Array.Clear(frames, 0, depth); }
                }
            }

            if (removed.Copied is { } removedCopy)
            {
                var shared = false;
                foreach (var page in candidate)
                { Charge(1); if (ReferenceEquals(page.Copied?.Resources, removedCopy.Resources)) { shared = true; break; } }
                if (!shared) released = checked(released + CopiedNumericStorage(removedCopy.Resources, frames, Charge));
            }
            var contentPages = 0; var geometryPages = 0; var scaledPages = 0; var stampedPages = 0; var scaledStampedPages = 0;
            foreach (var page in candidate)
            { Charge(1); if (page.Content is not null) contentPages++; if (page.Geometry is not null) geometryPages++; if (page.HasScale) scaledPages++; if (page.Stamps is not null) { stampedPages++; if (page.HasScale) scaledStampedPages++; } }
            released = checked(released + PageStorage + pageInventoryStorage + (removed.Geometry is null ? 0 : 768)
                + (removed.Copied is null ? 0 : 128) + (removed.HasScale ? 128 : 0));
            for (var entry = removed.Fonts; entry is not null; entry = entry.Next)
            { Charge(1); released += entry.Use.Shaped ? 512 : 256; }
            for (var entry = removed.Images; entry is not null; entry = entry.Next) { Charge(1); released += 256; }
            var removedParagraphs = 0;
            for (var stamp = removed.Stamps; stamp is not null; stamp = stamp.Next)
            {
                Charge(1); released += StampStorage + ArrayStorage(stamp.Codes.Length, 2) + stamp.EditStorage;
                // A shaped stamp and its TextRun share the same GID/code array.
                // Release that array only above, alongside the stamp itself.
                if (stamp.ShapedRun?.Shaped is { } shaped)
                    released += 512 + ArrayStorage(shaped.LogicalText.Length + 1, 2)
                        + ArrayStorage(shaped.Glyphs.Length, Unsafe.SizeOf<PdfShapedGlyph>());
                if (stamp.Paragraph is { } paragraph)
                { released += paragraph.Storage; removedParagraphs++; }
            }
            if (removed.Content is { } content)
            {
                released += 512;
                for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                {
                    Charge(1); released += 8192;
                    for (var i = 0; i < chunk.Count; i++)
                    {
                        Charge(1);
                        if (chunk.Commands[i].OptionalContent is { } optionalBinding
                            && !PreviousOptionalBinding(content, chunk, i, optionalBinding, Charge)) released += 512;
                        if (chunk.Commands[i].Operator is VectorOperator.FillPattern or VectorOperator.StrokePattern or VectorOperator.Shading or VectorOperator.FillColor or VectorOperator.StrokeColor) released += 256;
                        if (chunk.Commands[i].ColorComponents is { } components) released = checked(released + ImportArrayStorage(components.Length, sizeof(decimal)));
                        if (chunk.Commands[i].Paragraph is { } paragraph)
                        { released += paragraph.Storage; removedParagraphs++; }
                        if (chunk.Commands[i].Text is not { } run) continue;
                        released += ArrayStorage(run.Codes.Length, 2) + run.EditStorage;
                        if (run.Shaped is { } shaped)
                            released += 512 + ArrayStorage(shaped.LogicalText.Length + 1, 2)
                                + ArrayStorage(shaped.Glyphs.Length, Unsafe.SizeOf<PdfShapedGlyph>());
                        else released += 128;
                    }
                }
            }
            var annotationRetirement=StageAnnotationRegistryRemoval(first,candidate,Reserve,Release,Charge);
            released=checked(released+annotationRetirement.Released);
            var retainedOptionalInline = CountRetainedOptionalInline(candidate, first, Charge, Reserve, Release);
            Charge(painted.Objects.Length); Array.Clear(painted.Objects); Release(painted.Storage);
            long nextOptionalNodes = checked(optionalContentNodes - optionalInlineNodes + retainedOptionalInline.Nodes);
            long nextOptionalText = checked(optionalContentTextBytes - optionalInlineTextBytes + retainedOptionalInline.TextBytes);
            // Charge all nonthrowing commit loops before changing any existing node or handle.
            var plaintext=StagePlaintextRetirement(Reserve,Release,Charge,candidatePages:candidate,
                valueFor:obj=>formPlan?.ValueFor(obj,Charge)??obj.Value,
                outputFor:obj=>{if(formPlan is not null)foreach(var item in formPlan.Outputs){Charge(1);if(ReferenceEquals(item.Object,obj))return item.Output;}return obj.FormOutputValue;},
                formRootFor:batch=>{if(formPlan is null)return batch.FormRoot;foreach(var part in formPlan.Parts){Charge(1);if(ReferenceEquals(part.Batch,batch))return batch.FormRoot;}return null;});
            retained+=plaintext?.Storage??0;
            Charge(count + 2L * usedFontCount + 2L * usedImageCount + copiedObjectCount + 4L * batchCount + 4);
            Charge(unusedImageAliasCount + (long)unusedImageAliases.Length);
            annotationRetirement.Apply();retained+=annotationRetirement.Storage;
            if(structureResources is not null){structureResources.Apply();retained+=structureResources.Storage;structureResources.Clear();structureResources=null;}
            if(structureOutputs is not null){structureOutputs.Apply();retained+=structureOutputs.Storage;structureOutputs.Clear();structureOutputs=null;}
            if(structurePlan is not null){structurePlan.Apply();InvalidateStructureAuthoringClaim();retained+=structurePlan.Storage;structurePlan.Clear();structurePlan=null;}
            if(formPlan is not null){PublishFormLifecycle(formPlan);retained+=formPlan.Storage;formPlan=null;}
            for (var use = usedFonts; use is not null;) { var next = use.Next; use.Next = null; use = next; }
            for (var use = usedImages; use is not null;) { var next = use.Next; use.Next = null; use = next; }
            for (var i = 0; i < fontCount; i++) { fontUses[i].Id = i + 1; if (i > 0) fontUses[i - 1].Next = fontUses[i]; }
            for (var i = 0; i < imageCount; i++) { imageUses[i].Id = i + 1; if (i > 0) imageUses[i - 1].Next = imageUses[i]; }
            usedFonts = fontCount == 0 ? null : fontUses[0]; lastUsedFont = fontCount == 0 ? null : fontUses[fontCount - 1];
            if (!hasLiveForm) authoredFormFontUses = []; // Surviving paint has independent exact uses above.
            usedImages = imageCount == 0 ? null : imageUses[0]; lastUsedImage = imageCount == 0 ? null : imageUses[imageCount - 1];
            usedFontObjectCount = 0;
            for (var i = 0; i < fontCount; i++) usedFontObjectCount += FontObjectCount(fontUses[i].Font);
            usedFontCount = fontCount; usedImageCount = imageCount; usedImageObjectCount = imageObjects;
            if (imageRegistrations is not null) { images = imageRegistrations; imageRegistrations = null; }
            for (int i = 0; i < unusedImageAliasCount; i++) unusedImageAliases[i].Release();
            Array.Clear(unusedImageAliases); unusedImageAliases = [];
            Release(unusedImageAliasStorage);
            copiedBatches = lastCopiedBatch = null;
            for (var plan = first; plan is not null; plan = plan.Next)
            {
                var batch = plan.Batch; batch.Next = null;
                batch.Objects = plan.Objects; batch.Fonts = plan.Fonts;
                batch.BaseImageCount = plan.Images; batch.MaskImageCount = plan.Masks;
                batch.Patterns = plan.PatternCounts.Patterns; batch.Shadings = plan.PatternCounts.Shadings; batch.Functions = plan.PatternCounts.Functions; batch.PatternDataBytes = plan.PatternCounts.Data;
                batch.ColorSpaces = plan.ColorCounts.Spaces; batch.IccProfiles = plan.ColorCounts.Profiles; batch.ColorDataBytes = plan.ColorCounts.Data; batch.ColorDeviceMask = plan.ColorCounts.Devices;
                batch.TransparencyStates = plan.TransparencyStates;
                batch.TransparencyGroups = plan.TransparencyGroups; batch.SoftMasks = plan.SoftMasks;
                if (!plan.Keep) continue;
                for (var i = 0; i < batch.Objects.Length; i++) batch.Objects[i].Index = i;
                if (lastCopiedBatch is null) copiedBatches = batch; else lastCopiedBatch.Next = batch;
                lastCopiedBatch = batch;
            }
            copiedObjectCount = copiedObjects; copiedFontCount = copiedFonts; copiedImageCount = copiedImages;
            copiedPatternCount = retainedPatterns; copiedShadingCount = retainedShadings; copiedFunctionCount = retainedFunctions; copiedPatternDataBytes = retainedPatternData;
            copiedColorSpaceCount = retainedColorSpaces; copiedIccProfileCount = retainedProfiles; copiedColorDataBytes = retainedColorData; copiedColorDeviceMask = retainedDevices;
            copiedTransparencyStates = copiedStates; copiedTransparencyGroups = copiedGroups; copiedSoftMasks = copiedMasks;
            optionalInlineNodes = retainedOptionalInline.Nodes; optionalInlineTextBytes = retainedOptionalInline.TextBytes;
            optionalContentNodes = nextOptionalNodes; optionalContentTextBytes = nextOptionalText;
            if (removed.DefaultColors is not null) { removed.DefaultColors = null; released += 256; }
            removed.Index = -1; removed.Content = null; removed.Fonts = null; removed.Images = null;
            removed.BlendingColorSpaceHandle = null;
            paragraphCommandCount -= removedParagraphs;
            removed.Copied = null; removed.Geometry = null; removed.Scale = PageScale.Identity;
            removed.Stamps = removed.LastStamp = null; removed.StampCount = 0; removed.ShapedStampCommands = 0;
            for (var i = 0; i < count; i++) candidate[i].Index = i;
            pages = candidate; pageCount = count; pageInventoryStorage = inventoryStorage;
            if(structureMode==PdfStructurePageRemovalMode.RefuseAssociated)PublishStructurePageRemoval(removed);
            contentPageCount = contentPages; geometryPageCount = geometryPages; scaledPageCount = scaledPages;
            stampedPageCount = stampedPages; scaledStampedPageCount = scaledStampedPages;
            PdfNavigationEditReport? report = null;
            if (navigationPlan is { } navigation)
            {
                navigationNames = navigation.Names; navigationBookmarks = navigation.Bookmarks; navigationLabels = navigation.Labels; navigationLinks = navigation.Links;
                navigationNodes = navigation.Nodes; navigationText = navigation.TextBytes;
                navigationNameStorage = navigation.NameStorage; navigationNameNodes = navigation.NameNodes; navigationNameText = navigation.NameText;
                navigationBookmarkStorage = navigation.BookmarkStorage; navigationBookmarkNodes = navigation.BookmarkNodes; navigationBookmarkText = navigation.BookmarkText;
                navigationLabelStorage = navigation.LabelStorage; navigationLabelNodes = navigation.LabelNodes; navigationLabelText = navigation.LabelText;
                retained += navigation.Storage; released += navigation.ReplacedStorage; report = navigation.Report;
                navigation.Clear(); navigationPlan = null;
            }
            retained += inventoryStorage;
            reserved -= retained; liveStorage -= released;
            plaintext?.Apply();
            return report;
        }
        finally { imageRegistrations = null; Array.Clear(unusedImageAliases); unusedImageAliases = []; structureOutputs?.Clear();structureResources?.Clear();structurePlan?.Clear();navigationPlan?.Clear(); navigationPlan = null; liveStorage -= reserved; ExitOperation(); }

        bool KeepAnnotation(object target)
        {
            Charge(1);if(target is not NavigationLink)return true;
            for(var group=navigationPlan is null?navigationLinks:navigationPlan.Links;group is not null;group=group.Next)
                foreach(var link in group.Links){Charge(1);if(ReferenceEquals(link.StructureIdentity??link,target))return true;}
            return false;
        }
        CopiedPdfValue CandidateValue(CopiedPdfObject obj)
        {
            var form=formPlan?.ValueFor(obj,Charge)??obj.Value;if(!ReferenceEquals(form,obj.Value))return form;
            var output=structureOutputs?.ValueFor(obj,Charge)??obj.Value;if(!ReferenceEquals(output,obj.Value))return output;
            return structureResources?.ValueFor(obj)??obj.Value;
        }

        void Charge(long amount) => EditBoundary(operation, cancellationToken, started, ref work, amount);
        void Reserve(long amount)
        {
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation);
            liveStorage += amount; reserved += amount;
        }
        void Release(long amount) { liveStorage -= amount; reserved -= amount; }
    }

    // Direct font dictionaries can have independently cloned value trees. Compare
    // those bounded trees while keeping indirect identity exact, without following it.
    private static bool SameValue(CopiedPdfValue left, CopiedPdfValue right,
        RemovalComparison[] frames, Action<long> charge)
    {
        var depth = 1; frames[0] = new() { Left = left, Right = right };
        try
        {
            while (depth != 0)
            {
                charge(1); ref var frame = ref frames[depth - 1]; var a = frame.Left; var b = frame.Right;
                if (ReferenceEquals(a, b)) { frames[--depth] = default; continue; }
                if (frame.Next == 0)
                {
                    if (a.Kind != b.Kind || a.Integer != b.Integer || a.Real != b.Real
                        || !ReferenceEquals(a.Target, b.Target) || a.Bytes.Length != b.Bytes.Length
                        || a.Items.Length != b.Items.Length || a.Entries.Length != b.Entries.Length) return false;
                    for (var i = 0; i < a.Bytes.Length; i++) { charge(1); if (a.Bytes[i] != b.Bytes[i]) return false; }
                }
                CopiedPdfValue? ac = null, bc = null;
                if (a.Kind == CopiedPdfKind.Array && frame.Next < a.Items.Length)
                { ac = a.Items[frame.Next]; bc = b.Items[frame.Next++]; }
                else if (a.Kind == CopiedPdfKind.Dictionary && frame.Next < a.Entries.Length)
                {
                    var ae = a.Entries[frame.Next]; var be = b.Entries[frame.Next++];
                    if (ae.Name.Length != be.Name.Length) return false;
                    for (var i = 0; i < ae.Name.Length; i++) { charge(1); if (ae.Name[i] != be.Name[i]) return false; }
                    ac = ae.Value; bc = be.Value;
                }
                if (ac is null) { frames[--depth] = default; continue; }
                if (depth == frames.Length) throw new InvalidOperationException("Copied direct depth exceeds its admitted profile.");
                frames[depth++] = new() { Left = ac, Right = bc! };
            }
            return true;
        }
        finally { if (depth > 0) Array.Clear(frames, 0, depth); }
    }
}
