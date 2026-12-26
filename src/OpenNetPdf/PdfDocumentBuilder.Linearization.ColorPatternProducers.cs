namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // origin is supplied only by an actual emitting producer. Count formatters
    // use the same selected width without creating relocation slots.
    private int FormatColorPatternObject(Span<char> buffer, int length, int number, long? origin)
    {
        if (origin is { } at && !saveLinearizationDryRun)
            saveLinearizationCapture?.Begin(number, checked(at + length));
        return AppendNumber(buffer, length, number, saveLinearization is null ? null : "D10");
    }

    private int FormatColorPatternReference(Span<char> buffer, int length, int number, long? origin)
    {
        number = optimizationPlan?.Canonical(number) ?? number;
        if (origin is { } at && !saveLinearizationDryRun)
            saveLinearizationCapture?.Number(number, checked(at + length));
        return AppendNumber(buffer, length, number, saveLinearization is null ? null : "D10");
    }

    private int FormatColorPatternSpace(ColorSpaceDefinition item, Span<char> buffer, int length, long? origin)
    {
        if (item.Kind <= ColorSpaceKind.Cmyk) return FormatColorReference(item, buffer, length);
        length = FormatColorPatternReference(buffer, length, item.Object, origin);
        return Append(buffer, length, " 0 R");
    }

    private long? ColorPatternEmissionOrigin(bool record)
        => record && saveLinearizationCapture is { } capture ? capture.Spool.Position : null;

    private int FormatColorPatternResource(string prefix, int identity, string? key, int target,
        Span<char> buffer, long? origin)
    {
        var length = Append(buffer, 0, " /");
        if (key is not null) length = Append(buffer, length, key);
        else { length = Append(buffer, length, prefix); length = AppendNumber(buffer, length, identity); }
        length = Append(buffer, length, " ");
        length = FormatColorPatternReference(buffer, length, target, origin);
        return Append(buffer, length, " 0 R");
    }

    private void EmitColorPatternResource(string prefix, int identity, string? key, int target,
        Span<char> buffer, TextFragment emit, Action<long> charge, bool record)
    {
        charge(buffer.Length);
        var length = FormatColorPatternResource(prefix, identity, key, target, buffer, ColorPatternEmissionOrigin(record));
        emit(buffer[..length]);
    }
}
