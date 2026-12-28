namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfException UnsupportedAsyncContent(long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-010", sourceOffset: offset);
    private Reference MakeAsyncGlyphReference(long number, int generation, long origin)
    { budget.Storage(32, origin); return new(number, generation); }

    // One private iterative page/Form driver. No public result is published here.
    private async ValueTask ReadAsyncTextProgram(Value contents, Dictionary? resources, Dictionary? rootResources = null, bool formRoot = false, bool requireGroup = false)
    {
        budget.Storage(512);
        AsyncReplayDispatcher? dispatcher = null;
        AsyncReplayDispatcher.AsyncReplayBody? body = null;
        AsyncObjectTokens? tokens = null;
        var adapterReserved = false; var provenanceReserved = false;
        Exception? primary = null;
        TextProgram? state = null;
        AsyncTextFormFrame?[] forms = [];
        Reference?[] activeForms = [];
        var formDepth = 0;
        var rootTransparency = false;
        var rootScope = rootResources ?? resources;
        try
        {
            if (textProgram is null)
            {
                var capacity = Math.Max(17, budget.Limits.MaxCompatibilityOperands);
                budget.Storage(8192L + 96L * capacity);
                var compatibility = new CompatibilityTracking(budget);
                textProgram = new TextProgram(capacity, pooledOperands: capacity <= 1024) { Compatibility = compatibility };
            }
            state = textProgram;
            state.StructureStream = formRoot ? contents as Reference : null;
            state.StructureExecution = !formRoot && structureWitnessPage is not null;
            BeginSourceStructureProgram(state,contents as Reference,formRoot);
            if (!formRoot) contents = await ReadContentsRootAsync(contents).ConfigureAwait(false);
            _ = InlineSourceProgram(state, contents, formRoot);
            dispatcher = CreateAsyncReplayDispatcher(); body = dispatcher.Open(contents, formMode: formRoot);
            var origin = contents is Reference reference && TryAsyncEntry(reference.Object, out var entry) ? entry.Offset : 0;
            if (formRoot)
            {
                origin = await body.PrepareSingleAsync().ConfigureAwait(false);
                var definition = body.PreparedForm ?? throw budget.Malformed(origin);
                if (requireGroup && !definition.Transparency) throw budget.Malformed(origin);
                resources = definition.Resources ?? resources;
                rootTransparency = definition.Transparency;
                state.CTM = definition.Matrix; state.UncoloredPattern = definition.Uncolored;
                if(contents is Reference captureRoot&&captureRoot==renderingTilingCaptureRoot)state.CTM=TextMatrix.Identity;
                else if(contents is Reference maskRoot&&maskRoot==renderingLayerMaskRoot)state.CTM=renderingLayerMaskMatrix;
                else if(contents is Reference appearanceRoot&&appearanceRoot==renderingAppearanceRoot)state.CTM=renderingAppearanceMatrix;
            }
            budget.Storage(4096, origin); adapterReserved = true;
            budget.Storage(384, origin); provenanceReserved = true;
            tokens = new AsyncObjectTokens(budget, body, origin, contentProvenance: true);
            var rawOperands = new bool[Math.Max(17, budget.Limits.MaxCompatibilityOperands)];
        var operands = state.Operands; var count = state.OperandCount; var operators = state.Operators; var inside = state.Inside;
        var selected = state.Selected; var font = state.Font;
        var size = state.Size; var matrix = state.Matrix; var renderingMode = state.RenderingMode;
        var characterSpacing = state.CharacterSpacing; var wordSpacing = state.WordSpacing;
        var horizontalScale = state.HorizontalScale; var rise = state.Rise;
        var lineMatrix = state.LineMatrix; var leading = state.Leading;
        var ctm = state.CTM;
        var transparency = state.Transparency;
        var transparencyDepth = rootTransparency ? 1 : 0;
        if (rootTransparency)
        {
            if (transparencyInvocations >= budget.Limits.MaxTransparencyInvocations) throw budget.Limit("MaxTransparencyInvocations", origin);
            transparencyInvocations++;
            transparency = transparency.EnterGroup();
        }
        var baseGraphicsDepth = 0;
        while (true)
        {
            if (tokens is null) throw new InvalidOperationException("The active text program has no token reader.");
            var token = await tokens.NextAsync().ConfigureAwait(false);
            if (token.Text.Length == 0)
            {
                if (formDepth == 0) break;
                FinishSourceMarkerProgram(state, formDepth, token.Offset);
                if (state.ActualText is not null && state.ActualTextFormDepth == formDepth) throw budget.Malformed(token.Offset);
                budget.Storage(512);
                AsyncTextFormFrame? returned = null;
                try
                {
                    if (inside || count != 0 || state.GraphicsDepth != baseGraphicsDepth || state.HasPath || state.PendingClip)
                        throw budget.Malformed();
                    state.Compatibility.ExitForm(forms[formDepth - 1]!.ParentCompatibilityDepth);
                    tokens.Clear(); tokens = null; body = null;
                    if (provenanceReserved) { provenanceReserved = false; budget.ReleaseStorage(384); }
                    if (adapterReserved) { adapterReserved = false; budget.ReleaseStorage(4096); }
                    await dispatcher.CompleteActiveAsync().ConfigureAwait(false);
                    returned = forms[--formDepth]!; forms[formDepth] = null; activeForms[formDepth] = null;
                    redactionFormInvocation = returned.ParentRedactionFormInvocation;
                    state.StructureStream = formDepth == 0 ? (formRoot ? contents as Reference : null) : activeForms[formDepth - 1];
                    InlineSourceExitForm(state);
                    AssetExitForm(formDepth);
                    tokens = returned.Parent; returned.Parent = null;
                    adapterReserved = provenanceReserved = true;
                    RenderingExitForm();
                    if (returned.MaskSource) maskTextDepth--;
                    if (returned.TransparencyGroup) transparencyDepth--;
                    MarkTransparencyResourceValidated(returned.Identity!, token.Offset);
                    var graphics = returned.Graphics;
                    selected = graphics.Selected; font = graphics.Font; size = graphics.Size;
                    characterSpacing = graphics.CharacterSpacing; wordSpacing = graphics.WordSpacing;
                    horizontalScale = graphics.HorizontalScale; rise = graphics.Rise; leading = graphics.Leading;
                    renderingMode = graphics.RenderingMode; ctm = graphics.CTM; transparency = graphics.Transparency; state.PatternPaint = graphics.PatternPaint;
                    matrix = returned.Matrix; lineMatrix = returned.LineMatrix;
                    baseGraphicsDepth = returned.ParentBaseDepth;
                    state.HasPath = returned.ParentPath; state.PendingClip = returned.ParentClip; inside = returned.ParentInside;
                    resources = returned.Resources; state.UncoloredPattern = returned.ParentUncolored; state.UncoloredMask = returned.ParentUncoloredMask;
                    state.OptionalObjectVisible = returned.ParentOptionalVisible;
                    await dispatcher.ResumeAsync().ConfigureAwait(false);
                }
                finally { returned?.Clear(); returned = null; budget.ReleaseStorage(512); }
                continue;
            }
            budget.Work(1, token.Offset);
            if (token.Text.StartsWith('/') || token.Text is "(" or "<" or "[" or "<<" or "true" or "false" or "null" || token.Text[0] is >= '0' and <= '9' or '+' or '-' or '.')
            {
                if (count >= budget.Limits.MaxCompatibilityOperands && state.Compatibility.Depth > 0) throw budget.Limit("MaxCompatibilityOperands", token.Offset);
                if (count == state.OperandCapacity) throw budget.Malformed(token.Offset);
                state.Sources[count] = tokens.TokenStamp.Reference;
                state.SourceAnchors[count] = token.Offset;
                state.OperandTokens[count] = token;
                rawOperands[count] = tokens.TokenHasRawOffsets;
                if (IsContentNumber(token)) operands[count] = null;
                else { tokens.Push(token); operands[count] = await ReadValueAsync(0, tokens).ConfigureAwait(false); }
                count++; continue;
            }
            if (operators >= budget.Limits.MaxContentOperatorsPerPage) throw budget.Limit("MaxContentOperatorsPerPage", token.Offset);
            operators++;
            annotationCommandObserver?.Invoke(1);
            InlineSourceOperator(state, operands, count, token.Text, resources);
            AssetCompatibilityOperator(state, token.Text, token.Offset);
            RenderingCompatibility(token.Text,token.Offset);
            if(token.Text=="BI")
            {
                if(count!=0||inside||state.PendingClip)throw budget.Malformed(token.Offset);
                RecordImportedOperator(token.Offset);
                await ReadRenderingInline(state,resources,tokens.TokenStamp.Reference,ctm,transparency,token.Offset,tokens.TokenStamp.DecodedPosition,true,tokens,dispatcher,formDepth).ConfigureAwait(false);
                System.Array.Clear(operands);System.Array.Clear(state.Sources);System.Array.Clear(state.SourceAnchors);System.Array.Clear(state.OperandTokens);System.Array.Clear(rawOperands);count=0;
                continue;
            }
            if (HandleCompatibility(state, operands, count, token, tokens.TokenHasRawOffsets))
            { System.Array.Clear(operands); System.Array.Clear(state.Sources); System.Array.Clear(state.SourceAnchors); System.Array.Clear(state.OperandTokens); System.Array.Clear(rawOperands); count = 0; continue; }
            if (state.PendingClip && token.Text is not ("n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*"))
                throw UnsupportedAsyncContent(token.Offset);
            ResolveContentNumbers(operands, state.OperandTokens, count, token.Text == "cm", true, rawOperands);
            AssetOperator(state, token.Text, count, resources, formDepth, ctm, transparency, token.Offset);
            ObserveRedactionOperator(token.Text, operands, count, ctm, tokens.TokenStamp.Reference, token.Offset, formDepth,
                state.HasPath,state.GraphicsDepth,baseGraphicsDepth,tokens.TokenStamp.DecodedPosition,
                RedactionPatternIdentity(state.PatternPaint.Fill),RedactionPatternIdentity(state.PatternPaint.Stroke));
            var redactionBefore=matrix;
            RecordImportedOperator(token.Offset);
            SourceUncoloredOperator(state, token.Text, token.Offset);
            if(RenderingObserving)
            {
                renderingTextInvocation=new(selected,font,size,characterSpacing,wordSpacing,horizontalScale,rise,leading,renderingMode,ctm,transparency,state.PatternPaint);
                bool seek=RenderingOperatorRequiresSeek(token.Text);if(seek)await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
                await RenderingOperator(token.Text,operands,count,ctm,transparency,resources,tokens.TokenStamp.Reference,token.Offset,true).ConfigureAwait(false);
                if(seek)await dispatcher.ResumeAsync().ConfigureAwait(false);
            }
            switch (token.Text)
            {
                case "BDC":
                    await BeginSourceMarkedContentAsync(state, operands, count, formDepth, resources, token.Offset, true).ConfigureAwait(false);
                    break;
                case "BMC":
                    await BeginSourceMarkedContentAsync(state, operands, count, formDepth, resources, token.Offset, false).ConfigureAwait(false);
                    break;
                case "DP":
                    await BeginSourceMarkedContentAsync(state, operands, count, formDepth, resources, token.Offset, true, true).ConfigureAwait(false);
                    break;
                case "MP":
                    await BeginSourceMarkedContentAsync(state, operands, count, formDepth, resources, token.Offset, false, true).ConfigureAwait(false);
                    break;
                case "EMC":
                    EndSourceMarkedContent(state, count, formDepth, token.Offset);
                    break;
                case "q":
                    if (count != 0) throw budget.Malformed(token.Offset);
                    if (state.GraphicsDepth >= budget.Limits.MaxGraphicsStateDepth) throw budget.Limit("MaxGraphicsStateDepth", token.Offset);
                    if (state.GraphicsDepth == state.Graphics.Length)
                    {
                        var capacity = (int)Math.Min(budget.Limits.MaxGraphicsStateDepth, Math.Max(4L, 2L * state.Graphics.Length));
                        budget.Storage(64L + 512L * capacity, token.Offset);
                        var next = new TextGraphics[capacity];
                        for (var i = 0; i < state.GraphicsDepth; i++) { budget.Work(1, token.Offset); next[i] = state.Graphics[i]; }
                        state.Graphics = next;
                    }
                    state.Graphics[state.GraphicsDepth++] = new(selected, font, size, characterSpacing, wordSpacing, horizontalScale, rise, leading, renderingMode, ctm, transparency, state.PatternPaint);
                    if (importCurrentPage) importMaximumGraphicsDepth = Math.Max(importMaximumGraphicsDepth, state.GraphicsDepth);
                    break;
                case "Q":
                    if (count != 0 || state.GraphicsDepth == baseGraphicsDepth) throw budget.Malformed(token.Offset);
                    var saved = state.Graphics[--state.GraphicsDepth]; state.Graphics[state.GraphicsDepth] = default;
                    if(inside&&saved.Transparency.TextKnockout!=transparency.TextKnockout)throw budget.Malformed(token.Offset);
                    selected = saved.Selected; font = saved.Font; size = saved.Size;
                    characterSpacing = saved.CharacterSpacing; wordSpacing = saved.WordSpacing;
                    horizontalScale = saved.HorizontalScale; rise = saved.Rise; leading = saved.Leading;
                    renderingMode = saved.RenderingMode; ctm = saved.CTM; transparency = saved.Transparency; state.PatternPaint = saved.PatternPaint;
                    break;
                case "cm":
                    VectorOperands(6, token.Offset, matrixOperands: true);
                    ctm = new TextMatrix(((Number)operands[0]!).Real, ((Number)operands[1]!).Real,
                        ((Number)operands[2]!).Real, ((Number)operands[3]!).Real,
                        ((Number)operands[4]!).Real, ((Number)operands[5]!).Real).Then(ctm);
                    CheckPoint(ctm.Point(0,0)); CheckPoint(new(ctm.A,ctm.B)); CheckPoint(new(ctm.C,ctm.D));
                    break;
                case "w": case "J": case "j": case "M": case "d":
                    ValidateSourceLineOperator(token.Text, operands, count, token.Offset); break;
                case "m":
                    annotationGeometryObserver?.Invoke(1);
                    VectorOperands(2, token.Offset, pathOperands: true);
                    CheckPoint(ctm.Point(((Number)operands[0]!).Real, ((Number)operands[1]!).Real));
                    state.HasPath = true; break;
                case "l": case "c": case "v": case "y":
                    annotationGeometryObserver?.Invoke(token.Text == "l" ? 1 : token.Text == "c" ? 3 : 2);
                    VectorOperands(token.Text == "l" ? 2 : token.Text == "c" ? 6 : 4, token.Offset, pathOperands: true);
                    if (!state.HasPath) throw budget.Malformed(token.Offset);
                    for (int point = 0; point < count; point += 2)
                        CheckPoint(ctm.Point(((Number)operands[point]!).Real, ((Number)operands[point + 1]!).Real));
                    break;
                case "re":
                {
                    annotationGeometryObserver?.Invoke(4);
                    VectorOperands(4, token.Offset, pathOperands: true);
                    double rectangleLeft = ((Number)operands[0]!).Real, rectangleBottom = ((Number)operands[1]!).Real;
                    double rectangleRight = rectangleLeft + ((Number)operands[2]!).Real;
                    double rectangleTop = rectangleBottom + ((Number)operands[3]!).Real;
                    CheckPoint(ctm.Point(rectangleLeft, rectangleBottom)); CheckPoint(ctm.Point(rectangleRight, rectangleBottom));
                    CheckPoint(ctm.Point(rectangleRight, rectangleTop)); CheckPoint(ctm.Point(rectangleLeft, rectangleTop));
                    state.HasPath = true; break;
                }
                case "h":
                    annotationGeometryObserver?.Invoke(1);
                    VectorOperands(0, token.Offset);
                    if (!state.HasPath) throw budget.Malformed(token.Offset);
                    break;
                case "W": case "W*":
                    VectorOperands(0, token.Offset); state.PendingClip = true; break;
                case "n":
                    VectorOperands(0, token.Offset); state.PendingClip = false; state.HasPath = false; break;
                case "f": case "F": case "f*": case "S": case "s": case "B": case "B*": case "b": case "b*":
                    if (token.Text is "s" or "b" or "b*") annotationGeometryObserver?.Invoke(1);
                    VectorOperands(0, token.Offset);
                    if (!state.HasPath && token.Text is ("s" or "b" or "b*")) throw budget.Malformed(token.Offset);
                    ObserveOptionalActualText(state, token.Offset); state.PendingClip = state.HasPath = false; break;
                case "gs": case "Do": case "scn": case "SCN":
                {
                    bool patternInvocation=token.Text is "scn" or "SCN";
                    Name? formName=operands[0] as Name;
                    if (!patternInvocation&&(count != 1 || formName is null || token.Text == "Do" && inside)) throw budget.Malformed(token.Offset);
                    var maskInvocation = token.Text != "Do";
                    SourceTransparency? patternMaskCaller=null;
                    budget.Storage(512, token.Offset);
                    AsyncTextFormFrame? pending = null; TextFormDefinition? definition = null;
                    Reference? identity = null;
                    AsyncRawVectorLease? pendingHeader = null;
                    Exception? transitionPrimary = null;
                    try
                    {
                        await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
                        if(patternInvocation)
                        {
                            await SelectPatternColorAsync(state,operands,count,resources,token.Text=="SCN",true,token.Offset).ConfigureAwait(false);
                            if(RenderingSelectedPatternMask(token.Text=="SCN") is not { } patternMask)
                            {await dispatcher.ResumeAsync().ConfigureAwait(false);break;}
                            patternMaskCaller=transparency;transparency=patternMask;identity=patternMask.MaskGroup!;
                        }
                        else if (maskInvocation)
                        {
                            var raw = await FindTransparencyStateAsync(formName!, resources, token.Offset).ConfigureAwait(false);
                            await SourceUncoloredStateAsync(state, raw.Raw, token.Offset).ConfigureAwait(false);
                            transparency = await ReadTransparencyStateAsync(raw.Raw, transparency, ctm, token.Offset, raw.Identity,inside).ConfigureAwait(false);
                            transparency=await PrepareRenderingMask(transparency,token.Offset,true).ConfigureAwait(false);
                            AssetTransparencyState(raw.Raw, transparency, token.Offset);
                            identity = transparency.EstablishesMask ? transparency.MaskGroup : null;
                            if (identity is null) { await dispatcher.ResumeAsync().ConfigureAwait(false); break; }
                        }
                        else identity = await FindAsyncTextXObject(formName!, resources, token.Offset).ConfigureAwait(false);
                        ObserveSourceStructureResourceUse(identity,state);
                        if(ObserveSourceStructureStream(identity, maskInvocation || state.StructureExecution && maskTextDepth != 0 || annotationGeometryObserver is not null || formRoot && IsSourceStructurePatternRoot(contents as Reference), state.StructureExecution))
                            for(int ancestor=0;ancestor<formDepth;ancestor++) RequireSourceStructureObjectAncestor(activeForms[ancestor]!);
                        if (ObserveSourceStructureObject(identity, maskInvocation || state.StructureExecution && maskTextDepth != 0 || annotationGeometryObserver is not null || formRoot && IsSourceStructurePatternRoot(contents as Reference), state.StructureExecution))
                            for(int ancestor=0;ancestor<formDepth;ancestor++) RequireSourceStructureObjectAncestor(activeForms[ancestor]!);
                        if (formRoot && contents is Reference rootIdentity && identity == rootIdentity)
                        {
                            if (redactionOperation is { } cycleOperation) throw cycleOperation.Unsupported("I64-image-form-closure");
                            throw budget.Malformed(token.Offset);
                        }
                        pendingHeader = await ReadAsyncXObjectHeader(identity).ConfigureAwait(false);
                        if (pendingHeader.IsImage)
                        {
                            if(redactionOperation is IPdfImageRedactionOperation)
                            {
                                if(token.Text!="Do"||operands[0] is not Name imageName)throw redactionOperation.Unsupported("I64-image-profile");
                                await ObserveImageRedactionXObject(identity,imageName.Bytes,tokens.TokenStamp.Reference,tokens.TokenStamp.DecodedPosition,
                                    ctm,formDepth,token.Offset,true).ConfigureAwait(false);
                            }
                            await ObserveAssetImageAsync(identity, resources, ctm, transparency, formDepth, token.Offset).ConfigureAwait(false);
                            string? imageMembership = null;
                            if (pendingHeader.ReplayHeader is { } optionalImageHeader && TryGet(optionalImageHeader, "OC", out var imageOptional)
                                && await ResolveOptionalValueAsync(imageOptional, token.Offset).ConfigureAwait(false) is not Null)
                                imageMembership = await ReadSourceOptionalMembershipAsync(imageOptional, token.Offset).ConfigureAwait(false);
                            ObserveOptionalActualText(state, token.Offset, imageMembership);
                            if (state.UncoloredPattern)
                            {
                                if(state.UncoloredMask)throw UnsupportedTransparency(token.Offset);
                                if(pendingHeader.ReplayHeader is not { } imageHeader||!TryGet(imageHeader,"ImageMask",out var stencil)
                                    ||await ResolveAsyncResourceValue(stencil).ConfigureAwait(false) is not Boolean{IsTrue:true})throw budget.Malformed(token.Offset);
                            }
                            await ReadAsyncImage(pendingHeader, identity, resources).ConfigureAwait(false);
                            MarkTransparencyResourceValidated(identity, token.Offset);
                            pendingHeader = null;
                            await dispatcher.ResumeAsync().ConfigureAwait(false);
                            break; // Common operator clearing below; no Form admission or frame.
                        }
                        
                        for (var i = 0; i < formDepth; i++)
                        {
                            budget.Work(1, token.Offset);
                            if (activeForms[i] != identity) continue;
                            if (redactionOperation is { } cycleOperation) throw cycleOperation.Unsupported("I64-image-form-closure");
                            throw budget.Malformed(token.Offset);
                        }
                        if (redactionOperation is not null)
                        {
                            if (redactionFormInvocation is { IsTransparencyGroup: true })
                                throw redactionOperation.Unsupported("I64-image-group-closure");
                            if (maskInvocation || patternInvocation) throw redactionOperation.Unsupported("I64-image-form-profile");
                            await ValidateImageRedactionForm(identity, token.Offset, true).ConfigureAwait(false);
                        }
                        if (formDepth >= extractionLimits.MaxFormDepth) throw budget.Limit("MaxFormDepth", token.Offset);
                        if (redactionOperation is { } formOperation && formDepth >= formOperation.MaximumDepth)
                            throw formOperation.Limit("MaxDepth");
                        if (textFormInvocations >= extractionLimits.MaxFormInvocations) throw budget.Limit("MaxFormInvocations", token.Offset);
                        if (redactionOperation is { } invocationOperation && textFormInvocations >= invocationOperation.MaximumInvocations)
                            throw invocationOperation.Limit("MaxProgramInvocations");
                        textFormInvocations++;
                        GrowAsyncFormFrames(ref forms, ref activeForms, formDepth, token.Offset);
                        var parentRedactionFormInvocation = redactionFormInvocation;
                        if (redactionOperation is not null)
                        {
                            var pageProgram = tokens.TokenStamp.Reference ?? throw redactionOperation.Unsupported("I64-image-form-profile");
                            redactionOperation.Reserve(96);
                            redactionFormInvocation = new(new(identity.Object, identity.Generation),
                                new(pageProgram.Object, pageProgram.Generation), tokens.TokenStamp.DecodedPosition,
                                parentRedactionFormInvocation)
                            { PatternCellIdentity = parentRedactionFormInvocation is null ? RedactionPatternCellIdentity : null };
                        }
                        pending = new AsyncTextFormFrame {
                            Identity = identity, Parent = tokens, Resources = resources,
                            ParentRedactionFormInvocation = parentRedactionFormInvocation,
                            Graphics = new(selected, font, size, characterSpacing, wordSpacing, horizontalScale, rise, leading, renderingMode, ctm, patternMaskCaller??transparency, state.PatternPaint),
                            Matrix = matrix, LineMatrix = lineMatrix, ParentBaseDepth = baseGraphicsDepth,
                            ParentOptionalVisible = state.OptionalObjectVisible,
                            ParentPath = state.HasPath, ParentClip = state.PendingClip, ParentInside = inside, ParentCompatibilityDepth = state.Compatibility.EnterForm(), MaskSource = maskInvocation, ParentUncolored = state.UncoloredPattern, ParentUncoloredMask = state.UncoloredMask };
                        forms[formDepth] = pending; activeForms[formDepth] = identity; formDepth++; pending = null;
                        state.StructureStream = identity;
                        tokens = null; body = null; adapterReserved = provenanceReserved = false;
            System.Array.Clear(operands); System.Array.Clear(state.Sources); System.Array.Clear(state.SourceAnchors);
                        System.Array.Clear(state.OperandTokens); System.Array.Clear(rawOperands); count = 0;
                        body = dispatcher.Open(identity, formMode: true);
                        var transferredHeader = pendingHeader; pendingHeader = null;
                        long childOrigin;
                        try { childOrigin = await body.PrepareFormAsync(transferredHeader).ConfigureAwait(false); }
                        finally { transferredHeader = null; }
                        definition = body.PreparedForm ?? throw budget.Malformed(childOrigin);
                        state.OptionalObjectVisible &= ExtractOptionalMembership(definition.OptionalMembership, childOrigin);
                        var invocationCtm = maskInvocation ? transparency.MaskCtm : ctm;
                        bool renderForm=RenderingObserving;
                        if(renderForm)
                        {
                            // Group ICC/function payload acquisition is a
                            // source seek. Park the actual child decoder at its
                            // initial safe point using the existing dispatcher.
                            budget.Storage(4096,childOrigin);adapterReserved=true;
                            budget.Storage(384,childOrigin);provenanceReserved=true;
                            tokens=new AsyncObjectTokens(budget,body,childOrigin,contentProvenance:true);
                            await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
                            await RenderingEnterForm(definition,identity,transparency,invocationCtm,maskInvocation,token.Offset,true).ConfigureAwait(false);
                            await dispatcher.ResumeAsync().ConfigureAwait(false);
                        }
                        if (maskInvocation && !definition.Transparency) throw budget.Malformed(token.Offset);
                        if (definition.Transparency)
                        {
                            if (redactionOperation is IPdfImageRedactionOperation { ImageRemovalRequestCount: > 0 }
                                && redactionFormInvocation is { IsTransparencyGroup: false } parentGroupInvocation
                                && (parentGroupInvocation.Parent is not null || transparencyDepth != 0
                                    || transparency != SourceTransparency.Initial && parentGroupInvocation.PatternCellIdentity is null
                                    || state.PendingClip || state.HasPath
                                    || !double.IsFinite(invocationCtm.A * invocationCtm.D - invocationCtm.B * invocationCtm.C)
                                    || invocationCtm.A * invocationCtm.D - invocationCtm.B * invocationCtm.C == 0))
                                throw redactionOperation.Unsupported(parentGroupInvocation.Parent is null
                                    && transparencyDepth == 0 && transparency == SourceTransparency.Initial
                                    && !state.PendingClip && !state.HasPath ? "I64-image-geometry" : "I64-image-group-closure");
                            if (transparencyDepth >= budget.Limits.MaxTransparencyDepth) throw budget.Limit("MaxTransparencyDepth", token.Offset);
                            if (transparencyInvocations >= budget.Limits.MaxTransparencyInvocations) throw budget.Limit("MaxTransparencyInvocations", token.Offset);
                            if (importCurrentPage) importTransparencyBounds!(transparencyDepth + 1, transparencyInvocations + 1);
                            transparencyDepth++; transparencyInvocations++; transparency = transparency.EnterGroup();
                            forms[formDepth - 1]!.TransparencyGroup = true;
                            if (redactionFormInvocation is { } groupInvocation)
                            {
                                groupInvocation.IsTransparencyGroup = true;
                                groupInvocation.GroupWidth = definition.Right - definition.Left;
                                groupInvocation.GroupHeight = definition.Top - definition.Bottom;
                            }
                        }
                        if (maskInvocation) { maskTextDepth++; if (state.UncoloredPattern) state.UncoloredMask = true; }
                        ctm = definition.Matrix.Then(invocationCtm);
                        InlineSourceEnterForm(state, identity, definition.Pattern);
                        AssetEnterForm(formDepth, maskInvocation, identity, definition, ctm, token.Offset);
                        CheckPoint(new(ctm.A, ctm.B)); CheckPoint(new(ctm.C, ctm.D)); CheckPoint(ctm.Point(0, 0));
                        CheckPoint(ctm.Point(definition.Left, definition.Bottom)); CheckPoint(ctm.Point(definition.Right, definition.Top));
                        CheckPoint(ctm.Point(definition.Left, definition.Top)); CheckPoint(ctm.Point(definition.Right, definition.Bottom));
                        resources = definition.Resources ?? rootScope;
                        definition = null;
                        if(!renderForm)
                        {
                            budget.Storage(4096, childOrigin); adapterReserved = true;
                            budget.Storage(384, childOrigin); provenanceReserved = true;
                            tokens = new AsyncObjectTokens(budget, body, childOrigin, contentProvenance: true);
                        }
                        matrix = lineMatrix = TextMatrix.Identity;
                        state.HasPath = state.PendingClip = false; inside = false;
                        baseGraphicsDepth = state.GraphicsDepth;
                    }
                    catch (Exception error) { transitionPrimary = error; throw; }
                    finally
                    {
                        try
                        {
                            if (pendingHeader is not null && !pendingHeader.IsClosed)
                                await pendingHeader.CloseAsync(true, transitionPrimary).ConfigureAwait(false);
                        }
                        catch (Exception) when (transitionPrimary is not null) { MarkAsyncDecoderCleanupFailed(transitionPrimary); }
                        finally
                        {
                            pendingHeader = null; pending?.Clear(); pending = null; definition = null;
                            identity = null; transitionPrimary = null; budget.ReleaseStorage(512);
                        }
                    }
                    continue;
                }
                case "ri":
                    if (count != 1) throw MalformedColor(token.Offset);
                    RequireEdition(1, token.Offset);
                    transparency = transparency with { Intent = ReadSourceRenderingIntent(operands[0]!, token.Offset) };
                    break;
                case "cs": case "CS":
                    if (count != 1 || operands[0] is not Name colorSpaceName) throw budget.Malformed(token.Offset);
                    await SelectPatternColorSpaceAsync(state, colorSpaceName, resources, token.Text == "CS", token.Offset).ConfigureAwait(false);
                    break;
                case "sc": case "SC":
                    await SelectPatternColorAsync(state, operands, count, resources, token.Text is "SC" or "SCN", token.Text is "scn" or "SCN", token.Offset).ConfigureAwait(false);
                    break;
                case "sh":
                    if (count != 1 || operands[0] is not Name shadingName) throw budget.Malformed(token.Offset);
                    var shadingRaw = await FindPatternNamedResourceAsync(shadingName, resources, "Shading", token.Offset).ConfigureAwait(false);
                    _ = await ReadSourceShadingAsync(shadingRaw, token.Offset).ConfigureAwait(false); PatternInvocation(token.Offset);
                    break;
                case "g": case "G": case "rg": case "RG": case "k": case "K":
                    var channels = token.Text is "g" or "G" ? 1 : token.Text is "k" or "K" ? 4 : 3;
                    VectorOperands(channels, token.Offset, deviceColorOperands: true);
                    await AdmitSourceColorDefaultsAsync(AdmitSourceDeviceColor(channels, token.Offset), resources, token.Offset).ConfigureAwait(false);
                    for (var channel = 0; channel < channels; channel++)
                    {
                        if (operands[channel] is not Number color || !double.IsFinite(color.Real)) throw budget.Malformed(token.Offset);
                    }
                    state.PatternPaint = token.Text is "G" or "RG" or "K" ? state.PatternPaint with { StrokeModel = channels, Stroke = null }
                        : state.PatternPaint with { FillModel = channels, Fill = null };
                    break;
                case "BT":
                    if (count != 0 || inside) throw budget.Malformed(token.Offset);
                    inside = true; matrix = lineMatrix = TextMatrix.Identity; break;
                case "ET":
                    if (count != 0 || !inside) throw budget.Malformed(token.Offset);
                    inside = false; break;
                case "Tf":
                    if (count != 2 || operands[0] is not Name fontName || operands[1] is not Number fontSize) throw budget.Malformed(token.Offset);
                    selected = await FindAsyncTextFont(fontName, resources, dispatcher, tokens).ConfigureAwait(false); size = fontSize.Real; font = null; break;
                case "Tm":
                    if (!inside || count != 6) throw budget.Malformed(token.Offset);
                    for (var i = 0; i < 6; i++) if (operands[i] is not Number) throw budget.Malformed(token.Offset);
                    matrix = lineMatrix = new(((Number)operands[0]!).Real, ((Number)operands[1]!).Real,
                        ((Number)operands[2]!).Real, ((Number)operands[3]!).Real,
                        ((Number)operands[4]!).Real, ((Number)operands[5]!).Real); break;
                case "Tr":
                    if (count != 1 || operands[0] is not Number { Integer: >= 0 and <= 7 } mode) throw budget.Malformed(token.Offset);
                    if (mode.Integer > 3&&!SourceTextClippingAdmitted) throw UnsupportedAsyncText(token.Offset);
                    renderingMode = (int)mode.Integer.Value;
                    break;
                case "Tc": case "Tw": case "Tz": case "Ts": case "TL":
                    if (count != 1 || operands[0] is not Number scalar) throw budget.Malformed(token.Offset);
                    switch (token.Text)
                    {
                        case "Tc": characterSpacing = scalar.Real; break;
                        case "Tw": wordSpacing = scalar.Real; break;
                        case "Tz": horizontalScale = scalar.Real / 100; break;
                        case "Ts": rise = scalar.Real; break;
                        case "TL": leading = scalar.Real; break;
                    }
                    break;
                case "Td": case "TD":
                    if (!inside || count != 2 || operands[0] is not Number moveX || operands[1] is not Number moveY) throw budget.Malformed(token.Offset);
                    if (token.Text == "TD") leading = -moveY.Real;
                    matrix = lineMatrix = lineMatrix.Translate(moveX.Real, moveY.Real);
                    CheckPoint(matrix.Point(0,0));
                    break;
                case "T*":
                    if (!inside || count != 0) throw budget.Malformed(token.Offset);
                    matrix = lineMatrix = lineMatrix.Translate(0, -leading);
                    CheckPoint(matrix.Point(0,0));
                    break;
                case "Tj":
                    if (!inside || count != 1 || operands[0] is not Text shown || selected is null) throw budget.Malformed(token.Offset);
                    await ShowAsync(shown, token.Offset).ConfigureAwait(false);
                    break;
                case "TJ":
                    if (!inside || count != 1 || operands[0] is not Array sequence || selected is null) throw budget.Malformed(token.Offset);
                    foreach (var item in sequence.Items)
                    {
                        budget.Work(1, token.Offset);
                        if (item is Text part) await ShowAsync(part, token.Offset).ConfigureAwait(false);
                        else if (item is Number adjustment)
                        {
                            matrix = matrix.Translate(-adjustment.Real * size / 1000 * horizontalScale, 0);
                            CheckPoint(matrix.Point(0,0));
                        }
                        else throw budget.Malformed(token.Offset);
                    }
                    break;
                case "'":
                    if (!inside || count != 1 || operands[0] is not Text quoted || selected is null) throw budget.Malformed(token.Offset);
                    matrix = lineMatrix = lineMatrix.Translate(0, -leading);
                    CheckPoint(matrix.Point(0,0));
                    await ShowAsync(quoted, token.Offset).ConfigureAwait(false);
                    break;
                case "\"":
                    if (!inside || count != 3 || operands[0] is not Number word || operands[1] is not Number character
                        || operands[2] is not Text doubleQuoted || selected is null) throw budget.Malformed(token.Offset);
                    wordSpacing = word.Real; characterSpacing = character.Real;
                    matrix = lineMatrix = lineMatrix.Translate(0, -leading);
                    CheckPoint(matrix.Point(0,0));
                    await ShowAsync(doubleQuoted, token.Offset).ConfigureAwait(false);
                    break;
                default: throw UnsupportedAsyncText(token.Offset);
            }
            if (AssetObserving && (assetLimits.Kinds & PdfAssetKinds.Path) != 0 && IsAssetPaintOperator(token.Text))
            {
                await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
                await ObserveAssetPaintAsync(token.Text, resources, ctm, transparency, formDepth, token.Offset).ConfigureAwait(false);
                await dispatcher.ResumeAsync().ConfigureAwait(false);
            }
            if (AssetObserving && (assetLimits.Kinds & PdfAssetKinds.Font) != 0 && token.Text is ("Tj" or "TJ" or "'" or "\""))
            {
                await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
                await ObserveAssetFontAsync(selected!, resources, ctm, transparency, formDepth, token.Offset).ConfigureAwait(false);
                await dispatcher.ResumeAsync().ConfigureAwait(false);
            }
            CompleteRedactionTextOperator(selected,redactionBefore,matrix);
            SourcePatternPaints(state, token.Text, renderingMode, token.Offset);
            System.Array.Clear(operands); System.Array.Clear(state.Sources); System.Array.Clear(state.SourceAnchors); count = 0;
            System.Array.Clear(state.OperandTokens);
        }
        state.OperandCount = count; state.Operators = operators; state.Inside = inside;
        state.Selected = selected; state.Font = font; state.Size = size; state.Matrix = matrix; state.RenderingMode = renderingMode;
        state.CharacterSpacing = characterSpacing; state.WordSpacing = wordSpacing;
        state.HorizontalScale = horizontalScale; state.Rise = rise;
        state.LineMatrix = lineMatrix; state.Leading = leading;
        state.CTM = ctm; state.Transparency = transparency;

            FinishTextProgram();
            CompleteSourceStructureProgram(state,contents as Reference,formRoot);
            tokens.Clear(); tokens = null; body = null;
            if (provenanceReserved) { provenanceReserved = false; budget.ReleaseStorage(384); }
            if (adapterReserved) { adapterReserved = false; budget.ReleaseStorage(4096); }
            await dispatcher.CompleteActiveAsync().ConfigureAwait(false);
        void VectorOperands(int expected, long offset, bool matrixOperands = false, bool pathOperands = false, bool deviceColorOperands = false)
        {
            if (count != expected) throw budget.Malformed(offset);
            for (var i = 0; i < count; i++)
            {
                if (operands[i] is not Number) throw budget.Malformed(offset);
                if (!matrixOperands) ValidateVectorNumber(state.OperandTokens[i], rawOperands[i], budget.OperationName, pathOperands, deviceColorOperands);
            }
        }

        async ValueTask ShowAsync(Text shown, long offset)
        {
            if (!extractCurrentPage && !importCurrentPage && !RenderingObserving && maskTextDepth == 0 && formDepth == 0 && state.ActualText is null) return;
            budget.Storage(512, offset);
            try
            {
            font ??= await LoadAsyncSelectedTextFont(selected!, resources, dispatcher, tokens,offset).ConfigureAwait(false);
            OwnRedactionFontData(font);
            if (state.ActualText is not null && font.Unicode is null && !RenderingObserving)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-013", sourceOffset: offset);
            Reference? source = null;
            long? sourceAnchor = null;
            if (shown.Bytes.Length % font.CodeBytes != 0) throw budget.Malformed(offset);
            if (shown.Source is { } origin)
            {
                source = origin.Mixed ? null : origin.Object is { } obj ? MakeAsyncGlyphReference(obj, origin.Generation!.Value, offset) : source;
                sourceAnchor = origin.Anchor;
            }
            var paintFont=RenderingObserving&&renderingMode!=3?await LoadRenderingFontAsync(selected!,font,offset,dispatcher,tokens).ConfigureAwait(false):null;
            for (var at = 0; at < shown.Bytes.Length; at += font.CodeBytes)
            {
                budget.Work(1, offset);
                var code = font.CodeBytes == 1 ? shown.Bytes[at] : (shown.Bytes[at] << 8) | shown.Bytes[at + 1];
                int sourceGlyph=ValidateShownUnicodeCode(font, code, offset);
                if (!font.Map.TryGetValue(code, out var unicode) && state.ActualText is null && !RenderingObserving)
                    throw redactionOperation?.Unsupported("I63-content-profile")??UnsupportedAsyncText(offset);
                unicode ??= [];
                ObserveRedactionGlyph(selected!,unicode,matrix);
                double declaredWidth;
                if (font.Widths is { } simpleWidths)
                {
                    if (code < font.First || code - font.First >= simpleWidths.Items.Count) throw UnsupportedAsyncText(offset);
                    declaredWidth = ((Number)simpleWidths.Items[code - font.First]).Real;
                }
                else declaredWidth = font.CidWidths!.TryGetValue(code, out var cidWidth) ? cidWidth : font.DefaultWidth;
                if (importCurrentPage)
                {
                    importCopier!.RecordCode(selected!, code);

                }
                var width = declaredWidth * size / 1000 * horizontalScale;
                var step = (declaredWidth * size / 1000 + characterSpacing + (font.CodeBytes == 1 && code == 32 ? wordSpacing : 0)) * horizontalScale;
                var low = font.Descent * size / 1000 + rise; var high = font.Ascent * size / 1000 + rise;
                var rendered = matrix.Then(ctm);
                var baseline = rendered.Point(0, rise);
                var advance = new PdfTextPoint(rendered.A * step, rendered.B * step);
                var quad = new PdfTextQuad(rendered.Point(0, low), rendered.Point(width, low), rendered.Point(width, high), rendered.Point(0, high));
                CheckPoint(baseline); CheckPoint(advance); CheckPoint(quad.BottomLeft); CheckPoint(quad.BottomRight); CheckPoint(quad.TopRight); CheckPoint(quad.TopLeft);
                if (extractCurrentPage && maskTextDepth == 0) AppendTextGlyph(code, unicode, baseline, advance, quad, renderingMode, source, offset, sourceAnchor);
                if(RenderingObserving)RenderingGlyph(paintFont,font,code,sourceGlyph,declaredWidth,size,horizontalScale,rise,matrix,ctm,renderingMode,transparency,offset);
                matrix = matrix.Translate(step, 0);
                CheckPoint(matrix.Point(0,0));
            }
            }
            finally { budget.ReleaseStorage(512); }
        }

        void CheckPoint(PdfTextPoint point)
        {
            budget.Work(1);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) throw budget.Malformed();
        }
        }
        catch (Exception error)
        {
            primary = error;
            ClearTextOutputScratch();
            if (state is not null)
            {
                System.Array.Clear(state.Operands); System.Array.Clear(state.Sources);
                System.Array.Clear(state.SourceAnchors); System.Array.Clear(state.OperandTokens);
                System.Array.Clear(state.Graphics); state.Selected = null; state.Font = null;
            }
            throw;
        }
        finally
        {
            tokens?.Clear(); tokens = null; body = null; state = null; contents = null!; resources = rootResources = rootScope = null;
            try { if (dispatcher is not null) await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
            finally
            {
                dispatcher = null;
                if (provenanceReserved) budget.ReleaseStorage(384);
                if (adapterReserved) budget.ReleaseStorage(4096);
                for (var i = formDepth - 1; i >= 0; i--)
                {
                    var frame = forms[i]; forms[i] = null; activeForms[i] = null;
                    frame?.Parent?.Clear(); frame?.Clear(); frame = null;
                    budget.ReleaseStorage(4096 + 384);
                }
                if (forms.Length != 0)
                {
                    var capacity = forms.Length; System.Array.Clear(forms); System.Array.Clear(activeForms);
                    forms = []; activeForms = []; budget.ReleaseStorage(AsyncFormCapacityStorage(capacity));
                }
                budget.ReleaseStorage(512);
            }
        }
    }
}
