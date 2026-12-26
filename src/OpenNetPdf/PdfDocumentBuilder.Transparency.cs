using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record GroupRecording : DrawingSurface
    {
        internal required int Id;
        internal required decimal Left, Bottom, Right, Top;
        internal required bool Isolated, Knockout;
        internal PdfBlendingColorSpace? ColorSpace;
        internal ColorSpaceDefinition? ColorSpaceHandle;
        internal OptionalContentBinding? OptionalContent;
        internal PdfTransparencyGroup? Handle;
        internal GroupRecording? Next;
        internal int Object, InvocationDepth = 1;
        internal long Invocations = 1, ExecutedCommands, ObjectBytes;
        internal bool Used, ColorFree;
        internal bool RetiredStructure;
    }

    private sealed class TransparencyState
    {
        internal required int Id;
        internal required decimal Stroke, Fill;
        internal required PdfBlendMode Blend;
        internal required bool Shape, TextKnockout;
        internal MaskDefinition? Mask;
        internal TransparencyState? Next;
        internal int Object;
        internal string? ResourceKey;
        internal bool Used;
        internal bool OverprintOnly, StrokeOverprint, FillOverprint;
        internal bool StampReset;
        internal decimal[]? SvgDash;
        internal decimal SvgDashPhase;
        internal int SvgDashObject;
        internal int OverprintMode;
    }

    private sealed class MaskDefinition
    {
        internal required GroupRecording Group;
        internal required PdfSoftMaskKind Kind;
        internal decimal Gray, Red, Green, Blue;
        internal decimal[]? BackdropComponents;
        internal MaskDefinition? Next;
        internal int Object;
        internal bool Used;
    }

    private int transparencyStateCount, transparencyGroupCount, softMaskCount, transparencyObjectCount;
    private TransparencyState? transparencyStates;
    private GroupRecording? transparencyGroups;
    private MaskDefinition? softMasks;

    private DrawingSurface ResolveDrawingSurface(object identity)
    {
        if (identity is PatternDefinition pattern)
        {
            if (pattern.Handle is not null) throw new InvalidOperationException("The pattern recording is complete.");
            return pattern;
        }
        if (identity is GroupRecording group)
        {
            if (group.Handle is not null) throw new InvalidOperationException("The transparency group recording is complete.");
            return group;
        }
        return pages[ResolvePage(identity)];
    }

    private GroupRecording RequireGroup(PdfTransparencyGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!ReferenceEquals(group.Owner, this) || group.Identity is not GroupRecording recording || !ReferenceEquals(recording.Handle, group))
            throw new ArgumentException("Group belongs to a different builder.", nameof(group));
        if(recording.RetiredStructure)throw new InvalidOperationException("This structural recording was retired with its rendering page.");
        return recording;
    }

    public PdfTransparencyGroupBuilder BeginTransparencyGroup(PdfTransparencyGroupOptions options,
        CancellationToken cancellationToken = default)
    {
        const string operation = "BeginTransparencyGroup";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(cancellationToken, started, this.options.Deadline, operation);
            ChargeContentWork(32, ref work, operation);
            ArgumentNullException.ThrowIfNull(options);
            var bounds = options.Bounds;
            ArgumentNullException.ThrowIfNull(bounds);
            var left = Bound(bounds.Left); var bottom = Bound(bounds.Bottom);
            var right = Bound(bounds.Right); var top = Bound(bounds.Top);
            if (right <= left || top <= bottom) throw new ArgumentException("Group bounds must have positive width and height.", nameof(options));
            var isolated = options.Isolated; var knockout = options.Knockout; var space = options.BlendingColorSpace;
            var colorHandle = options.ColorSpaceHandle is { } selected ? RequireBlendingColorSpace(selected) : null;
            if (colorHandle is null && space is not null and not PdfBlendingColorSpace.DeviceGray and not PdfBlendingColorSpace.DeviceRgb and not PdfBlendingColorSpace.DeviceCmyk)
                throw new ArgumentOutOfRangeException(nameof(options.BlendingColorSpace));
            if (colorHandle is not null ? !isolated : isolated != space.HasValue) throw new ArgumentException("An isolated group requires an explicit blending color space; a nonisolated group inherits it.", nameof(options));
            var deviceMask = colorHandle is null && space is { } legacy ? AdmitAuthoredDeviceColor(BlendingComponents(legacy), operation) : 0;
            RequireCapacity(this.options.MaxTransparencyGroups, (long)transparencyGroupCount + copiedTransparencyGroups + 1, "MaxTransparencyGroups", operation);
            RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, 2048, "MaxAccountedStorageBytes", operation);
            liveStorage += 2048;
            GroupRecording? recording = null; PdfTransparencyGroupBuilder? handle = null;
            try
            {
                var optional = CaptureOptionalObjectBinding(options.OptionalContentMembershipId, nameof(options),
                    amount => { CheckBoundary(cancellationToken, started, this.options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                recording = new GroupRecording { Id = transparencyGroupCount + 1, Left = left, Bottom = bottom,
                    Right = right, Top = top, Isolated = isolated, Knockout = knockout, ColorSpace = space, ColorSpaceHandle = colorHandle,
                    OptionalContent = optional, UsesTransparency = true, Content = new PageContent() };
                handle = new PdfTransparencyGroupBuilder(this, recording);
                CheckBoundary(cancellationToken, started, this.options.Deadline, operation);
                recording.Next = transparencyGroups; transparencyGroups = recording; transparencyGroupCount++;
                colorDeviceMask |= deviceMask;
                return handle;
            }
            catch { handle = null; recording = null; liveStorage -= 2048; throw; }
        }
        finally { ExitOperation(); }

        static decimal Bound(double value)
        {
            if (!double.IsFinite(value) || value < -1_000_000 || value > 1_000_000)
                throw new ArgumentOutOfRangeException(nameof(options.Bounds));
            var converted = (decimal)value;
            if (decimal.Round(converted, 6) != converted || (double)converted != value)
                throw new ArgumentOutOfRangeException(nameof(options.Bounds));
            return converted;
        }
    }

    internal PdfTransparencyGroup CompleteTransparencyGroup(object identity, CancellationToken token)
    {
        const string operation = "Complete";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
            var recording = (GroupRecording)ResolveDrawingSurface(identity);
            for(var scope=authoredStructure?.FirstPage;scope is not null;scope=scope.Next)
            {
                ChargeContentWork(1,ref work,operation);
                if(ReferenceEquals(scope.Stream,recording)&&scope.Active is not null)throw new InvalidOperationException("Structure sequences must be balanced before group completion.");
            }
            if (recording.OptionalContentDepth != 0) throw new InvalidOperationException("Optional-content markers must be balanced before completion.");
            if (recording.Content is { } content && (content.HasPath || content.Depth != 0))
                throw new InvalidOperationException("Group content must have terminated paths and balanced graphics state.");
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 512, "MaxAccountedStorageBytes", operation);
            liveStorage += 512;
            PdfTransparencyGroup? handle = null;
            try
            {
                handle = new PdfTransparencyGroup(this, recording);
                CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                recording.ExecutedCommands = DrawingCommandCount(recording);
                recording.ColorFree = PatternColorFree(recording.Content, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); });
                recording.Handle = handle;
                return handle;
            }
            catch { handle = null; liveStorage -= 512; throw; }
        }
        finally { ExitOperation(); }
    }

    public PdfSoftMask AddSoftMask(PdfTransparencyGroup group, PdfSoftMaskOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        const string operation = "AddSoftMask";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(cancellationToken, started, this.options.Deadline, operation); ChargeContentWork(16, ref work, operation);
            var recording = RequireGroup(group);
            RequireStructureNonordinaryGroup(recording,amount=>{CheckBoundary(cancellationToken,started,this.options.Deadline,operation);ChargeContentWork(amount,ref work,operation);},operation);
            if (!recording.Isolated || recording.ColorSpace is null && recording.ColorSpaceHandle is null) throw new ArgumentException("A mask requires an isolated group with an explicit blending space.", nameof(group));
            var kind = options?.Kind ?? PdfSoftMaskKind.Alpha;
            if (kind is not PdfSoftMaskKind.Alpha and not PdfSoftMaskKind.Luminosity) throw new ArgumentOutOfRangeException(nameof(options.Kind));
            var gray = options?.BackdropGray ?? 0; var red = options?.BackdropRed ?? 0;
            var green = options?.BackdropGreen ?? 0; var blue = options?.BackdropBlue ?? 0;
            var components = options?.BackdropComponents ?? default;
            var arity = recording.ColorSpaceHandle?.Components ?? BlendingComponents(recording.ColorSpace!.Value);
            TransparencyChannel(gray, nameof(options.BackdropGray)); TransparencyChannel(red, nameof(options.BackdropRed));
            TransparencyChannel(green, nameof(options.BackdropGreen)); TransparencyChannel(blue, nameof(options.BackdropBlue));
            if (!components.IsEmpty && (gray != 0 || red != 0 || green != 0 || blue != 0 || components.Length != arity)
                || components.IsEmpty && (kind == PdfSoftMaskKind.Alpha && (gray != 0 || red != 0 || green != 0 || blue != 0)
                    || arity == 1 && (red != 0 || green != 0 || blue != 0)
                    || arity == 3 && gray != 0 || arity == 4 && (gray != 0 || red != 0 || green != 0 || blue != 0)))
                throw new ArgumentException("Backdrop components do not match the selected mask model.", nameof(options));
            RequireCapacity(this.options.MaxSoftMasks, (long)softMaskCount + copiedSoftMasks + 1, "MaxSoftMasks", operation);
            var storage = 512L + (components.IsEmpty ? 0 : 32 + components.Length * 16L);
            RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
            liveStorage += storage;
            MaskDefinition? mask = null; PdfSoftMask? handle = null;
            decimal[]? owned = null;
            try
            {
                if (!components.IsEmpty)
                {
                    owned = new decimal[arity];
                    for (var i = 0; i < arity; i++)
                    {
                        CheckBoundary(cancellationToken, started, this.options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                        var value = components.Span[i]; ValidateColorComponent(recording.ColorSpaceHandle, i, value, nameof(options.BackdropComponents));
                        if (kind == PdfSoftMaskKind.Alpha && value != 0)
                            throw new ArgumentException("Alpha masks require zero backdrop components.", nameof(options));
                        owned[i] = value;
                    }
                }
                mask = new MaskDefinition { Group = recording, Kind = kind, Gray = gray, Red = red, Green = green, Blue = blue, BackdropComponents = owned };
                handle = new PdfSoftMask(this, mask);
                CheckBoundary(cancellationToken, started, this.options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                mask.Next = softMasks; softMasks = mask; softMaskCount++;
                return handle;
            }
            catch { handle = null; if (mask is not null) mask.BackdropComponents = null; mask = null; owned = null; liveStorage -= storage; throw; }
        }
        finally { ExitOperation(); }
    }

    private static void TransparencyChannel(decimal channel, string name)
    {
        if (channel < 0 || channel > 1 || decimal.Round(channel, 6) != channel) throw new ArgumentOutOfRangeException(name);
    }

    private static int BlendingComponents(PdfBlendingColorSpace space)
        => space == PdfBlendingColorSpace.DeviceGray ? 1 : space == PdfBlendingColorSpace.DeviceRgb ? 3 : 4;

    private ColorSpaceDefinition RequireBlendingColorSpace(PdfColorSpace space)
    {
        var definition = RequireColorSpace(space);
        if (definition.Kind is not (ColorSpaceKind.Gray or ColorSpaceKind.Rgb or ColorSpaceKind.Cmyk or ColorSpaceKind.CalGray or ColorSpaceKind.CalRgb or ColorSpaceKind.IccBased)
            || definition.Kind == ColorSpaceKind.IccBased && (!definition.Profile!.SourceCapability || !definition.Profile.DestinationCapability))
            throw new ArgumentException("The color space does not support blending in both directions.", nameof(space));
        return definition;
    }

    private void DropSoftMaskColorData()
    {
        for (var mask = softMasks; mask is not null; mask = mask.Next) mask.BackdropComponents = null;
    }

    internal void SetPageBlendingColorSpace(object identity, PdfColorSpace space, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "SetBlendingColorSpace", token, AuthorizationAccess.General);
        var definition = RequireBlendingColorSpace(space);
        var page = pages[ResolvePage(identity)];
        if (page.Copied is not null) throw new InvalidOperationException("A copied page preserves its source blending group.");
        op.Commit(); page.BlendingColorSpaceHandle = definition; page.UsesTransparency = true; transparencyPageDeclared = true;
    }

    internal void SetPageBlendingColorSpace(object identity, PdfBlendingColorSpace space, CancellationToken token)
    {
        const string operation = "SetBlendingColorSpace";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
            var page = pages[ResolvePage(identity)];
            if (page.Copied is not null) throw new InvalidOperationException("A copied page preserves its source blending group.");
            if (space is not PdfBlendingColorSpace.DeviceGray and not PdfBlendingColorSpace.DeviceRgb and not PdfBlendingColorSpace.DeviceCmyk) throw new ArgumentOutOfRangeException(nameof(space));
            var deviceMask = AdmitAuthoredDeviceColor(BlendingComponents(space), operation);
            CheckBoundary(token, started, options.Deadline, operation);
            page.BlendingColorSpace = space; page.BlendingColorSpaceHandle = null; page.UsesTransparency = true; transparencyPageDeclared = true; colorDeviceMask |= deviceMask;
        }
        finally { ExitOperation(); }
    }

    internal void AppendTransparency(object identity, PdfTransparencyOptions? selected, CancellationToken token)
    {
        const string operation = "SetTransparency";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(16, ref work, operation);
            var surface = ResolveDrawingSurface(identity);
            var stroke = selected?.StrokingAlpha ?? 1; var fill = selected?.NonstrokingAlpha ?? 1;
            var blend = selected?.BlendMode ?? PdfBlendMode.Normal; var shape = selected?.AlphaIsShape ?? false;
            var knockout = selected?.TextKnockout ?? true; var handle = selected?.SoftMask;
            TransparencyChannel(stroke, nameof(selected.StrokingAlpha)); TransparencyChannel(fill, nameof(selected.NonstrokingAlpha));
            if (blend < PdfBlendMode.Normal || blend > PdfBlendMode.Luminosity) throw new ArgumentOutOfRangeException(nameof(selected.BlendMode));
            MaskDefinition? mask = null;
            if (handle is not null)
            {
                if (!ReferenceEquals(handle.Owner, this) || handle.Identity is not MaskDefinition definition)
                    throw new ArgumentException("Mask belongs to a different builder.", nameof(selected));
                mask = definition;
            }
            if (surface is PatternDefinition { PaintType: PdfTilingPaintType.Uncolored } && mask?.Group.ColorFree == false)
                throw new ArgumentException("An uncolored cell requires color-free mask dependencies.", nameof(selected));
            RequireCapacity(options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + 1, "MaxTransparencyStates", operation);
            var reserve = TransparencyAppendStorage(surface, operation) + 512;
            var nextInvocations = checked((surface.Content?.TransparencyInvocations ?? 0) + (mask?.Group.Invocations ?? 0));
            var nextExecuted = checked((surface.Content?.ExecutedGroupCommands ?? 0) + (mask?.Group.ExecutedCommands ?? 0));
            var nextDepth = Math.Max(surface.Content?.TransparencyDepth ?? 0, mask?.Group.InvocationDepth ?? 0);
            RequireCapacity(options.MaxTransparencyInvocations, nextInvocations + (surface is GroupRecording ? 1L : 0), "MaxTransparencyInvocations", operation);
            RequireCapacity(options.MaxTransparencyDepth, nextDepth + (surface is GroupRecording ? 1L : 0), "MaxTransparencyDepth", operation);
            RequireCapacity(options.MaxContentCommandsPerPage, checked(DrawingCommandCount(surface) + 1 + (mask?.Group.ExecutedCommands ?? 0)), "MaxContentCommandsPerPage", operation);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, reserve, "MaxAccountedStorageBytes", operation);
            liveStorage += reserve;
            TransparencyState? state = null;
            try
            {
                state = new TransparencyState { Id = transparencyStateCount + 1, Stroke = stroke, Fill = fill,
                    Blend = blend, Shape = shape, TextKnockout = knockout, Mask = mask,
                    ResourceKey = ScopeTransparencyKey(surface, null, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }) };
                var content = surface.Content ?? new PageContent();
                var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
                CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                var candidate = new VectorCommand(VectorOperator.Transparency, 0, 0, default, 0, 0, 0, 0, Transparency: state);
                candidate = PreparePatternCommand(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                AdmitAuthoredPatternAppend(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                using var revisions=StageStructureContentRevision(surface,amount=>{CheckBoundary(token,started,options.Deadline,operation);ChargeContentWork(amount,ref work,operation);},()=>CheckBoundary(token,started,options.Deadline,operation),operation);
                CommitTransparencyCommand(surface, content, chunk, candidate);revisions?.Apply();
                content.TransparencyInvocations = nextInvocations; content.TransparencyDepth = nextDepth;
                content.ExecutedGroupCommands = nextExecuted;
                if (surface is GroupRecording parent)
                { parent.Invocations = nextInvocations + 1; parent.InvocationDepth = nextDepth + 1; }
                state.Next = transparencyStates; transparencyStates = state; transparencyStateCount++;
            }
            catch { state = null; liveStorage -= reserve; throw; }
        }
        finally { ExitOperation(); }
    }

    internal void AppendColor(object identity, VectorOperator kind, decimal first, decimal second, decimal third, CancellationToken token)
    {
        var operation = kind switch { VectorOperator.FillGray => "SetFillGray", VectorOperator.StrokeGray => "SetStrokeGray", VectorOperator.FillRgb => "SetFillRgb", _ => "SetStrokeRgb" };
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(8, ref work, operation);
            var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
            TransparencyChannel(first, "first"); TransparencyChannel(second, "second"); TransparencyChannel(third, "third");
            var colorBit = AdmitAuthoredDeviceColor(kind is VectorOperator.FillGray or VectorOperator.StrokeGray ? 1 : 3, operation);
            var reserve = TransparencyAppendStorage(surface, operation);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, reserve, "MaxAccountedStorageBytes", operation);
            liveStorage += reserve;
            try
            {
                var content = surface.Content ?? new PageContent();
                var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
                CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                var candidate = new VectorCommand(kind, first, second, default, third, 0, 0, 0);
                candidate = PreparePatternCommand(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                AdmitAuthoredPatternAppend(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                using var revisions=StageStructureContentRevision(surface,amount=>{CheckBoundary(token,started,options.Deadline,operation);ChargeContentWork(amount,ref work,operation);},()=>CheckBoundary(token,started,options.Deadline,operation),operation);
                CommitTransparencyCommand(surface, content, chunk, candidate);revisions?.Apply();
                colorDeviceMask |= colorBit;
            }
            catch { liveStorage -= reserve; throw; }
        }
        finally { ExitOperation(); }
    }

    internal void AppendTransparencyGroup(object identity, PdfTransparencyGroup group, decimal a, decimal b,
        decimal c, decimal d, decimal e, decimal f, CancellationToken token)
    {
        const string operation = "DrawTransparencyGroup";
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(32, ref work, operation);
            var surface = ResolveDrawingSurface(identity); var recording = RequireGroup(group);
            RequireStructureObjectPlacement(surface,recording,amount=>{CheckBoundary(token,started,options.Deadline,operation);ChargeContentWork(amount,ref work,operation);},operation);
            if (surface is PatternDefinition { PaintType: PdfTilingPaintType.Uncolored } && !recording.ColorFree)
                throw new ArgumentException("An uncolored cell requires a color-free group.", nameof(group));
            Coordinate(a); Coordinate(b); Coordinate(c); Coordinate(d); Coordinate(e); Coordinate(f);
            AdmitTransparencyPlacement(surface, recording, new(a, b, c, d, e, f), amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); });
            Corner(recording.Left, recording.Bottom); Corner(recording.Right, recording.Bottom);
            Corner(recording.Left, recording.Top); Corner(recording.Right, recording.Top);
            var depth = recording.InvocationDepth + (surface is GroupRecording ? 1 : 0);
            RequireCapacity(options.MaxTransparencyDepth, depth, "MaxTransparencyDepth", operation);
            var wrapper = surface is Page page ? PageOriginalWrapperDepth(page) : 0;
            RequireCapacity(options.MaxGraphicsStateDepth, (surface.Content?.Depth ?? 0) + wrapper + 1L + (recording.Content?.MaximumDepth ?? 0), "MaxGraphicsStateDepth", operation);
            var reserve = TransparencyAppendStorage(surface, operation) + 256;
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, reserve, "MaxAccountedStorageBytes", operation);
            var invocations = checked(recording.Invocations + (surface.Content?.TransparencyInvocations ?? 0));
            var executedCommands = checked((surface.Content?.ExecutedGroupCommands ?? 0) + recording.ExecutedCommands);
            RequireCapacity(options.MaxContentCommandsPerPage, checked(DrawingCommandCount(surface) + 4 + recording.ExecutedCommands), "MaxContentCommandsPerPage", operation);
            RequireCapacity(options.MaxTransparencyInvocations, invocations + (surface is GroupRecording ? 1L : 0), "MaxTransparencyInvocations", operation);
            liveStorage += reserve;
            try
            {
                var content = surface.Content ?? new PageContent();
                var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
                var key = ScopeTransparencyKey(surface, recording, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); });
                CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(1, ref work, operation);
                var candidate = new VectorCommand(VectorOperator.Group, a, b, default, c, d, e, f, Group: recording, ResourceKey: key);
                candidate = PreparePatternCommand(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                AdmitAuthoredPatternAppend(surface, candidate, amount => { CheckBoundary(token, started, options.Deadline, operation); ChargeContentWork(amount, ref work, operation); }, operation);
                using var revisions=StageStructureContentRevision(surface,amount=>{CheckBoundary(token,started,options.Deadline,operation);ChargeContentWork(amount,ref work,operation);},()=>CheckBoundary(token,started,options.Deadline,operation),operation);
                CommitTransparencyCommand(surface, content, chunk, candidate);revisions?.Apply();
                content.NativeExtraCommands += 3; content.ExecutedGroupCommands = executedCommands;
                content.TransparencyInvocations = invocations; content.TransparencyDepth = Math.Max(content.TransparencyDepth, recording.InvocationDepth);
                content.MaximumDepth = Math.Max(content.MaximumDepth, content.Depth + 1 + (recording.Content?.MaximumDepth ?? 0));
                if (surface is GroupRecording enclosing)
                {
                    enclosing.InvocationDepth = Math.Max(enclosing.InvocationDepth, depth);
                    enclosing.Invocations = invocations + 1;
                }
            }
            catch { liveStorage -= reserve; throw; }
        }
        finally { ExitOperation(); }
        static void Coordinate(decimal value)
        {
            if (value < -1_000_000m || value > 1_000_000m || decimal.Round(value, 6) != value) throw new ArgumentOutOfRangeException(nameof(group));
        }
        void Corner(decimal x, decimal y) { Coordinate(checked(a * x + c * y + e)); Coordinate(checked(b * x + d * y + f)); }
    }

    private long DrawingCommandCount(DrawingSurface surface)
        => surface is Page page ? PageCommandCount(page) : (surface.Content?.Count ?? 0) + (surface.Content?.NativeExtraCommands ?? 0) + (surface.Content?.ExecutedGroupCommands ?? 0);

    private long TransparencyAppendStorage(DrawingSurface surface, string operation)
    {
        if (surface.Content?.HasPath == true) throw new InvalidOperationException("Graphics-state operations require a terminated path.");
        var count = DrawingCommandCount(surface);
        RequireCapacity(options.MaxContentCommandsPerPage, count + 1, "MaxContentCommandsPerPage", operation);
        return (surface.Content is null ? 512 : 0) + (surface.Content?.Last is null || surface.Content.Last.Count == 32 ? 8192 : 0);
    }

    private void CommitTransparencyCommand(DrawingSurface surface, PageContent content, CommandChunk chunk, VectorCommand command)
    {
        if (chunk != content.Last)
        {
            if (content.Last is null) content.First = chunk; else content.Last.Next = chunk;
            content.Last = chunk;
        }
        chunk.Commands[chunk.Count++] = command; content.Count++;
        if (surface.Content is null && surface is Page) contentPageCount++;
        surface.Content = content; CommitPatternCellData(surface, command); surface.UsesTransparency = true; transparencyPageDeclared = true;
    }

    private static int FormatTransparencyCommand(VectorCommand command, Span<char> target)
    {
        if (command.Operator == VectorOperator.OptionalEnd) return Append(target, 0, "EMC\n");
        if (command.Operator == VectorOperator.OptionalBegin)
        {
            var n = Append(target, 0, "/OC /"); n = Append(target, n, command.ResourceKey!);
            return Append(target, n, " BDC\n");
        }
        if (command.Operator == VectorOperator.RenderingIntent) return FormatRenderingIntent(command, target);
        if (command.Operator is VectorOperator.FillCmyk or VectorOperator.StrokeCmyk or VectorOperator.FillColor or VectorOperator.StrokeColor)
            return FormatGeneralColorCommand(command, target);
        if (command.Operator is VectorOperator.FillPattern or VectorOperator.StrokePattern or VectorOperator.Shading)
            return FormatPatternCommand(command, target);
        var length = 0;
        if (command.Operator == VectorOperator.Transparency)
        {
            length = Append(target, 0, "/");
            if (command.Transparency!.ResourceKey is { } stateKey) length = Append(target, length, stateKey);
            else { length = Append(target, length, "TrS"); length = AppendNumber(target, length, command.Transparency.Id); }
            return Append(target, length, " gs\n");
        }
        if (command.Operator == VectorOperator.Group)
        {
            length = Append(target, 0, "q\n");
            length = TransparencyComponent(target, length, command.X); length = TransparencyComponent(target, length, command.Y); length = TransparencyComponent(target, length, command.X2); length = TransparencyComponent(target, length, command.Y2); length = TransparencyComponent(target, length, command.X3); length = TransparencyComponent(target, length, command.Y3);
            length = Append(target, length, "cm\n/");
            if (command.ResourceKey is { } groupKey) length = Append(target, length, groupKey);
            else { length = Append(target, length, "TrG"); length = AppendNumber(target, length, command.Group!.Id); }
            return Append(target, length, " Do\nQ\n");
        }
        length = TransparencyComponent(target, length, command.X);
        if (command.Operator is VectorOperator.FillRgb or VectorOperator.StrokeRgb) { length = TransparencyComponent(target, length, command.Y); length = TransparencyComponent(target, length, command.X2); }
        return Append(target, length, command.Operator switch { VectorOperator.FillGray => "g\n", VectorOperator.StrokeGray => "G\n", VectorOperator.FillRgb => "rg\n", _ => "RG\n" });

    }

    private static int TransparencyComponent(Span<char> target, int length, decimal value)
    {
        length += Scalar(value, target[length..]); target[length++] = ' '; return length;
    }
}
