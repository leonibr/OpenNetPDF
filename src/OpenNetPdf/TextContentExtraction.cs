using System.Buffers;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private readonly record struct TextMatrix(double A, double B, double C, double D, double E, double F)
    {
        internal static TextMatrix Identity => new(1, 0, 0, 1, 0, 0);
        internal PdfTextPoint Point(double x, double y) => new(A * x + C * y + E, B * x + D * y + F);
        internal TextMatrix Translate(double x, double y) => this with { E = E + A * x + C * y, F = F + B * x + D * y };
        internal TextMatrix Then(TextMatrix outer) => new(
            outer.A * A + outer.C * B, outer.B * A + outer.D * B,
            outer.A * C + outer.C * D, outer.B * C + outer.D * D,
            outer.A * E + outer.C * F + outer.E, outer.B * E + outer.D * F + outer.F);
    }

    private readonly record struct TextGraphics(Dictionary? Selected, TextFont? Font, double Size,
        double CharacterSpacing, double WordSpacing, double HorizontalScale, double Rise,
        double Leading, int RenderingMode, TextMatrix CTM, SourceTransparency Transparency = default, SourcePatternPaint PatternPaint = default);

    private sealed class TextProgram(int capacity, bool pooledOperands = false)
    {
        internal Value?[] Operands { get; private set; } = MakeOperandBuffer<Value?>(capacity, pooledOperands);
        internal Reference?[] Sources { get; private set; } = MakeOperandBuffer<Reference?>(capacity, pooledOperands);
        internal long?[] SourceAnchors { get; private set; } = MakeOperandBuffer<long?>(capacity, pooledOperands);
        internal PdfLexer.Token[] OperandTokens { get; private set; } = MakeOperandBuffer<PdfLexer.Token>(capacity, pooledOperands);
        internal int OperandCapacity { get; } = capacity;
        internal int OperandCount, Operators, RenderingMode;
        internal bool Inside;
        internal CompatibilityTracking Compatibility = null!;
        internal Dictionary? Selected;
        internal TextFont? Font;
        internal double Size;
        internal double CharacterSpacing, WordSpacing, Rise, Leading;
        internal double HorizontalScale = 1;
        internal TextMatrix Matrix = TextMatrix.Identity;
        internal TextMatrix LineMatrix = TextMatrix.Identity;
        internal TextMatrix CTM = TextMatrix.Identity;
        internal TextGraphics[] Graphics = [];
        internal int GraphicsDepth;
        internal SourceTransparency Transparency = SourceTransparency.Initial;
        internal SourcePatternPaint PatternPaint = new(1, 1);
        internal bool UncoloredPattern, UncoloredMask;
        internal bool HasPath, PendingClip;
        internal byte[]? ActualText;
        internal int ActualTextFormDepth;
        internal bool ActualTextVisible, ActualTextHidden;
        internal bool OptionalObjectVisible = true;
        internal SourceMarker[] Markers = [];
        internal int MarkerDepth;
        internal long MarkerStorage;
        internal Reference? StructureStream;
        internal bool StructureExecution;
        internal bool StructureAppearanceExecution;

        private static T[] MakeOperandBuffer<T>(int capacity, bool pooled)
        {
            if (!pooled) return new T[capacity];
            var buffer = ArrayPool<T>.Shared.Rent(capacity);
            System.Array.Clear(buffer);
            return buffer;
        }

        internal void ReleaseOperandBuffers()
        {
            if (!pooledOperands || OperandTokens.Length == 0) return;
            ArrayPool<Value?>.Shared.Return(Operands, clearArray: true);
            ArrayPool<Reference?>.Shared.Return(Sources, clearArray: true);
            ArrayPool<long?>.Shared.Return(SourceAnchors, clearArray: true);
            ArrayPool<PdfLexer.Token>.Shared.Return(OperandTokens, clearArray: true);
            Operands = [];
            Sources = [];
            SourceAnchors = [];
            OperandTokens = [];
        }
    }
    private TextProgram? textProgram;

    private void FinishTextProgram()
    {
        if (textProgram is { } state)
        {
            budget.Work(1);
            state.Compatibility.Finish();
            if (state.MarkerDepth != 0) throw OptionalMalformed(state.Markers[state.MarkerDepth - 1].Origin);
            if (state.Inside || state.OperandCount != 0 || state.GraphicsDepth != 0 || state.HasPath || state.PendingClip || state.ActualText is not null) throw budget.Malformed();
        }
    }

    private void ReadRawTextContent(Reference reference, bool formRoot = false, bool transparencyRoot = false)
    {
        if (textProgram is null) { budget.Storage(8192L + 96L * Math.Max(17, budget.Limits.MaxCompatibilityOperands)); textProgram = new TextProgram(Math.Max(17, budget.Limits.MaxCompatibilityOperands)) { Compatibility = new CompatibilityTracking(budget) }; }
        var state = textProgram;
        state.StructureStream = formRoot ? reference : null;
        state.StructureExecution = !formRoot && structureWitnessPage is not null;
        BeginSourceStructureProgram(state,reference,formRoot);
        _ = InlineSourceProgram(state, reference, formRoot);
        var operands = state.Operands; var count = state.OperandCount; var operators = state.Operators; var inside = state.Inside;
        var selected = state.Selected; var font = state.Font;
        var size = state.Size; var matrix = state.Matrix; var renderingMode = state.RenderingMode;
        var characterSpacing = state.CharacterSpacing; var wordSpacing = state.WordSpacing;
        var horizontalScale = state.HorizontalScale; var rise = state.Rise;
        var lineMatrix = state.LineMatrix; var leading = state.Leading;
        var ctm = state.CTM;
        var transparency = state.Transparency;
        var transparencyDepth = transparencyRoot ? 1 : 0;
        if (transparencyRoot)
        {
            if (transparencyInvocations >= budget.Limits.MaxTransparencyInvocations) throw budget.Limit("MaxTransparencyInvocations");
            transparencyInvocations++;
            transparency = transparency.EnterGroup();
        }
        TextFormFrame?[] forms = [];
        long rawProgramStart=lexer.Position;
        var formDepth = 0; var baseGraphicsDepth = 0;
        Exception? primary = null;
        try
        {
        while (true)
        {
            var token = ObjectNext();
            if (token.Text.Length == 0)
            {
                if (formDepth == 0) break;
                FinishSourceMarkerProgram(state, formDepth, token.Offset);
                if (state.ActualText is not null && state.ActualTextFormDepth == formDepth) throw budget.Malformed(token.Offset);
                if (inside || count != 0 || state.GraphicsDepth != baseGraphicsDepth || state.HasPath || state.PendingClip) throw budget.Malformed(token.Offset);
                var returned = forms[--formDepth]!; forms[formDepth] = null;
                redactionFormInvocation = returned.ParentRedactionFormInvocation;
                state.StructureStream = formDepth == 0 ? (formRoot ? reference : null) : forms[formDepth - 1]!.Identity;
                InlineSourceExitForm(state);
                AssetExitForm(formDepth);
                state.Compatibility.ExitForm(returned.ParentCompatibilityDepth);
                CloseTextForm(returned,null,seal:true);
                RenderingExitForm();
                if (returned.MaskSource) maskTextDepth--;
                    if (returned.TransparencyGroup) transparencyDepth--;
                var saved = returned.Graphics;
                selected = saved.Selected; font = saved.Font; size = saved.Size;
                characterSpacing = saved.CharacterSpacing; wordSpacing = saved.WordSpacing;
                horizontalScale = saved.HorizontalScale; rise = saved.Rise; leading = saved.Leading;
                renderingMode = saved.RenderingMode; ctm = saved.CTM; transparency = saved.Transparency; state.PatternPaint = saved.PatternPaint;
                matrix = returned.Matrix; lineMatrix = returned.LineMatrix;
                baseGraphicsDepth = returned.ParentBaseDepth;
                state.UncoloredPattern = returned.ParentUncolored; state.UncoloredMask = returned.ParentUncoloredMask;
                state.OptionalObjectVisible = returned.ParentOptionalVisible;
                state.HasPath = returned.ParentPath; state.PendingClip = returned.ParentClip; inside = returned.ParentInside;
                continue;
            }
            budget.Work(1, token.Offset);
            if (token.Text.StartsWith('/') || token.Text is "(" or "<" or "[" or "<<" or "true" or "false" or "null" || token.Text[0] is >= '0' and <= '9' or '+' or '-' or '.')
            {
                if (count >= budget.Limits.MaxCompatibilityOperands && state.Compatibility.Depth > 0) throw budget.Limit("MaxCompatibilityOperands", token.Offset);
                if (count == state.OperandCapacity) throw budget.Malformed(token.Offset);
                state.Sources[count] = token.SourceObject is { } sourceObject ? new Reference(sourceObject, token.SourceGeneration!.Value) : reference;
                state.SourceAnchors[count] = token.Offset;
                state.OperandTokens[count] = token;
                if (IsContentNumber(token)) operands[count] = null;
                else { ObjectPush(token); operands[count] = ReadValue(0); }
                if (operands[count] is Text && token.SourceObject is not null && objectCursor?.Provenance.Object != token.SourceObject)
                {
                    state.Sources[count] = null;
                    state.SourceAnchors[count] = null;
                }
                count++; continue;
            }
            if (operators >= budget.Limits.MaxContentOperatorsPerPage) throw budget.Limit("MaxContentOperatorsPerPage", token.Offset);
            operators++;
            annotationCommandObserver?.Invoke(1);
            InlineSourceOperator(state, operands, count, token.Text, textResources);
            AssetCompatibilityOperator(state, token.Text, token.Offset);
            RenderingCompatibility(token.Text,token.Offset);
            if(token.Text=="BI")
            {
                if(count!=0||inside||state.PendingClip)throw budget.Malformed(token.Offset);
                RecordImportedOperator(token.Offset);
                var inlineReference=token.SourceObject is { } imageObject?new Reference(imageObject,token.SourceGeneration!.Value):state.StructureStream??reference;
                long imagePosition=objectCursor?.TokenSourcePosition??lexer.Position-rawProgramStart-2;
                var inline=ReadRenderingInline(state,textResources,inlineReference,ctm,transparency,token.Offset,imagePosition,false,redactionDepth:formDepth);
                if(!inline.IsCompleted)throw new InvalidOperationException("Synchronous inline image acquisition suspended.");
                inline.GetAwaiter().GetResult();
                System.Array.Clear(operands);System.Array.Clear(state.Sources);System.Array.Clear(state.SourceAnchors);System.Array.Clear(state.OperandTokens);count=0;
                continue;
            }
            if (HandleCompatibility(state, operands, count, token, objectCursor?.HasSourceOffsets ?? true))
            { System.Array.Clear(operands); System.Array.Clear(state.Sources); System.Array.Clear(state.SourceAnchors); System.Array.Clear(state.OperandTokens); count = 0; continue; }
            if (state.PendingClip && token.Text is not ("n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*"))
                throw UnsupportedContent(token.Offset);
            ResolveContentNumbers(operands, state.OperandTokens, count, token.Text == "cm", objectCursor?.HasSourceOffsets ?? true);
            AssetOperator(state, token.Text, count, textResources, formDepth, ctm, transparency, token.Offset);
            RecordImportedOperator(token.Offset);
            var redactionProgram = reference;
            long? redactionPosition = null;
            if (formDepth > 0 && objectCursor?.Provenance is { Object: { } programObject, Generation: { } programGeneration })
            {
                redactionProgram = new(programObject, programGeneration);
                redactionPosition = objectCursor.TokenSourcePosition;
            }
            ObserveRedactionOperator(token.Text, operands, count, ctm, redactionProgram, token.Offset, formDepth,
                state.HasPath,state.GraphicsDepth,baseGraphicsDepth,redactionPosition,
                RedactionPatternIdentity(state.PatternPaint.Fill),RedactionPatternIdentity(state.PatternPaint.Stroke));
            var redactionBefore=matrix;
            SourceUncoloredOperator(state, token.Text, token.Offset);
            Reference? invokedForm = null; var maskInvocation = false;
            SourceTransparency? patternMaskCaller = null;
            if (RenderingObserving)
            {
                renderingTextInvocation = new(selected, font, size, characterSpacing, wordSpacing, horizontalScale,
                    rise, leading, renderingMode, ctm, transparency, state.PatternPaint);
                var rendering = RenderingOperator(token.Text, operands, count, ctm, transparency,
                    textResources, reference, token.Offset, false);
                if (!rendering.IsCompleted) throw new InvalidOperationException("Synchronous render dispatch suspended.");
                rendering.GetAwaiter().GetResult();
            }
            switch (token.Text)
            {
                case "BDC":
                    BeginSourceMarkedContent(state, operands, count, formDepth, textResources, token.Offset, true);
                    break;
                case "BMC":
                    BeginSourceMarkedContent(state, operands, count, formDepth, textResources, token.Offset, false);
                    break;
                case "DP":
                    BeginSourceMarkedContent(state, operands, count, formDepth, textResources, token.Offset, true, true);
                    break;
                case "MP":
                    BeginSourceMarkedContent(state, operands, count, formDepth, textResources, token.Offset, false, true);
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
                case "gs":
                    if (count != 1 || operands[0] is not Name stateName) throw budget.Malformed(token.Offset);
                    var stateRaw = FindTransparencyState(stateName, textResources, token.Offset, out var stateIdentity);
                    SourceUncoloredState(state, stateRaw, token.Offset);
                    transparency = ReadTransparencyState(stateRaw, transparency, ctm, token.Offset, stateIdentity,inside);
                    var maskPreparation=PrepareRenderingMask(transparency,token.Offset,false);if(!maskPreparation.IsCompleted)throw new InvalidOperationException("Synchronous mask acquisition suspended.");transparency=maskPreparation.GetAwaiter().GetResult();
                    AssetTransparencyState(stateRaw, transparency, token.Offset);
                    invokedForm = transparency.EstablishesMask ? transparency.MaskGroup : null;
                    if (invokedForm is null) break;
                    maskInvocation = true;
                    goto EnterSelectedForm;
                case "scn": case "SCN":
                    SelectPatternColor(state,operands,count,textResources,token.Text=="SCN",true,token.Offset);
                    if(RenderingSelectedPatternMask(token.Text=="SCN") is not { } patternMask)break;
                    patternMaskCaller=transparency;transparency=patternMask;
                    invokedForm=patternMask.MaskGroup;maskInvocation=true;
                    goto EnterSelectedForm;
                case "Do":
                    if (inside || count != 1 || operands[0] is not Name formName) throw budget.Malformed(token.Offset);
                    invokedForm = FindTextForm(formName,token.Offset);
                EnterSelectedForm:
                    var identity = invokedForm!;
                    ObserveSourceStructureResourceUse(identity,state);
                    if(ObserveSourceStructureStream(identity, maskInvocation || state.StructureExecution && maskTextDepth != 0 || annotationGeometryObserver is not null || formRoot && IsSourceStructurePatternRoot(reference), state.StructureExecution))
                        for(int ancestor=0;ancestor<formDepth;ancestor++) RequireSourceStructureObjectAncestor(forms[ancestor]!.Identity);
                    if (ObserveSourceStructureObject(identity, maskInvocation || state.StructureExecution && maskTextDepth != 0 || annotationGeometryObserver is not null || formRoot && IsSourceStructurePatternRoot(reference), state.StructureExecution))
                        for(int ancestor=0;ancestor<formDepth;ancestor++) RequireSourceStructureObjectAncestor(forms[ancestor]!.Identity);
                    if (formRoot && identity == reference)
                    {
                        if (redactionOperation is { } cycleOperation) throw cycleOperation.Unsupported("I64-image-form-closure");
                        throw budget.Malformed(token.Offset);
                    }
                    ContentLease? pendingLease = null;
                    long pendingFrameStorage = 0;
                    var parentCursor = objectCursor; var parentDecoder = liveTextDecoder;
                    try
                    {
                        pendingLease = new ContentLease(this, identity, form: true);
                        if (pendingLease.IsImage)
                        {
                            if(redactionOperation is IPdfImageRedactionOperation)
                            {
                                if(token.Text!="Do"||operands[0] is not Name imageName)throw redactionOperation.Unsupported("I64-image-profile");
                                var imageProgram = reference;
                                long imagePosition = token.Offset;
                                if (formDepth > 0 && objectCursor?.Provenance is { Object: { } imageObject, Generation: { } imageGeneration })
                                { imageProgram = new(imageObject, imageGeneration); imagePosition = objectCursor.TokenSourcePosition; }
                                var imageObservation=ObserveImageRedactionXObject(identity,imageName.Bytes,imageProgram,imagePosition,ctm,formDepth,token.Offset,false);
                                if(!imageObservation.IsCompleted)throw new InvalidOperationException("Synchronous image redaction suspended.");
                                imageObservation.GetAwaiter().GetResult();
                            }
                            ObserveAssetImage(identity, textResources, ctm, transparency, formDepth, token.Offset);
                            ObserveOptionalActualText(state, token.Offset, pendingLease.OptionalMembership);
                            if (state.UncoloredPattern)
                            {
                                if(state.UncoloredMask)throw UnsupportedTransparency(token.Offset);
                                if(!pendingLease.IsStencil&&!RenderingUncoloredStencil(identity,token.Offset))throw budget.Malformed(token.Offset);
                            }
                            pendingLease.ContinueImage();
                            pendingLease.Close(null, seal: true); pendingLease = null;
                            RefreshLiveTextAllowances();
                            budget.AdmitImage(identity.Object, identity.Generation, token.Offset);
                            MarkTransparencyResourceValidated(identity, token.Offset);
                            break;
                        }
                        
                        for (var i = 0; i < formDepth; i++)
                        {
                            budget.Work(1,token.Offset);
                            if (forms[i]!.Identity != identity) continue;
                            if (redactionOperation is { } cycleOperation) throw cycleOperation.Unsupported("I64-image-form-closure");
                            throw budget.Malformed(token.Offset);
                        }
                        if (redactionOperation is not null)
                        {
                            if (redactionFormInvocation is { IsTransparencyGroup: true })
                                throw redactionOperation.Unsupported("I64-image-group-closure");
                            if (maskInvocation) throw redactionOperation.Unsupported("I64-image-form-profile");
                            var admission = ValidateImageRedactionForm(identity, token.Offset, false);
                            if (!admission.IsCompleted) throw new InvalidOperationException("Synchronous Form redaction admission suspended.");
                            admission.GetAwaiter().GetResult();
                        }
                        if (formDepth >= extractionLimits.MaxFormDepth) throw budget.Limit("MaxFormDepth",token.Offset);
                        if (redactionOperation is { } formOperation && formDepth >= formOperation.MaximumDepth)
                            throw formOperation.Limit("MaxDepth");
                        if (textFormInvocations >= extractionLimits.MaxFormInvocations) throw budget.Limit("MaxFormInvocations",token.Offset);
                        if (redactionOperation is { } invocationOperation && textFormInvocations >= invocationOperation.MaximumInvocations)
                            throw invocationOperation.Limit("MaxProgramInvocations");
                        textFormInvocations++;
                        if (formDepth == forms.Length)
                        {
                            var capacity = (int)Math.Min(extractionLimits.MaxFormDepth,Math.Max(4L,2L*forms.Length));
                            budget.Storage(128L+576L*capacity,token.Offset);
                            var next = new TextFormFrame?[capacity];
                            for (var i = 0; i < formDepth; i++) { budget.Work(1,token.Offset); next[i] = forms[i]; }
                            forms = next;
                        }
                        budget.Storage(4096+512,token.Offset); pendingFrameStorage = 4096+512;
                        var parentRedactionFormInvocation = redactionFormInvocation;
                        if (redactionOperation is not null)
                        {
                            var pageProgram = objectCursor?.Provenance;
                            if (pageProgram?.Object is not { } pageObject || pageProgram.Value.Generation is not { } pageGeneration)
                                throw redactionOperation.Unsupported("I64-image-form-profile");
                            long pageOffset = objectCursor!.TokenSourcePosition;
                            redactionOperation.Reserve(96);
                            redactionFormInvocation = new(new(identity.Object, identity.Generation),
                                new(pageObject, pageGeneration), pageOffset, parentRedactionFormInvocation)
                            { PatternCellIdentity = parentRedactionFormInvocation is null ? RedactionPatternCellIdentity : null };
                        }
                        var entered = new TextFormFrame {
                            Identity=identity, Graphics=new(selected,font,size,characterSpacing,wordSpacing,horizontalScale,rise,leading,renderingMode,ctm,patternMaskCaller??transparency,state.PatternPaint),
                            ParentRedactionFormInvocation=parentRedactionFormInvocation,
                            Matrix=matrix, LineMatrix=lineMatrix, ParentBaseDepth=baseGraphicsDepth,
                            ParentOptionalVisible=state.OptionalObjectVisible,
                            Resources=textResources, ParentCursor=objectCursor, ParentDecoder=liveTextDecoder,
                            ParentPath=state.HasPath, ParentClip=state.PendingClip, ParentInside=inside, ParentCompatibilityDepth=state.Compatibility.EnterForm(), MaskSource=maskInvocation, ParentUncolored=state.UncoloredPattern, ParentUncoloredMask=state.UncoloredMask };
                        entered.Lease = pendingLease;
                        forms[formDepth++] = entered; pendingLease = null; pendingFrameStorage = 0;
                        state.StructureStream = identity;
                        entered.Lease.ContinueForm();
                        TextFormDefinition? definition = entered.Lease.Form!;
                        state.OptionalObjectVisible &= ExtractOptionalMembership(definition.OptionalMembership, token.Offset);
                        var invocationCtm = maskInvocation ? transparency.MaskCtm : ctm;
                        var renderEntry=RenderingEnterForm(definition,identity,transparency,invocationCtm,maskInvocation,token.Offset,false);if(!renderEntry.IsCompleted)throw new InvalidOperationException("Synchronous Form rendering suspended.");renderEntry.GetAwaiter().GetResult();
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
                        CheckPoint(new(ctm.A,ctm.B)); CheckPoint(new(ctm.C,ctm.D)); CheckPoint(ctm.Point(0,0));
                        CheckPoint(ctm.Point(definition.Left,definition.Bottom)); CheckPoint(ctm.Point(definition.Right,definition.Top));
                        CheckPoint(ctm.Point(definition.Left,definition.Top)); CheckPoint(ctm.Point(definition.Right,definition.Bottom));
                        textResources = definition.Resources ?? rootTextResources;
                        definition = null;
                        matrix = lineMatrix = TextMatrix.Identity;
                        state.HasPath = state.PendingClip = false; inside = false;
                        baseGraphicsDepth = state.GraphicsDepth;
                        entered.Cursor = new TextFormCursor(this,entered.Lease);
                        objectCursor = new ForwardObjectCursor(budget,lexer,entered.Lease.Start,0,entered.Cursor,untilDecodedEnd:true);
                        liveTextDecoder = new(entered.Cursor,entered.Lease.Start,entered.ParentDecoder);

                    }
                    catch (Exception failure)
                    {
                        try { pendingLease?.Close(failure, seal: false); }
                        finally
                        {
                            pendingLease = null;
                            if (pendingFrameStorage != 0) budget.ReleaseStorage(pendingFrameStorage);
                            objectCursor = parentCursor; liveTextDecoder = parentDecoder;
                            RefreshLiveTextAllowances();
                        }
                        throw;
                    }
                    break;
                case "ri":
                    if (count != 1) throw MalformedColor(token.Offset);
                    RequireEdition(1, token.Offset);
                    transparency = transparency with { Intent = ReadSourceRenderingIntent(operands[0]!, token.Offset) };
                    break;
                case "cs": case "CS":
                    if (count != 1 || operands[0] is not Name colorSpaceName) throw budget.Malformed(token.Offset);
                    SelectPatternColorSpace(state, colorSpaceName, textResources, token.Text == "CS", token.Offset);
                    break;
                case "sc": case "SC":
                    SelectPatternColor(state, operands, count, textResources, token.Text is "SC" or "SCN", token.Text is "scn" or "SCN", token.Offset);
                    break;
                case "sh":
                    if (count != 1 || operands[0] is not Name shadingName) throw budget.Malformed(token.Offset);
                    var shadingRaw = FindPatternNamedResource(shadingName, textResources, "Shading", token.Offset);
                    _ = ReadSourceShading(shadingRaw, token.Offset); PatternInvocation(token.Offset);
                    break;
                case "g": case "G": case "rg": case "RG": case "k": case "K":
                    var channels = token.Text is "g" or "G" ? 1 : token.Text is "k" or "K" ? 4 : 3;
                    VectorOperands(channels, token.Offset, deviceColorOperands: true);
                    AdmitSourceColorDefaults(AdmitSourceDeviceColor(channels, token.Offset), textResources, token.Offset);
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
                    selected = FindTextFont(fontName); size = fontSize.Real; font = null; break;
                case "Tm":
                    if (!inside || count != 6) throw budget.Malformed(token.Offset);
                    for (var i = 0; i < 6; i++) if (operands[i] is not Number) throw budget.Malformed(token.Offset);
                    matrix = lineMatrix = new(((Number)operands[0]!).Real, ((Number)operands[1]!).Real,
                        ((Number)operands[2]!).Real, ((Number)operands[3]!).Real,
                        ((Number)operands[4]!).Real, ((Number)operands[5]!).Real); break;
                case "Tr":
                    if (count != 1 || operands[0] is not Number { Integer: >= 0 and <= 7 } mode) throw budget.Malformed(token.Offset);
                    if (mode.Integer > 3&&!SourceTextClippingAdmitted) throw UnsupportedText(token.Offset);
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
                    Show(shown, state.Sources[0], state.SourceAnchors[0], token.Offset);
                    break;
                case "TJ":
                    if (!inside || count != 1 || operands[0] is not Array sequence || selected is null) throw budget.Malformed(token.Offset);
                    foreach (var item in sequence.Items)
                    {
                        budget.Work(1, token.Offset);
                        if (item is Text part) Show(part, state.Sources[0], state.SourceAnchors[0], token.Offset);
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
                    Show(quoted, state.Sources[0], state.SourceAnchors[0], token.Offset);
                    break;
                case "\"":
                    if (!inside || count != 3 || operands[0] is not Number word || operands[1] is not Number character
                        || operands[2] is not Text doubleQuoted || selected is null) throw budget.Malformed(token.Offset);
                    wordSpacing = word.Real; characterSpacing = character.Real;
                    matrix = lineMatrix = lineMatrix.Translate(0, -leading);
                    CheckPoint(matrix.Point(0,0));
                    Show(doubleQuoted, state.Sources[2], state.SourceAnchors[2], token.Offset);
                    break;
                default: throw textResources is null ? UnsupportedContent(token.Offset) : UnsupportedText(token.Offset);
            }
            if (IsAssetPaintOperator(token.Text))
                ObserveAssetPaint(token.Text, textResources, ctm, transparency, formDepth, token.Offset);
            if (token.Text is "Tj" or "TJ" or "'" or "\"")
                ObserveAssetFont(selected!, textResources, ctm, transparency, formDepth, token.Offset);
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
        CompleteSourceStructureProgram(state,reference,formRoot);
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            while (formDepth > 0)
            {
                var abandoned = forms[--formDepth]!; forms[formDepth] = null;
                try { CloseTextForm(abandoned,primary,seal:false); }
                catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
            }
        }

        void VectorOperands(int expected, long offset, bool matrixOperands = false, bool pathOperands = false, bool deviceColorOperands = false)
        {
            if (count != expected) throw budget.Malformed(offset);
            for (var i = 0; i < count; i++)
            {
                if (operands[i] is not Number) throw budget.Malformed(offset);
                if (!matrixOperands) ValidateVectorNumber(state.OperandTokens[i], objectCursor?.HasSourceOffsets ?? true, annotationPathOperand: pathOperands, annotationDeviceColorOperand: deviceColorOperands);
            }
        }

        void Show(Text shown, Reference? source, long? sourceAnchor, long offset)
        {
            if (!extractCurrentPage && !importCurrentPage && !RenderingObserving && maskTextDepth == 0 && formDepth == 0 && state.ActualText is null) return;
            font ??= ReadRenderingSimpleTextFont(selected!,offset)??ReadSimpleTextFont(selected!, textResources);
            OwnRedactionFontData(font);
            if (state.ActualText is not null && font.Unicode is null && !RenderingObserving)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-013", sourceOffset: offset);
            if (shown.Bytes.Length % font.CodeBytes != 0) throw budget.Malformed(offset);
            if (shown.Source is { } origin)
            {
                source = origin.Mixed ? null : origin.Object is { } obj ? new Reference(obj, origin.Generation!.Value) : source;
                sourceAnchor = origin.Anchor;
            }
            var paintFont=RenderingObserving&&renderingMode!=3?LoadRenderingFont(selected!,font,offset):null;
            for (var at = 0; at < shown.Bytes.Length; at += font.CodeBytes)
            {
                budget.Work(1, offset);
                var code = font.CodeBytes == 1 ? shown.Bytes[at] : (shown.Bytes[at] << 8) | shown.Bytes[at + 1];
                int sourceGlyph=ValidateShownUnicodeCode(font, code, offset);
                if (!font.Map.TryGetValue(code, out var unicode) && state.ActualText is null && !RenderingObserving)
                    throw redactionOperation?.Unsupported("I63-content-profile")??UnsupportedText(offset);
                unicode ??= [];
                ObserveRedactionGlyph(selected!,unicode,matrix);
                double declaredWidth;
                if (font.Widths is { } simpleWidths)
                {
                    if (code < font.First || code - font.First >= simpleWidths.Items.Count) throw UnsupportedText(offset);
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

        void CheckPoint(PdfTextPoint point)
        {
            budget.Work(1);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) throw budget.Malformed();
        }
    }

    private void AppendTextGlyph(int code, byte[] unicode, PdfTextPoint baseline, PdfTextPoint advance,
        PdfTextQuad quad, int renderingMode, Reference? reference, long anchor, long? sourceAnchor)
    {
        if (textProgram is { } visibilityState && !AdmitOptionalTextEmission(visibilityState, anchor)) return;
        var replacement = textProgram?.ActualText;
        var units = replacement is null ? unicode.Length / 2 : 0;
        if (glyphCount >= extractionLimits.MaxGlyphs) throw budget.Limit("MaxGlyphs", anchor);
        if (units > extractionLimits.MaxTextCodeUnits - characterCount) throw budget.Limit("MaxTextCodeUnits", anchor);
        if (glyphCount == glyphCapacity)
        {
            var capacity = (int)Math.Min(extractionLimits.MaxGlyphs, Math.Max(4L, 2L * glyphCapacity));
            budget.Storage(64L + 256L * capacity, anchor);
            GrowTextBuffer(ref textGlyphs, capacity, glyphCount, anchor);
            glyphCapacity = capacity;
        }
        EnsureTextCapacity(units, anchor);
        textGlyphs[glyphCount++] = new(code, characterCount, replacement is null ? units : (replacement.Length - 2) / 2, baseline, advance, quad, renderingMode, reference?.Object, reference?.Generation, sourceAnchor);
        if (replacement is null)
            for (var i = 0; i < unicode.Length; i += 2) { budget.Work(1, anchor); textCharacters[characterCount++] = (char)((unicode[i] << 8) | unicode[i + 1]); }
    }
}
