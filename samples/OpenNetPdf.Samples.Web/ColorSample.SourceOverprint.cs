namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<Result> SourceOverprint(bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/overprint-source-sparse.pdf")
            ?? throw new InvalidOperationException("The fixed original overprint source is missing.");
        using var destination = Builder();
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try
        {
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 0], cancellationToken: token).ConfigureAwait(false);
            else destination.ImportPages(source, [0, 0], cancellationToken: token);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        using var first = Slab(); using var repeated = Slab();
        await Save(destination, first, asynchronous, token).ConfigureAwait(false);
        await Save(destination, repeated, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(first, asynchronous, token).ConfigureAwait(false);
        string[] text;
        try
        {
            text = new string[reopened.PageCount];
            for (var index = 0; index < text.Length; index++)
            {
                var options = new PdfTextExtractionOptions { MaxGlyphs = 64, MaxTextCodeUnits = 64,
                    Deadline = TimeSpan.FromSeconds(30) };
                var page = asynchronous ? await reopened.GetPageTextAsync(index, options, token).ConfigureAwait(false)
                    : reopened.GetPageText(index, options, token);
                text[index] = page.Text;
            }
        }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(first.ToArray(), new
        {
            status = StatusFor("overprint"), recipe = "overprint", preset = "source-sparse", asynchronous,
            declaredStrokeOnly = "/OP true /OPM 1; op omitted",
            declaredFillOnly = "/op false; OP and OPM omitted",
            declaredRenderingIntent = "AMUnknownIntent", normativeRenderingIntent = "RelativeColorimetric",
            expectation = "OP without op sets both flags; nested op false changes only fill; Q restores both flags. Alpha/Multiply survive the sparse states. Original unknown ri name and missing dictionary keys survive copying.",
            pageText = text, savedBytes = first.Length, repeatedSaveBytes = repeated.Length,
            limitation = "Expectations come from the original fixture and native PDF rules. No state evaluation, rewritten-byte comparison, rendering or color conversion ran. Verification deferred."
        });
    }
}
