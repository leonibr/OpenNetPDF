namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    internal sealed record WorkflowResult(byte[] Pdf, object Description);
    private sealed record WorkflowPage(int Index, PdfPageBox MediaBox, PdfPageBox CropBox,
        int Rotation, string Text, int GlyphCount);

    internal static bool IsWorkflow(string workflow) => workflow is "sync" or "async" or "scratch";

    internal static async Task<WorkflowResult> StreamWorkflow(string workflow, PdfFontEmbeddingMode mode,
        bool compressed, CancellationToken token)
    {
        if (!IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(workflow));
        var asynchronous = workflow != "sync";
        var scratch = workflow == "scratch";
        WorkflowPage[] sourcePages;
        await using var target = ImageBuilder();
        var generated = await ImageSource("mixed", mode, compressed, token).ConfigureAwait(false);
        // The selected input owns generated; source preparation is separate from
        // the sync/async consumer being demonstrated.
        Stream input = scratch ? AsyncScratchSample.CreateImportInput(generated) : generated;
        try
        {
            var open = scratch
                ? ImageOpenOptions(SourceLimit, AsyncScratchSample.CreateImportFactory(), SourceLimit)
                : ImageOpenOptions();
            var source = asynchronous
                ? await PdfDocument.OpenAsync(input, open, token).ConfigureAwait(false)
                : PdfDocument.Open(input, open, token);
            try
            {
                sourcePages = await WorkflowSnapshot(source, asynchronous, token).ConfigureAwait(false);
                int[] selection = [2, 0, 2];
                if (asynchronous) await target.ImportPagesAsync(source, selection, ImageImportOptions(), token).ConfigureAwait(false);
                else target.ImportPages(source, selection, ImageImportOptions(), token);
            }
            finally { await CloseWorkflowDocument(source, asynchronous).ConfigureAwait(false); }
        }
        finally { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }

        long firstBytes;
        WorkflowPage[] firstPages;
        using (var first = WorkflowOutput())
        {
            if (asynchronous) await target.SaveAsync(first, ImageSaveOptions(compressed, ImageOutputLimit), token).ConfigureAwait(false);
            else target.Save(first, ImageSaveOptions(compressed, ImageOutputLimit), token);
            firstBytes = first.Length; first.Position = 0;
            firstPages = await ReadWorkflowOutput(first, asynchronous, token).ConfigureAwait(false);
        }

        byte[] response;
        WorkflowPage[] secondPages;
        using (var second = WorkflowOutput())
        {
            if (asynchronous) await target.SaveAsync(second, ImageSaveOptions(compressed, ImageOutputLimit), token).ConfigureAwait(false);
            else target.Save(second, ImageSaveOptions(compressed, ImageOutputLimit), token);
            second.Position = 0;
            secondPages = await ReadWorkflowOutput(second, asynchronous, token).ConfigureAwait(false);
            response = second.ToArray();
        }
        token.ThrowIfCancellationRequested();
        return new(response, new
        {
            workflow, embedding = mode.ToString(), compressed, selection = new[] { 2, 0, 2 },
            firstOutputBytes = firstBytes, secondOutputBytes = response.Length,
            logicalSampleBufferAndDescriptionEnvelopeBytes = 8_388_608,
            sourcePages, firstPages, secondPages, verification = "deferred",
            note = "Observed metadata from the selected recipe. No byte equality, independent parity, visibility, rendering, timing, CPU, allocation or physical-memory result is asserted. Source and scratch are disposed before both saves."
        });
    }

    private static MemoryStream WorkflowOutput()
    {
        var output = new MemoryStream(new byte[ImageOutputLimit], 0, ImageOutputLimit, writable: true, publiclyVisible: false);
        output.SetLength(0); return output;
    }

    private static ValueTask CloseWorkflowDocument(PdfDocument document, bool asynchronous)
    {
        if (asynchronous) return document.DisposeAsync();
        document.Dispose(); return ValueTask.CompletedTask;
    }

    private static async Task<WorkflowPage[]> ReadWorkflowOutput(Stream input, bool asynchronous, CancellationToken token)
    {
        var reader = asynchronous
            ? await PdfDocument.OpenAsync(input, ImageOpenOptions(ImageOutputLimit), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ImageOpenOptions(ImageOutputLimit), token);
        try { return await WorkflowSnapshot(reader, asynchronous, token).ConfigureAwait(false); }
        finally { await CloseWorkflowDocument(reader, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<WorkflowPage[]> WorkflowSnapshot(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var result = new WorkflowPage[document.PageCount];
        for (var i = 0; i < result.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var page = document.GetPageInfo(i, token); // Detached admitted geometry needs no source IO.
            var limits = new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 8192 };
            var text = asynchronous
                ? await document.GetPageTextAsync(i, limits, token).ConfigureAwait(false)
                : document.GetPageText(i, limits, token);
            result[i] = new(i, page.MediaBox, page.CropBox, page.Rotation, text.Text, text.Glyphs.Count);
        }
        return result;
    }
}
