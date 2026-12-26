namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void AppendRenderingIntent(object identity, PdfRenderingIntent intent, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "SetRenderingIntent", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        if (intent is < PdfRenderingIntent.RelativeColorimetric or > PdfRenderingIntent.Saturation)
            throw new ArgumentOutOfRangeException(nameof(intent));
        op.Reserve(TransparencyAppendStorage(surface, op.Name));
        AppendColorCandidate(surface, new(VectorOperator.RenderingIntent, (int)intent, 0, default, 0, 0, 0, 0), op);
    }

    internal void AppendOverprint(object identity, PdfOverprintOptions selected, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "SetOverprint", token, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(selected);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        var stroke = selected.Stroking; var fill = selected.Nonstroking; var mode = selected.Mode;
        if (mode is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(selected.Mode));
        RequireCapacity(options.MaxTransparencyStates, transparencyStateCount + (long)copiedTransparencyStates + 1, "MaxTransparencyStates", op.Name);
        op.Reserve(TransparencyAppendStorage(surface, op.Name) + 512); op.Charge(1);
        TransparencyState? state = new() { Id = transparencyStateCount + 1, Stroke = 1, Fill = 1,
            Blend = PdfBlendMode.Normal, Shape = false, TextKnockout = true, OverprintOnly = true,
            StrokeOverprint = stroke, FillOverprint = fill, OverprintMode = mode,
            ResourceKey = ScopeTransparencyKey(surface, null, op.Charge) };
        var candidate = new VectorCommand(VectorOperator.Transparency, 0, 0, default, 0, 0, 0, 0, Transparency: state);
        try
        {
            AppendColorCandidate(surface, candidate, op);
            state.Next = transparencyStates; transparencyStates = state; transparencyStateCount++;
        }
        finally { candidate = default; state = null; }
    }

    private static string RenderingIntentName(PdfRenderingIntent intent) => intent switch
    {
        PdfRenderingIntent.RelativeColorimetric => "RelativeColorimetric",
        PdfRenderingIntent.AbsoluteColorimetric => "AbsoluteColorimetric",
        PdfRenderingIntent.Perceptual => "Perceptual",
        _ => "Saturation"
    };

    private static int FormatRenderingIntent(VectorCommand command, Span<char> buffer)
    {
        var length = Append(buffer, 0, "/"); length = Append(buffer, length, RenderingIntentName((PdfRenderingIntent)(int)command.X));
        return Append(buffer, length, " ri\n");
    }
}
