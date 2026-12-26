namespace OpenNetPdf.Samples.Web;

internal static class SampleDocuments
{
    internal const int Limit = 16384;

    internal static void WriteThreePages(Stream output, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var builder = PdfDocumentBuilder.Create();
        builder.SetDocumentInfo(new PdfDocumentInfo
        {
            Title = "I04 multipage Ω 😀", Author = "Example author", Subject = "Fixed blank-page workflow",
            Keywords = "blank,multipage", Creator = "Measurement fixture", Producer = "Explicit sample value"
        }, token);
        foreach (var size in new[] { new PdfPageSize(612, 792), new PdfPageSize(300, 400), new PdfPageSize(200, 250) })
        { token.ThrowIfCancellationRequested(); builder.AddPage(size); }
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = Limit, LeaveOpen = true }, token);
    }
}
