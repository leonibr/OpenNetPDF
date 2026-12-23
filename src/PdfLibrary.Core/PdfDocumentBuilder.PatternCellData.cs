namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private string PatternFontKey(DrawingSurface surface, Action<long> charge, int pending = 0)
    {
        var count = pending;
        for (var entry = surface.Fonts; entry is not null; entry = entry.Next) { charge(1); count++; }
        charge(64); return "PcF" + checked(count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private string PatternImageKey(DrawingSurface surface, Action<long> charge)
    {
        var count = 0;
        for (var entry = surface.Images; entry is not null; entry = entry.Next) { charge(1); count++; }
        charge(64); return "PcIm" + checked(count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private VectorCommand PreparePatternCommand(DrawingSurface surface, VectorCommand command, Action<long> charge, string operation)
    {
        if (surface is not PatternDefinition) return command;
        const long scratch = 4096;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, scratch, "MaxAccountedStorageBytes", operation); liveStorage += scratch;
        long bytes = 0;
        try
        {
            if (command.Paragraph is { } paragraph)
                foreach (var part in ParagraphCommandFragments(paragraph, charge, admission: true)) Count(part);
            else if (command.Text?.Shaped is not null)
                foreach (var part in ShapedCommandFragments(command, charge, admission: true)) Count(part);
            else if (command.Text is { } run)
            {
                // Stable cell-local font names make this count independent of the
                // later reachable font inventory and CID assignment.
                Span<char> buffer = stackalloc char[256];
                var n = Append(buffer, 0, "q\nBT\n/"); n = Append(buffer, n, run.ResourceKey!);
                n = Append(buffer, n, " "); n += Scalar(run.Size, buffer[n..]);
                n = Append(buffer, n, " Tf\n1 0 0 1 "); n += Scalar(command.X, buffer[n..]);
                n = Append(buffer, n, " "); n += Scalar(command.Y, buffer[n..]); n = Append(buffer, n, " Tm\n<");
                Count(buffer[..n]); charge(run.Codes.Length);
                bytes = checked(bytes + (run.Use.Font.Metrics!.IsCff ? 2L : 4L) * run.Codes.Length + "> Tj\nET\nQ\n".Length);
            }
            else
            {
                Span<char> buffer = stackalloc char[512]; charge(512);
                var n = command.Operator == VectorOperator.Image ? FormatImageCommand(command, buffer) : FormatCommand(command, buffer);
                Count(buffer[..n]);
            }
            RequireCapacity(options.MaxPatternDataBytes - patternDataBytes - copiedPatternDataBytes, bytes, "MaxPatternDataBytes", operation);
            return command with { PatternCellBytes = bytes };
        }
        finally { liveStorage -= scratch; }
        void Count(ReadOnlySpan<char> part) { charge(part.Length); bytes = checked(bytes + part.Length); }
    }

    private void CommitPatternCellData(DrawingSurface surface, VectorCommand command)
    {
        if (surface is Page) InvalidateStructureAuthoringClaim();
        if (surface is not PatternDefinition pattern) return;
        pattern.DecodedBytes += command.PatternCellBytes; patternDataBytes += command.PatternCellBytes;
    }
}
