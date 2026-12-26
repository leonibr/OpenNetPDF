namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void AppendPatternColor(object identity, PdfPattern pattern, PdfColorSpace underlyingSpace,
        ReadOnlyMemory<decimal> components, bool stroke, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, stroke ? "SetStrokePattern" : "SetFillPattern", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        var definition = RequirePattern(pattern); var color = RequireColorSpace(underlyingSpace);
        if (definition.PaintType != PdfTilingPaintType.Uncolored)
            throw new ArgumentException("An underlying color requires an uncolored pattern.", nameof(pattern));
        if (components.Length != color.Components) throw new ArgumentException("Components do not match the underlying space.", nameof(components));
        RequireCapacity(options.MaxColorSpaceDepth, color.Depth + 1L, "MaxColorSpaceDepth", op.Name);
        decimal[]? values = null;
        VectorCommand candidate = default;
        try
        {
            values = op.Copy(components);
            for (var i = 0; i < values.Length; i++) { op.Charge(1); ValidateColorComponent(color, i, values[i], nameof(components)); }
            op.Reserve(TransparencyAppendStorage(surface, op.Name) + 512);
            var content = surface.Content ?? new PageContent();
            var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
            var key = PatternScopeKey(surface, "Pattern", "Pt", definition.Id, op.Charge);
            var spaceKey = PatternScopeKey(surface, "ColorSpace", "PtCs", color.Id, op.Charge);
            candidate = new(stroke ? VectorOperator.StrokePattern : VectorOperator.FillPattern,
                0, 0, default, 0, values.Length, 0, 0, ResourceKey: key, Pattern: definition,
                PatternColorKey: spaceKey, ColorSpace: color, ColorComponents: values);
            candidate = PreparePatternCommand(surface, candidate, op.Charge, op.Name);
            AdmitAuthoredPatternAppend(surface, candidate, op.Charge, op.Name);
            using var revisions=StageStructureContentRevision(surface,op.Charge,op.Check,op.Name);
            op.Charge(2); op.Commit(); CommitTransparencyCommand(surface, content, chunk, candidate); content.NativeExtraCommands++;
            revisions?.Apply();
            if (surface is PatternDefinition parent) parent.DependencyDepth = Math.Max(parent.DependencyDepth, checked(definition.DependencyDepth + 1));
        }
        finally { candidate = default; values = null; }
    }

    private static bool PreviousPatternColorKey(DrawingSurface surface, string key, CommandChunk stop, int last, Action<long> charge)
    {
        for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); if (ReferenceEquals(chunk, stop) && i == last) return false;
            var previous = chunk.Commands[i].PatternColorKey;
            if (previous is null) continue;
            charge(Math.Max(previous.Length, key.Length));
            if (string.Equals(previous, key, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private int FormatPatternColorResource(VectorCommand command, Span<char> target, long? origin = null)
    {
        var n = Append(target, 0, " /"); n = Append(target, n, command.PatternColorKey!); n = Append(target, n, " [/Pattern ");
        if (command.ColorSpace is { } color) n = FormatColorPatternSpace(color, target, n, origin);
        else n = Append(target, n, command.Y2 == 1 ? "/DeviceGray" : "/DeviceRGB");
        return Append(target, n, "]");
    }
}
