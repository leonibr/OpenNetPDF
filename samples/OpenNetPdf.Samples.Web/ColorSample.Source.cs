namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<Result> SourceLab(bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/lab-source-out-of-range.pdf")
            ?? throw new InvalidOperationException("The fixed original Lab source is missing.");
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
        return new(first.ToArray(), new { status = Status, recipe = "lab", preset = "source-clamp", asynchronous,
            declaredSourceOperands = new decimal[] { 150m, -120m, 140m },
            declaredRange = new decimal[] { 0m, 100m, -80m, 80m, -90m, 90m },
            normativeInterpretedComponents = new decimal[] { 100m, -80m, 90m },
            pageText = text, savedBytes = first.Length, repeatedSaveBytes = repeated.Length,
            limitation = "The stated interpretation is a normative expectation. The library preserves native source operands; this consumer does not evaluate color, inspect rewritten operands or compare rendering. Verification deferred." });
    }
}
