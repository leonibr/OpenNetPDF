namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static VectorCommand? ScopePatternCommand(PageContent? content, PatternDefinition? pattern, ShadingDefinition? shading, int components, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); var command = chunk.Commands[i];
            if (pattern is not null && ReferenceEquals(command.Pattern, pattern)
                || shading is not null && ReferenceEquals(command.Shading, shading)
                || components != 0 && command.PatternColorKey is not null && command.Y2 == components) return command;
        }
        return null;
    }

    private void EmitPatternResources(DrawingSurface surface, CopiedPdfValue? copied, int objectBase,
        CopiedEmitFrame[]? frames, TextFragment emit, Action<long> charge, bool record = false)
    {
        Span<char> buffer = stackalloc char[128];
        emit(" /Pattern <<"); Original("Pattern");
        for (var p = patterns; p is not null; p = p.Next)
        {
            charge(1); if (ScopePatternCommand(surface.Content, p, null, 0, charge) is not { } command) continue;
            EmitColorPatternResource("Pt", p.Id, command.ResourceKey, p.Object, buffer, emit, charge, record);
        }
        emit(" >> /Shading <<"); Original("Shading");
        for (var s = patternShadings; s is not null; s = s.Next)
        {
            charge(1); if (ScopePatternCommand(surface.Content, null, s, 0, charge) is not { } command) continue;
            EmitColorPatternResource("Sh", s.Id, command.ResourceKey, s.Object, buffer, emit, charge, record);
        }
        emit(" >> /ColorSpace <<"); Original("ColorSpace"); EmitColorResources(surface, emit, charge, record); EmitDefaultColorResources(surface, emit, charge, record);
        for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); var command = chunk.Commands[i];
            if (command.PatternColorKey is not { } key || PreviousPatternColorKey(surface, key, chunk, i, charge)) continue;
            charge(128); var length = FormatPatternColorResource(command, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..length]);
        }
        emit(" >>");
        EmitOptionalResources(surface, copied, objectBase, frames, emit, charge, record);
        void Original(string family)
        {
            if (copied is null) return;
            foreach (var entry in CopiedResourceEntries(copied, family, charge))
            { charge(1); emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitCopiedValue(entry.Value, objectBase, emit, charge, frames!); }
        }
    }

    private async ValueTask WritePatternResourcesAsync(BlankAsyncWriter writer, DrawingSurface surface,
        CopiedPdfValue? copied, int objectBase, CopiedEmitFrame[]? frames)
    {
        await WriteAsyncLiteral(writer, " /Pattern <<").ConfigureAwait(false); await Original("Pattern").ConfigureAwait(false);
        for (var p = patterns; p is not null; p = p.Next)
        {
            writer.ChargeGeometry(1); if (ScopePatternCommand(surface.Content, p, null, 0, writer.ChargeGeometry) is not { } command) continue;
            writer.ChargeGeometry(128);
            var n = FormatColorPatternResource("Pt", p.Id, command.ResourceKey, p.Object, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /Shading <<").ConfigureAwait(false); await Original("Shading").ConfigureAwait(false);
        for (var s = patternShadings; s is not null; s = s.Next)
        {
            writer.ChargeGeometry(1); if (ScopePatternCommand(surface.Content, null, s, 0, writer.ChargeGeometry) is not { } command) continue;
            writer.ChargeGeometry(128);
            var n = FormatColorPatternResource("Sh", s.Id, command.ResourceKey, s.Object, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /ColorSpace <<").ConfigureAwait(false); await Original("ColorSpace").ConfigureAwait(false);
        await WriteColorResourcesAsync(writer, surface).ConfigureAwait(false);
        await WriteDefaultColorResourcesAsync(writer, surface).ConfigureAwait(false);
        for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            writer.ChargeGeometry(1); var command = chunk.Commands[i];
            if (command.PatternColorKey is not { } key || PreviousPatternColorKey(surface, key, chunk, i, writer.ChargeGeometry)) continue;
            writer.ChargeGeometry(128); var length = FormatPatternColorResource(command, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        await WriteOptionalResourcesAsync(writer, surface, copied, objectBase, frames).ConfigureAwait(false);
        async ValueTask Original(string family)
        {
            if (copied is null) return;
            foreach (var entry in CopiedResourceEntries(copied, family, writer.ChargeGeometry))
            {
                writer.ChargeGeometry(1); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteCopiedValueAsync(writer, entry.Value, objectBase, frames!, writer.ChargeGeometry).ConfigureAwait(false);
            }
        }
    }
}
