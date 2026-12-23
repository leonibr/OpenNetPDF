namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record DefaultColorMap(ColorSpaceDefinition? Gray, ColorSpaceDefinition? Rgb, ColorSpaceDefinition? Cmyk);

    internal void SetDefaultColorSpaces(object identity, PdfDefaultColorSpaceOptions selected, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, "SetDefaultColorSpaces", token, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(selected);
        var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
        if (surface.Content is { Count: > 0 } || surface is Page { Stamps: not null } || surface is Page { Copied: not null })
            throw new InvalidOperationException("Defaults must be set before content on an authored scope.");
        var gray = selected.Gray is { } g ? RequireColorSpace(g) : null;
        var rgb = selected.Rgb is { } r ? RequireColorSpace(r) : null;
        var cmyk = selected.Cmyk is { } c ? RequireColorSpace(c) : null;
        ValidateDefaultColor(gray, 1, op); ValidateDefaultColor(rgb, 3, op); ValidateDefaultColor(cmyk, 4, op);
        DefaultColorMap? candidate = null; var replaced = surface.DefaultColors is not null;
        try
        {
            if (gray is not null || rgb is not null || cmyk is not null)
            { op.Reserve(256); op.Charge(1); candidate = new(gray, rgb, cmyk); }
            op.Commit(); surface.DefaultColors = candidate; transparencyPageDeclared = true;
            if (replaced) liveStorage -= 256;
        }
        finally { candidate = null; }
    }

    private void ValidateDefaultColor(ColorSpaceDefinition? color, int components, PatternOperation op)
    {
        if (color is null) return;
        op.Charge(1);
        if (color.Components != components || color.Kind is ColorSpaceKind.Lab or ColorSpaceKind.Indexed)
            throw new ArgumentException("A default requires a selected same-arity non-Lab solid color space.", "options");
        RequireCapacity(options.MaxColorSpaceDepth, color.Depth + 1L, "MaxColorSpaceDepth", op.Name);
    }

    private static void MarkDefaultColors(DefaultColorMap? map, Action<long> charge)
    {
        if (map is null) return;
        charge(3); if (map.Gray is { } gray) gray.Used = true;
        if (map.Rgb is { } rgb) rgb.Used = true;
        if (map.Cmyk is { } cmyk) cmyk.Used = true;
    }

    private int FormatDefaultColor(DefaultColorMap map, int index, Span<char> buffer, long? origin = null)
    {
        var color = index == 0 ? map.Gray : index == 1 ? map.Rgb : map.Cmyk;
        if (color is null) return 0;
        var length = Append(buffer, 0, index == 0 ? " /DefaultGray " : index == 1 ? " /DefaultRGB " : " /DefaultCMYK ");
        return FormatColorPatternSpace(color, buffer, length, origin);
    }

    private void EmitDefaultColorResources(DrawingSurface surface, TextFragment emit, Action<long> charge, bool record = false)
    {
        if (surface.DefaultColors is not { } map) return;
        Span<char> buffer = stackalloc char[128];
        for (var i = 0; i < 3; i++) { charge(128); var length = FormatDefaultColor(map, i, buffer, ColorPatternEmissionOrigin(record)); if (length != 0) emit(buffer[..length]); }
    }

    private async ValueTask WriteDefaultColorResourcesAsync(BlankAsyncWriter writer, DrawingSurface surface)
    {
        if (surface.DefaultColors is not { } map) return;
        for (var i = 0; i < 3; i++)
        {
            writer.ChargeGeometry(128); var length = FormatDefaultColor(map, i, writer.Characters!, writer.BytesWritten);
            if (length != 0) await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
    }
}
