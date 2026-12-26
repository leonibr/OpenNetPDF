namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void EmitStampResources(Page page, SavedFont[]? fonts, SavedImage[]? images, int objectBase,
        TextFragment emit, Action<long> charge, CopiedEmitFrame[] frames, string operation)
        => EmitTransparencyResources(page, fonts, images, emit, charge, objectBase, frames, record: true);

    private static void EmitCopiedName(byte[] name, TextFragment emit, Action<long> charge)
    {
        emit("/"); Span<char> buffer = stackalloc char[1024]; var at = 0;
        while (at < name.Length)
        {
            var length = 0; WriteCopiedBytes(name, ref at, buffer, ref length, name: true, charge);
            emit(buffer[..length]);
        }
    }

    private ValueTask WriteStampResourcesAsync(BlankAsyncWriter writer, Page page, SavedFont[] fonts, SavedImage[] images,
        int objectBase, CopiedEmitFrame[] frames)
        => WriteTransparencyResourcesAsync(writer, page, fonts, images, objectBase, frames);

    private static async ValueTask WriteCopiedNameAsync(BlankAsyncWriter writer, byte[] name)
    {
        await WriteAsyncLiteral(writer, "/").ConfigureAwait(false);
        for (var at = 0; at < name.Length;)
        {
            var length = 0;
            WriteCopiedBytes(name, ref at, writer.Characters.AsSpan(0, Math.Min(1024, writer.Characters!.Length)),
                ref length, name: true, writer.ChargeGeometry);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
    }
}
