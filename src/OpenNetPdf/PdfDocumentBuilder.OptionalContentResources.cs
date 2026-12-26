namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static bool HasOptionalBindings(DrawingSurface surface, Action<long> charge)
    {
        for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
        for (int i = 0; i < chunk.Count; i++)
        { charge(1); if (chunk.Commands[i].OptionalContent is not null) return true; }
        return false;
    }

    private static CopiedPdfValue? OriginalOptionalResources(CopiedPdfValue? copied, Action<long> charge)
    {
        if (copied is not null)
            foreach (var entry in CopiedDereference(copied, charge).Entries)
            { charge(1); if (CopiedKey(entry.Name, "Properties", charge)) return entry.Value; }
        return null;
    }
    private static bool PreviousOptionalBinding(PageContent? content, CommandChunk stop, int last,
        OptionalContentBinding binding, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (int i = 0; i < chunk.Count; i++)
        {
            charge(1); if (ReferenceEquals(chunk, stop) && i == last) return false;
            if (ReferenceEquals(chunk.Commands[i].OptionalContent, binding)) return true;
        }
        return false;
    }

    private void EmitOptionalResources(DrawingSurface surface, CopiedPdfValue? copied, int objectBase,
        CopiedEmitFrame[]? frames, TextFragment emit, Action<long> charge, bool record = false)
    {
        if (!HasOptionalBindings(surface, charge) && !HasOptionalInventoryAnchors(surface, false) && !HasFormFlattenMemberships(surface, charge))
        {
            if (OriginalOptionalResources(copied, charge) is { } original)
            { emit(" /Properties "); EmitCopiedValue(original, objectBase, emit, charge, frames!); }
            return;
        }
        emit(" /Properties <<");
        if (copied is not null)
            foreach (var entry in CopiedResourceEntries(copied, "Properties", charge))
            { charge(1); emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitCopiedValue(entry.Value, objectBase, emit, charge, frames!); }
        Span<char> buffer = stackalloc char[128];
        for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
        for (int i = 0; i < chunk.Count; i++)
        {
            charge(1); if (chunk.Commands[i].OptionalContent is not { } binding
                || PreviousOptionalBinding(surface.Content, chunk, i, binding, charge)) continue;
            charge(128);
            int n = FormatColorPatternResource("AMOC", 0, binding.Key, OptionalContentObject(binding.Id, charge), buffer, ColorPatternEmissionOrigin(record));
            emit(buffer[..n]);
        }
        EmitOptionalInventoryAnchorEntries(surface, false, emit, charge);
        if (surface is Page flattenedPage) EmitFormFlattenMemberships(flattenedPage, objectBase, frames!, emit, charge);
        emit(" >>");
    }

    private async ValueTask WriteOptionalResourcesAsync(BlankAsyncWriter writer, DrawingSurface surface,
        CopiedPdfValue? copied, int objectBase, CopiedEmitFrame[]? frames)
    {
        try
        {
            if (!HasOptionalBindings(surface, writer.ChargeGeometry) && !HasOptionalInventoryAnchors(surface, false) && !HasFormFlattenMemberships(surface, writer.ChargeGeometry))
            {
                if (OriginalOptionalResources(copied, writer.ChargeGeometry) is { } original)
                {
                    await WriteAsyncLiteral(writer, " /Properties ").ConfigureAwait(false);
                    await WriteCopiedValueAsync(writer, original, objectBase, frames!, writer.ChargeGeometry).ConfigureAwait(false);
                }
                return;
            }
            await WriteAsyncLiteral(writer, " /Properties <<").ConfigureAwait(false);
            if (copied is not null)
                foreach (var entry in CopiedResourceEntries(copied, "Properties", writer.ChargeGeometry))
                {
                    writer.ChargeGeometry(1); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                    await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                    await WriteCopiedValueAsync(writer, entry.Value, objectBase, frames!, writer.ChargeGeometry).ConfigureAwait(false);
                }
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (int i = 0; i < chunk.Count; i++)
            {
                writer.ChargeGeometry(1); if (chunk.Commands[i].OptionalContent is not { } binding
                    || PreviousOptionalBinding(surface.Content, chunk, i, binding, writer.ChargeGeometry)) continue;
                writer.ChargeGeometry(128);
                int n = FormatColorPatternResource("AMOC", 0, binding.Key,
                    OptionalContentObject(binding.Id, writer.ChargeGeometry), writer.Characters!, writer.BytesWritten);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
            }
            await WriteOptionalInventoryAnchorEntriesAsync(writer, surface, false).ConfigureAwait(false);
            if (surface is Page flattenedPage) await WriteFormFlattenMembershipsAsync(writer, flattenedPage, objectBase, frames!).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        }
        finally { surface = null!; copied = null; frames = null; writer = null!; }
    }
}
