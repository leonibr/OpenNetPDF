namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record PatternDefinition : DrawingSurface
    {
        internal required int Id;
        internal PdfTilingPaintType PaintType;
        internal PdfTilingType TilingType;
        internal decimal[] Bounds = [], Matrix = [];
        internal decimal XStep, YStep;
        internal ShadingDefinition? Shading;
        internal TransparencyState? Override;
        internal PdfPattern? Handle;
        internal PatternDefinition? Next;
        internal int Object, DependencyDepth = 1;
        internal bool Used;
        internal long ObjectBytes, DecodedBytes;
    }

    private PatternDefinition? patterns;

    private void ReleasePatternDefinitions()
    {
        for (var p = patterns; p is not null;)
        {
            var next = p.Next; p.Next = null; p.Content = null; p.Fonts = null; p.Images = null; p.DefaultColors = null;
            p.Bounds = []; p.Matrix = []; p.Shading = null; p.Override = null; p = next;
        }
        for (var s = patternShadings; s is not null;)
        {
            var next = s.Next; s.Next = null; s.Function = null; s.Payload = [];
            s.Bounds = []; s.Background = []; s.Coordinates = []; s.Domain = []; s.Matrix = []; s.Decode = []; s.ColorSpaceHandle = null; s = next;
        }
        for (var f = patternFunctions; f is not null;)
        {
            var next = f.Next; f.Next = null; f.Children = []; f.Payload = []; f.Domain = []; f.Range = [];
            f.C0 = []; f.C1 = []; f.Encode = []; f.Decode = []; f.Bounds = []; f.Size = []; f = next;
        }
        patterns = null; patternShadings = null; patternFunctions = null;
        patternCount = patternShadingCount = patternFunctionCount = 0; patternDataBytes = 0;
        copiedPatternCount = copiedShadingCount = copiedFunctionCount = 0; copiedPatternDataBytes = 0;
    }

    private PatternDefinition RequirePattern(PdfPattern handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!ReferenceEquals(handle.Owner, this) || handle.Identity is not PatternDefinition definition || !ReferenceEquals(definition.Handle, handle))
            throw new ArgumentException("Pattern belongs to a different builder.", nameof(handle));
        return definition;
    }

    public PdfTilingPatternBuilder BeginTilingPattern(PdfTilingPatternOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "BeginTilingPattern", cancellationToken, AuthorizationAccess.General);
        RequireStructurePatternAddition(op.Charge, op.Name);
        ArgumentNullException.ThrowIfNull(options);
        if (options.PaintType is not PdfTilingPaintType.Colored and not PdfTilingPaintType.Uncolored ||
            options.TilingType is < PdfTilingType.ConstantSpacing or > PdfTilingType.ConstantSpacingFaster)
            throw new ArgumentOutOfRangeException(nameof(options));
        RequireCapacity(this.options.MaxPatterns, (long)patternCount + copiedPatternCount + 1, "MaxPatterns", op.Name);
        op.Reserve(2048); var bounds = PatternBounds(options.Bounds, op); var matrix = PatternMatrix(options.Matrix, op);
        var x = options.XStep; var y = options.YStep; PatternNumber(x, nameof(options.XStep)); PatternNumber(y, nameof(options.YStep));
        if (x == 0 || y == 0) throw new ArgumentOutOfRangeException(nameof(options));
        var definition = new PatternDefinition { Id = patternCount + 1, PaintType = options.PaintType, TilingType = options.TilingType,
            Bounds = bounds, Matrix = matrix, XStep = x, YStep = y, Content = new PageContent() };
        var recording = new PdfTilingPatternBuilder(this, definition);
        op.Charge(2); op.Commit(); definition.Next = patterns; patterns = definition; patternCount++; return recording;
    }

    internal PdfPattern CompleteTilingPattern(object identity, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "Complete", token, AuthorizationAccess.General);
        if (ResolveDrawingSurface(identity) is not PatternDefinition definition) throw new ArgumentException("A pattern recording is required.", nameof(identity));
        if (definition.OptionalContentDepth != 0) throw new InvalidOperationException("Optional-content markers must be balanced before completion.");
        if (definition.Content is { } content && (content.HasPath || content.Depth != 0)) throw new InvalidOperationException("Pattern paths and graphics state must be balanced.");
        RequireCapacity(options.MaxPatternDepth, definition.DependencyDepth, "MaxPatternDepth", op.Name);
        op.Reserve(256); var handle = new PdfPattern(this, definition);
        TraverseAuthoredPatterns(definition, null, op.Charge, op.Name);
        op.Charge(2); op.Commit(); definition.Handle = handle; return handle;
    }

    public PdfPattern AddShadingPattern(PdfShading shading, ReadOnlyMemory<decimal> matrix,
        PdfTransparencyOptions? transparency = null, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddShadingPattern", cancellationToken, AuthorizationAccess.General);
        RequireStructurePatternAddition(op.Charge, op.Name);
        var selected = RequireShading(shading);
        RequireCapacity(options.MaxPatterns, (long)patternCount + copiedPatternCount + 1, "MaxPatterns", op.Name);
        RequireCapacity(options.MaxPatternDepth, selected.Depth + 1L, "MaxPatternDepth", op.Name);
        op.Reserve(768); var transform = PatternMatrix(matrix, op); TransparencyState? state = null;
        if (transparency is not null)
        {
            var stroke = transparency.StrokingAlpha; var fill = transparency.NonstrokingAlpha;
            var blend = transparency.BlendMode; var shape = transparency.AlphaIsShape; var knockout = transparency.TextKnockout;
            TransparencyChannel(stroke, nameof(transparency)); TransparencyChannel(fill, nameof(transparency));
            if (stroke != 1 || !knockout) throw new ArgumentException("Shading overrides require default stroking alpha and text knockout.", nameof(transparency));
            if (blend is < PdfBlendMode.Normal or > PdfBlendMode.Luminosity) throw new ArgumentOutOfRangeException(nameof(transparency));
            MaskDefinition? mask = null;
            if (transparency.SoftMask is { } maskHandle)
            {
                if (!ReferenceEquals(maskHandle.Owner, this) || maskHandle.Identity is not MaskDefinition found) throw new ArgumentException("Mask belongs to a different builder.", nameof(transparency));
                mask = found;
            }
            RequireCapacity(options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + 1, "MaxTransparencyStates", op.Name);
            op.Reserve(512); state = new() { Id = transparencyStateCount + 1, Stroke = 1, Fill = fill, Blend = blend, Shape = shape, TextKnockout = true, Mask = mask };
        }
        var definition = new PatternDefinition { Id = patternCount + 1, PaintType = PdfTilingPaintType.Colored,
            Matrix = transform, Shading = selected, Override = state, DependencyDepth = checked(selected.Depth + 1) };
        var handle = new PdfPattern(this, definition); definition.Handle = handle;
        TraverseAuthoredPatterns(definition, null, op.Charge, op.Name);
        op.Charge(4); op.Commit();
        if (state is not null) { state.Next = transparencyStates; transparencyStates = state; transparencyStateCount++; }
        definition.Next = patterns; patterns = definition; patternCount++; return handle;
    }

    internal void AppendPattern(object identity, PdfPattern pattern, ReadOnlyMemory<decimal> components, bool stroke, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, stroke ? "SetStrokePattern" : "SetFillPattern", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        var definition = RequirePattern(pattern); var n = components.Length;
        if (definition.PaintType == PdfTilingPaintType.Colored ? n != 0 : n != 1 && n != 3)
            throw new ArgumentException("Components do not match pattern paint type.", nameof(components));
        decimal a = 0, b = 0, c = 0;
        for (var i = 0; i < n; i++) { op.Charge(1); TransparencyChannel(components.Span[i], nameof(components)); }
        if (n > 0) a = components.Span[0]; if (n == 3) { b = components.Span[1]; c = components.Span[2]; }
        var reserve = TransparencyAppendStorage(surface, op.Name) + 256;
        op.Reserve(reserve);
        var content = surface.Content ?? new PageContent(); var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
        var key = PatternScopeKey(surface, "Pattern", "Pt", definition.Id, op.Charge);
        var spaceKey = n == 0 ? null : PatternScopeKey(surface, "ColorSpace", n == 1 ? "PtGray" : "PtRgb", 0, op.Charge);
        var candidate = new VectorCommand(stroke ? VectorOperator.StrokePattern : VectorOperator.FillPattern,
            a, b, default, c, n, 0, 0, ResourceKey: key, Pattern: definition, PatternColorKey: spaceKey);
        candidate = PreparePatternCommand(surface, candidate, op.Charge, op.Name);
        AdmitAuthoredPatternAppend(surface, candidate, op.Charge, op.Name);
        using var revisions=StageStructureContentRevision(surface,op.Charge,op.Check,op.Name);
        op.Charge(2); op.Commit(); CommitTransparencyCommand(surface, content, chunk, candidate); content.NativeExtraCommands++;
        revisions?.Apply();
        if (surface is PatternDefinition parent) parent.DependencyDepth = Math.Max(parent.DependencyDepth, checked(definition.DependencyDepth + 1));
    }

    internal void AppendShading(object identity, PdfShading shading, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "PaintShading", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface); var definition = RequireShading(shading);
        op.Reserve(TransparencyAppendStorage(surface, op.Name) + 256);
        var content = surface.Content ?? new PageContent(); var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
        var key = PatternScopeKey(surface, "Shading", "Sh", definition.Id, op.Charge);
        var candidate = new VectorCommand(VectorOperator.Shading, 0, 0, default, 0, 0, 0, 0, ResourceKey: key, Shading: definition);
        candidate = PreparePatternCommand(surface, candidate, op.Charge, op.Name);
        AdmitAuthoredPatternAppend(surface, candidate, op.Charge, op.Name);
        using var revisions=StageStructureContentRevision(surface,op.Charge,op.Check,op.Name);
        op.Charge(2); op.Commit(); CommitTransparencyCommand(surface, content, chunk, candidate);
        revisions?.Apply();
        if (surface is PatternDefinition parent) parent.DependencyDepth = Math.Max(parent.DependencyDepth, checked(definition.Depth + 1));
    }

    private static bool PatternColorFree(PageContent? content, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); var command = chunk.Commands[i];
            if (command.Operator is VectorOperator.FillGray or VectorOperator.StrokeGray or VectorOperator.FillRgb or VectorOperator.StrokeRgb
                or VectorOperator.FillCmyk or VectorOperator.StrokeCmyk or VectorOperator.FillColor or VectorOperator.StrokeColor or VectorOperator.RenderingIntent
                or VectorOperator.FillPattern or VectorOperator.StrokePattern or VectorOperator.Shading or VectorOperator.Image
                || command.Group is { ColorFree: false } || command.Transparency?.OverprintOnly == true || command.Transparency?.Mask?.Group.ColorFree == false) return false;
        }
        return true;
    }

    private static void RequireColoredSurface(DrawingSurface surface)
    {
        if (surface is PatternDefinition { PaintType: PdfTilingPaintType.Uncolored })
            throw new InvalidOperationException("An uncolored pattern cannot set colors or paint colored resources.");
    }

    private static string PatternScopeKey(DrawingSurface surface, string family, string prefix, int id, Action<long> charge)
    {
        charge(96);
        return surface is Page { Copied: not null } page ? UniqueTransparencyResourceKey(page, family, prefix, id, charge)
            : prefix + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static int FormatPatternCommand(VectorCommand command, Span<char> target)
    {
        var length = 0;
        if (command.Operator == VectorOperator.Shading)
        { length = Append(target, length, "/"); length = Append(target, length, command.ResourceKey!); return Append(target, length, " sh\n"); }
        var stroke = command.Operator == VectorOperator.StrokePattern;
        if (command.PatternColorKey is { } colorKey) { length = Append(target, length, "/"); length = Append(target, length, colorKey); }
        else length = Append(target, length, "/Pattern");
        length = Append(target, length, stroke ? " CS\n" : " cs\n");
        if (command.ColorComponents is { } values)
        { for (var i = 0; i < values.Length; i++) length = TransparencyComponent(target, length, values[i]); }
        else
        {
            if (command.Y2 > 0) length = TransparencyComponent(target, length, command.X);
            if (command.Y2 == 3) { length = TransparencyComponent(target, length, command.Y); length = TransparencyComponent(target, length, command.X2); }
        }
        length = Append(target, length, "/"); length = Append(target, length, command.ResourceKey!);
        return Append(target, length, stroke ? " SCN\n" : " scn\n");
    }
}
