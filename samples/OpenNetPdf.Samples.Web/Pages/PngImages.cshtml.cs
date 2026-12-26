using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class PngImagesModel : PageModel
{
    public static IReadOnlyList<string> Presets => PngSample.Presets;
    public void OnGet() => Headers();
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
    private static bool Select(string preset, string plane, out PdfContentCompression compression)
    {
        compression = plane == "flate" ? PdfContentCompression.Flate : PdfContentCompression.None;
        return PngSample.IsPreset(preset) && plane is "raw" or "flate";
    }
    public IActionResult OnGetDownload(string preset = "rgba", string plane = "raw")
    {
        Headers();
        if (!Select(preset, plane, out var compression)) return BadRequest("Choose a fixed preset and raw or flate.");
        var generated = PngSample.Generate(preset, compression, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(generated.Bytes, "application/pdf", "fixed-png-images.pdf");
    }
    public async Task<IActionResult> OnGetSaveAsync(string preset = "rgba", string plane = "raw")
    {
        Headers();
        if (!Select(preset, plane, out var compression)) return BadRequest("Choose a fixed preset and raw or flate.");
        var generated = await PngSample.GenerateAsync(preset, compression, HttpContext.RequestAborted).ConfigureAwait(false);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return File(generated.Bytes, "application/pdf", "fixed-async-png-images.pdf");
    }
    public IActionResult OnGetDescribe(string preset = "rgba", string plane = "raw")
    {
        Headers();
        if (!Select(preset, plane, out var compression)) return BadRequest("Choose a fixed preset and raw or flate.");
        var result = PngSample.Describe(preset, compression, HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
    public async Task<IActionResult> OnGetInspectAsync(string preset = "rgba", string plane = "raw")
    {
        Headers();
        if (!Select(preset, plane, out var compression)) return BadRequest("Choose a fixed preset and raw or flate.");
        var result = await PngSample.DescribeAsync(preset, compression, HttpContext.RequestAborted).ConfigureAwait(false);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(result);
    }
    public IActionResult OnGetBadCrc() => Refusal(null, badCrc: true);
    public IActionResult OnGetPixelLimit() => Refusal("MaxPixels");
    public IActionResult OnGetDecodedLimit() => Refusal("MaxDecodedBytes");
    public IActionResult OnGetInflatedLimit() => Refusal("MaxInflatedBytes");
    public IActionResult OnGetOutputLimit() => Refusal("MaxOutputBytes");
    public Task<IActionResult> OnGetAsyncBadCrcAsync() => RefusalAsync(null, badCrc: true);
    public Task<IActionResult> OnGetAsyncPixelLimitAsync() => RefusalAsync("MaxPixels");
    public Task<IActionResult> OnGetAsyncDecodedLimitAsync() => RefusalAsync("MaxDecodedBytes");
    public Task<IActionResult> OnGetAsyncInflatedLimitAsync() => RefusalAsync("MaxInflatedBytes");
    public Task<IActionResult> OnGetAsyncOutputLimitAsync() => RefusalAsync("MaxOutputBytes");

    private static bool Expected(PdfException error, string? limit, bool badCrc, bool asynchronous)
    {
        var operation = limit == "MaxOutputBytes" ? "Save" : "AddPng";
        if (asynchronous) operation += "Async";
        return error.Operation == operation && error.LimitName == limit &&
            error.Code == (badCrc ? "MalformedInput" : "ResourceLimitExceeded") &&
            error.FeatureId == (badCrc ? "PDF-014" : "PDF-080");
    }
    private IActionResult Refusal(string? limit, bool badCrc = false)
    {
        Headers(); var token = HttpContext.RequestAborted;
        try
        {
            _ = PngSample.Generate("rgba", PdfContentCompression.None, token, limit, badCrc,
                outputLimit: limit == "MaxOutputBytes" ? 1 : PngSample.OutputLimit);
        }
        catch (PdfException error) when (Expected(error, limit, badCrc, asynchronous: false)) { return Refused(error); }
        throw new InvalidOperationException("The fixed PNG recipe unexpectedly passed the planned refusal.");
    }
    private async Task<IActionResult> RefusalAsync(string? limit, bool badCrc = false)
    {
        Headers(); var token = HttpContext.RequestAborted;
        try
        {
            _ = await PngSample.GenerateAsync("rgba", PdfContentCompression.None, token, limit, badCrc,
                outputLimit: limit == "MaxOutputBytes" ? 1 : PngSample.OutputLimit).ConfigureAwait(false);
        }
        catch (PdfException error) when (Expected(error, limit, badCrc, asynchronous: true)) { return Refused(error); }
        throw new InvalidOperationException("The fixed PNG recipe unexpectedly passed the planned refusal.");
    }
    private IActionResult Refused(PdfException error)
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
            message = "The fixed PNG recipe was refused; no partial PDF is published.", verification = "deferred" })
            { StatusCode = StatusCodes.Status422UnprocessableEntity };
    }
}
