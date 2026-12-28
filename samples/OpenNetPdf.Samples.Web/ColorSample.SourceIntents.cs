namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<Result> SourceExternalIntents(bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/output-intents-source-external.pdf")
            ?? throw new InvalidOperationException("The fixed original output-intent source is missing.");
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
        var pages = await JourneyDescribe(first, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(first.ToArray(), new
        {
            status = StatusFor("output-intents"), recipe = "output-intents", preset = "source-external", asynchronous,
            declaredIdentifiers = new[] { "AM external condition", "AM Unicode Ω" },
            declaredInfo = new[] { "Ink €—ﬁ", "" },
            declaredSubtypes = new[] { "GTS_PDFX", "GTS_PDFA1" },
            declaredProfileCount = 0, pages, repeatedSaveBytes = repeated.Length,
            expectation = "Ordered unresolved declarations preserve original PDFDocEncoding/UTF16BE text and explicit empty Info through source disposal and repeated save. The registry URI remains inert text.",
            limitation = "Declared metadata is fixture design input, not an observed catalog/text-decoding oracle. No registry lookup, target profile, calibrated condition, rendering or conformance claim is made. Verification deferred."
        });
    }
}
