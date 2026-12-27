namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Only ordinary, unfiltered ranges with no per-byte observers may bypass
    // the lexer. The lease owns range validation and still seals the stream.
    private bool CanReadRenderRange(bool asynchronous) =>
        renderingBudget is not null && budget.Security is null && budget.SecurityDictionaryStart is null &&
        budget.AssetEncoded is null && budget.ActiveRecoveryScan is null &&
        (asynchronous ? asyncLexer!.SecurityWindow : lexer.SecurityWindow) is null &&
        (budget.Source.GetType() == typeof(MemoryStream) || budget.Source.GetType() == typeof(FileStream));

    private async ValueTask ReadRenderRange(long start, byte[] destination, bool asynchronous)
    {
        budget.Check(start);
        budget.Source.Seek(start, SeekOrigin.Begin);
        for (int at = 0; at < destination.Length;)
        {
            int count = Math.Min(1024, destination.Length - at);
            budget.Work(count, start + at);
            int read = asynchronous
                ? await budget.Source.ReadAsync(destination.AsMemory(at, count), budget.Token).ConfigureAwait(false)
                : budget.Source.Read(destination.AsSpan(at, count));
            budget.Check(start + at);
            if ((uint)read > count) throw new IOException("Source returned an invalid read count.");
            if (read == 0) throw budget.Malformed(start + at);
            at += read;
        }
    }
}
