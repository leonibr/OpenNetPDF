namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static void ValidateColorComponent(ColorSpaceDefinition? definition, int index, decimal value, string name)
    {
        PatternNumber(value, name);
        var lower = definition?.Kind == ColorSpaceKind.Lab ? index == 0 ? 0 : definition.Range[(index - 1) * 2] : 0;
        var upper = definition?.Kind == ColorSpaceKind.Indexed ? definition.HighestIndex
            : definition?.Kind == ColorSpaceKind.Lab ? index == 0 ? 100 : definition.Range[(index - 1) * 2 + 1] : 1;
        if (value < lower || value > upper || definition?.Kind == ColorSpaceKind.Indexed && decimal.Truncate(value) != value)
            throw new ArgumentOutOfRangeException(name);
    }
    internal void AppendGeneralColor(object identity, PdfColorSpace space, ReadOnlyMemory<decimal> components, bool stroke, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, stroke ? "SetStrokeColor" : "SetFillColor", token, AuthorizationAccess.General);
        var definition = RequireColorSpace(space); var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        if (components.Length != definition.Components) throw new ArgumentException("Components do not match the color space.", nameof(components));
        decimal a = 0, b = 0, c = 0, d = 0;
        decimal[]? extended = null;
        try
        {
        if (components.Length > 4) extended = op.Copy(components);
        for (var i = 0; i < components.Length; i++)
        {
            op.Charge(1); var value = extended is null ? components.Span[i] : extended[i]; PatternNumber(value, nameof(components));
            var lower = definition.Kind == ColorSpaceKind.Lab ? i == 0 ? 0 : definition.Range[(i - 1) * 2] : 0;
            var upper = definition.Kind == ColorSpaceKind.Indexed ? definition.HighestIndex
                : definition.Kind == ColorSpaceKind.Lab ? i == 0 ? 100 : definition.Range[(i - 1) * 2 + 1] : 1;
            if (value < lower || value > upper) throw new ArgumentOutOfRangeException(nameof(components));
            if (definition.Kind == ColorSpaceKind.Indexed && decimal.Truncate(value) != value)
                throw new ArgumentOutOfRangeException(nameof(components));
            if (i == 0) a = value; else if (i == 1) b = value; else if (i == 2) c = value; else d = value;
        }
        var kind = definition.Kind switch
        {
            ColorSpaceKind.Gray => stroke ? VectorOperator.StrokeGray : VectorOperator.FillGray,
            ColorSpaceKind.Rgb => stroke ? VectorOperator.StrokeRgb : VectorOperator.FillRgb,
            ColorSpaceKind.Cmyk => stroke ? VectorOperator.StrokeCmyk : VectorOperator.FillCmyk,
            _ => stroke ? VectorOperator.StrokeColor : VectorOperator.FillColor
        };
        var indirect = kind is VectorOperator.FillColor or VectorOperator.StrokeColor;
        RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(surface) + (indirect ? 2 : 1), "MaxContentCommandsPerPage", op.Name);
        var reserve = TransparencyAppendStorage(surface, op.Name) + (indirect ? 256 : 0); op.Reserve(reserve);
        var key = indirect ? PatternScopeKey(surface, "ColorSpace", "Cs", definition.Id, op.Charge) : null;
        var candidate = new VectorCommand(kind, a, b, default, c, d, 0, 0, ResourceKey: key, ColorSpace: definition, ColorComponents: extended);
        try { AppendColorCandidate(surface, candidate, op); }
        finally { candidate = default; }
        }
        finally { extended = null; }
    }

    internal void AppendCmyk(object identity, decimal cyan, decimal magenta, decimal yellow, decimal black, bool stroke, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, stroke ? "SetStrokeCmyk" : "SetFillCmyk", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        TransparencyChannel(cyan, nameof(cyan)); TransparencyChannel(magenta, nameof(magenta));
        TransparencyChannel(yellow, nameof(yellow)); TransparencyChannel(black, nameof(black));
        _ = AdmitAuthoredDeviceColor(4, op.Name);
        op.Reserve(TransparencyAppendStorage(surface, op.Name));
        AppendColorCandidate(surface, new(stroke ? VectorOperator.StrokeCmyk : VectorOperator.FillCmyk,
            cyan, magenta, default, yellow, black, 0, 0), op);
    }

    private void AppendColorCandidate(DrawingSurface surface, VectorCommand candidate, PatternOperation op)
    {
        candidate = PreparePatternCommand(surface, candidate, op.Charge, op.Name);
        AdmitAuthoredPatternAppend(surface, candidate, op.Charge, op.Name);
        var content = surface.Content ?? new PageContent();
        var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
        using var revisions=StageStructureContentRevision(surface,op.Charge,op.Check,op.Name);
        op.Charge(2); op.Commit(); CommitTransparencyCommand(surface, content, chunk, candidate);
        revisions?.Apply();
        if (candidate.Operator is VectorOperator.FillCmyk or VectorOperator.StrokeCmyk) colorDeviceMask |= 4;
        if (candidate.Operator is VectorOperator.FillColor or VectorOperator.StrokeColor) content.NativeExtraCommands++;
    }

    private static int FormatGeneralColorCommand(VectorCommand command, Span<char> target)
    {
        var stroke = command.Operator is VectorOperator.StrokeColor or VectorOperator.StrokeCmyk;
        var general = command.Operator is VectorOperator.FillColor or VectorOperator.StrokeColor;
        var length = 0;
        if (general) { length = Append(target, 0, "/"); length = Append(target, length, command.ResourceKey!); length = Append(target, length, stroke ? " CS\n" : " cs\n"); }
        var count = general ? command.ColorSpace!.Components : 4;
        for (var i = 0; i < count; i++)
            length = TransparencyComponent(target, length, command.ColorComponents is { } values ? values[i]
                : i == 0 ? command.X : i == 1 ? command.Y : i == 2 ? command.X2 : command.Y2);
        return Append(target, length, general ? stroke ? " SCN\n" : " scn\n" : stroke ? "K\n" : "k\n");
    }
}
