using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TextExtractionModel : PageModel
{
    public Task<IActionResult> OnGetScratchExactAsync() => ReadScratchAsync(false);
    public Task<IActionResult> OnGetScratchOwnedAsync() => ReadScratchAsync(true);
    public Task<IActionResult> OnGetScratchMissingAsync() => ScratchLimitAsync("UnsupportedFeature", "PDF-001", null);
    public Task<IActionResult> OnGetScratchOverflowAsync() => ScratchLimitAsync("ResourceLimitExceeded", "PDF-080", "MaxScratchBytes");
    public Task<IActionResult> OnGetScratchInputOverflowAsync() => ScratchLimitAsync("ResourceLimitExceeded", "PDF-080", "MaxInputBytes");
    private async Task<IActionResult> ReadScratchAsync(bool ownsOriginal)
    {
        var token = HttpContext.RequestAborted;
        Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store";
        var text = await AsyncScratchSample.ReadAsync(token, leaveOriginalOpen: !ownsOriginal).ConfigureAwait(false);
        token.ThrowIfCancellationRequested(); return new JsonResult(text);
    }
    private async Task<IActionResult> ScratchLimitAsync(string code, string feature, string? limit)
    {
        var token = HttpContext.RequestAborted;
        Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store";
        try
        {
            _ = await AsyncScratchSample.ReadAsync(token, optIn: limit is not null,
                inputLimit: limit == "MaxInputBytes" ? AsyncScratchSample.FixtureBytes - 1 : AsyncScratchSample.FixtureBytes,
                scratchLimit: limit == "MaxScratchBytes" ? AsyncScratchSample.FixtureBytes - 1 : AsyncScratchSample.FixtureBytes).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed scratch recipe unexpectedly passed the selected refusal.");
        }
        catch (PdfException error) when (error.Code == code && error.FeatureId == feature
            && error.Operation == "OpenAsync" && error.LimitName == limit)
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                message = "The fixed nonseekable source requires explicit scratch opt-in and a sufficient input/scratch grant; no partial document." })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
    }
    public IActionResult OnGetExtract() => ExtractLiteral("sample-text-literal.pdf");
    public IActionResult OnGetRotate() => ExtractLiteral("sample-text-rotated.pdf");
    public IActionResult OnGetSpacing() => ExtractLiteral("sample-text-spacing.pdf");
    public IActionResult OnGetOperators() => ExtractLiteral("sample-text-operators.pdf");
    public IActionResult OnGetTransform() => ExtractLiteral("sample-text-transform.pdf");
    public IActionResult OnGetForms() => ExtractLiteral("sample-text-forms.pdf");

    public Task<IActionResult> OnGetAsyncExtractAsync() => ExtractLiteralAsync("sample-text-literal.pdf");
    public Task<IActionResult> OnGetAsyncSpacingAsync() => ExtractLiteralAsync("sample-text-spacing.pdf");
    public Task<IActionResult> OnGetAsyncOperatorsAsync() => ExtractLiteralAsync("sample-text-operators.pdf");
    public Task<IActionResult> OnGetAsyncTransformAsync() => ExtractLiteralAsync("sample-text-transform.pdf");
    public Task<IActionResult> OnGetAsyncUnicodeAsync() => ExtractLiteralAsync("sample-text-unicode.pdf");
    public Task<IActionResult> OnGetAsyncEmptyAsync() => ExtractLiteralAsync("sample-text-empty.pdf");
    public Task<IActionResult> OnGetAsyncFormsAsync() => ExtractLiteralAsync("sample-text-forms.pdf");
    public Task<IActionResult> OnGetAsyncProvenanceAsync() => ExtractLiteralAsync("sample-text-array.pdf");

    public async Task<IActionResult> OnGetAsyncSearchAsync()
    {
        var token = HttpContext.RequestAborted;
        Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store";
        var text = await ReadLiteralAsync("sample-text-search.pdf", token).ConfigureAwait(false);
        var matches = text.FindText("ABA", new PdfTextSearchOptions {
            MaxQueryCodeUnits = 16, MaxMatches = 16, MaxWork = 10_000, MaxAccountedStorageBytes = 262_144 }, token);
        token.ThrowIfCancellationRequested();
        return new JsonResult(new { text = text.Text, matches });
    }

    public async Task<IActionResult> OnGetAsyncOutputLimitAsync()
    {
        var token = HttpContext.RequestAborted;
        Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store";
        try
        {
            _ = await ReadLiteralAsync("sample-text-literal.pdf", token, 3).ConfigureAwait(false);
            throw new InvalidOperationException("The fixed source unexpectedly passed its output limit.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "GetPageTextAsync" && error.LimitName == "MaxTextCodeUnits")
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { code = error.Code.ToString(), error.FeatureId, error.Operation, error.LimitName,
                message = "The fixed text exceeds its extraction output limit; no partial result is published." })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
    }

    private async Task<IActionResult> ExtractLiteralAsync(string resource)
    {
        var token = HttpContext.RequestAborted;
        Response.Headers.XContentTypeOptions = "nosniff"; Response.Headers.CacheControl = "no-store";
        var text = await ReadLiteralAsync(resource, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new JsonResult(text);
    }

    private static async Task<PdfPageText> ReadLiteralAsync(string resource, CancellationToken token, int maxTextCodeUnits = 64)
    {
        token.ThrowIfCancellationRequested();
        PdfPageText text;
        await using (var source = typeof(TextExtractionModel).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The fixed extraction fixture is missing."))
        {
            await using (var document = await PdfDocument.OpenAsync(source,
                new PdfOpenOptions { MaxInputBytes = 65_536, LeaveOpen = true }, token).ConfigureAwait(false))
                text = await document.GetPageTextAsync(0,
                    new PdfTextExtractionOptions { MaxTextCodeUnits = maxTextCodeUnits, MaxGlyphs = 64 }, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        return text; // Detached response/search data; document and source already disposed.
    }

    public IActionResult OnGetOutputLimit()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        try
        {
            _ = ReadLiteral("sample-text-literal.pdf", token, 3);
            throw new InvalidOperationException("The fixed four-unit source unexpectedly passed its three-unit limit.");
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.Operation == "GetPageText"
            && error.LimitName == "MaxTextCodeUnits")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new JsonResult(new { code = error.Code.ToString(), error.FeatureId, error.Operation,
                error.LimitName, message = "The fixed four-unit text exceeds the three-unit output limit." })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
    }

    public IActionResult OnGetSearch()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var text = ReadLiteral("sample-text-search.pdf",token);
        var matches = text.FindText("ABA",new PdfTextSearchOptions {
            MaxQueryCodeUnits=16, MaxMatches=16, MaxWork=10_000, MaxAccountedStorageBytes=262_144 },token);
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { text=text.Text, matches });
    }

    private IActionResult ExtractLiteral(string resource)
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        var text = ReadLiteral(resource,token);
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(text);
    }

    private static PdfPageText ReadLiteral(string resource, CancellationToken token, int maxTextCodeUnits = 64)
    {
        PdfPageText text;
        using (var source = typeof(TextExtractionModel).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The fixed extraction fixture is missing."))
        using (var document = PdfDocument.Open(source,
            new PdfOpenOptions { MaxInputBytes = 65_536, LeaveOpen = true }, token))
            text = document.GetPageText(0, new PdfTextExtractionOptions { MaxTextCodeUnits = maxTextCodeUnits, MaxGlyphs = 64 }, token);
        return text;
    }
}
