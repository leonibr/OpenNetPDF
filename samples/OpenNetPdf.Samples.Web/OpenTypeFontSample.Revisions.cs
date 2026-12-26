namespace OpenNetPdf.Samples.Web;

internal static partial class OpenTypeFontSample
{
    private sealed record RevisionResult(byte[] Pdf, PdfRevisionSaveReport Report,
        PdfVersionInfo Version, string Text);

    private static async Task<RevisionResult> AppendRevision(Stream source, bool asynchronous,
        CancellationToken token)
    {
        source.Position = 0;
        using var appended = Slab();
        var options = new PdfRevisionSaveOptions
        {
            LeaveOpen = true, MaxOutputBytes = OutputLimit, MaxChangedObjects = 32,
            MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
        };
        var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
        var report = asynchronous
            ? await PdfRevisionWriter.SaveAsync(source, appended, changes, OpenOptions(), options, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(source, appended, changes, OpenOptions(), options, token);
        appended.Position = 0;
        var reader = asynchronous
            ? await PdfDocument.OpenAsync(appended, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(appended, OpenOptions(), token);
        PdfVersionInfo version; string text;
        try
        {
            version = reader.GetVersionInfo(token);
            var extracted = asynchronous
                ? await reader.GetPageTextAsync(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token).ConfigureAwait(false)
                : reader.GetPageText(0, new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 }, token);
            text = extracted.Text;
        }
        finally
        {
            if (asynchronous) await reader.DisposeAsync().ConfigureAwait(false);
            else reader.Dispose();
        }
        token.ThrowIfCancellationRequested();
        return new(((MemoryStream)appended).ToArray(), report, version, text);
    }
}
