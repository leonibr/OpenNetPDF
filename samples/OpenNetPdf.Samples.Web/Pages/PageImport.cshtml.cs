using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class PageImportModel : PageModel
{
    public void OnGet() => Headers();

    public IActionResult OnGetReorder() => Download(PageImportSample.Preset.Reorder, "blank-pages-reordered.pdf");
    public IActionResult OnGetDuplicate() => Download(PageImportSample.Preset.Duplicate, "blank-pages-duplicated.pdf");
    public IActionResult OnGetSplitFirst() => Download(PageImportSample.Preset.SplitFirst, "blank-page-1.pdf");
    public IActionResult OnGetSplitSecond() => Download(PageImportSample.Preset.SplitSecond, "blank-page-2.pdf");
    public IActionResult OnGetSplitThird() => Download(PageImportSample.Preset.SplitThird, "blank-page-3.pdf");

    public IActionResult OnGetGeometry() => GeometryDownload(false, false, "geometry-pages-reordered.pdf");
    public IActionResult OnGetGeometryDuplicate() => GeometryDownload(true, false, "geometry-pages-duplicated.pdf");
    public IActionResult OnGetGeometrySplit() => GeometryDownload(false, true, "geometry-first-page.pdf");

    public Task<IActionResult> OnGetTextFullAsync(bool asyncSave = false, bool compressed = false)
        => TextDownload(PageImportSample.TextPreset.Full, asyncSave, compressed, "import-full-font-pages.pdf");
    public Task<IActionResult> OnGetTextSubsetAsync(bool asyncSave = false, bool compressed = false)
        => TextDownload(PageImportSample.TextPreset.Subset, asyncSave, compressed, "import-subset-font-pages.pdf");
    public Task<IActionResult> OnGetTextFullSplitAsync(bool asyncSave = false)
        => TextDownload(PageImportSample.TextPreset.FullSplit, asyncSave, false, "import-full-font-page-2.pdf");
    public Task<IActionResult> OnGetTextSubsetSplitAsync(bool asyncSave = false)
        => TextDownload(PageImportSample.TextPreset.SubsetSplit, asyncSave, false, "import-subset-font-page-2.pdf");
    public Task<IActionResult> OnGetTextCombineAsync(bool asyncSave = false, bool compressed = false)
        => TextDownload(PageImportSample.TextPreset.Combine, asyncSave, compressed, "import-scoped-font-sources.pdf");

    private async Task<IActionResult> TextDownload(PageImportSample.TextPreset preset, bool asyncSave,
        bool compressed, string filename)
    {
        Headers(); var token = HttpContext.RequestAborted;
        var bytes = await PageImportSample.TextDownload(preset, asyncSave, compressed, token);
        token.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", filename);
    }

    public async Task<IActionResult> OnGetGeometrySaveAsync()
    {
        Headers();
        var token = HttpContext.RequestAborted;
        var bytes = await PageImportSample.GeometrySaveAsync(token);
        token.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", "geometry-pages-async-save.pdf");
    }

    public IActionResult OnGetGeometryDescribe()
    {
        Headers();
        var token = HttpContext.RequestAborted;
        var pages = PageImportSample.GeometryDescribe(token);
        token.ThrowIfCancellationRequested();
        return new JsonResult(new { status = "implemented — verification deferred", pages });
    }

    public async Task<IActionResult> OnGetGeometryInspectAsync()
    {
        Headers();
        var token = HttpContext.RequestAborted;
        var pages = await PageImportSample.GeometryInspectAsync(token);
        token.ThrowIfCancellationRequested();
        return new JsonResult(new { status = "implemented — verification deferred", pages });
    }

    private IActionResult GeometryDownload(bool duplicate, bool split, string filename)
    {
        Headers();
        var token = HttpContext.RequestAborted;
        var bytes = PageImportSample.GeometryDownload(duplicate, split, token);
        token.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", filename);
    }

    public IActionResult OnGetPageQuota()
    {
        Headers();
        var token = HttpContext.RequestAborted;
        try { PageImportSample.PageQuota(token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.Operation == "ImportPages" &&
            error.LimitName == "MaxPagesPerImport")
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { status = "expected refusal", feature = "PDF-080",
                operation = "ImportPages", limit = "MaxPagesPerImport", selectionCount = 3, maximum = 2 })
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
        }
        throw new InvalidOperationException("The fixed import quota recipe returned without its expected refusal.");
    }

    private IActionResult Download(PageImportSample.Preset preset, string filename)
    {
        Headers();
        var token = HttpContext.RequestAborted;
        var bytes = PageImportSample.Download(preset, token);
        token.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", filename);
    }

    public Task<IActionResult> OnGetImagesAsync(string preset = "mixed", string embedding = "subset", bool asyncSave = false, bool compressed = false)
        => ImageDownload(preset, embedding, false, false, false, asyncSave, compressed);
    public Task<IActionResult> OnGetImageSplitAsync(string preset = "mixed", string embedding = "subset", bool asyncSave = false, bool compressed = false)
        => ImageDownload(preset, embedding, true, false, false, asyncSave, compressed);
    public Task<IActionResult> OnGetImageDuplicateAsync(string preset = "reuse", string embedding = "subset", bool asyncSave = false, bool compressed = false)
        => ImageDownload(preset, embedding, false, true, false, asyncSave, compressed);
    public Task<IActionResult> OnGetImageCombineAsync(string embedding = "subset", bool asyncSave = false, bool compressed = false)
        => ImageDownload("mixed", embedding, false, false, true, asyncSave, compressed);

    private static bool SelectImage(string preset, string embedding, out PdfFontEmbeddingMode mode)
    {
        mode = embedding == "subset" ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full;
        return PageImportSample.IsImagePreset(preset) && embedding is "full" or "subset";
    }
    private async Task<IActionResult> ImageDownload(string preset, string embedding, bool split, bool duplicate, bool combine, bool asyncSave, bool compressed)
    {
        Headers(); if (!SelectImage(preset, embedding, out var mode)) return BadRequest("Choose a fixed image preset and full or subset.");
        var token = HttpContext.RequestAborted;
        var bytes = await PageImportSample.ImageDownload(preset, mode, split, duplicate, combine, asyncSave, compressed, token);
        token.ThrowIfCancellationRequested(); return File(bytes, "application/pdf", "fixed-imported-images.pdf");
    }
    public async Task<IActionResult> OnGetImageDescribeAsync(string preset = "mixed", string embedding = "subset", bool asyncSave = false, bool compressed = false)
    {
        Headers(); if (!SelectImage(preset, embedding, out var mode)) return BadRequest("Choose a fixed image preset and full or subset.");
        var token = HttpContext.RequestAborted;
        var description = await PageImportSample.ImageDescribe(preset, mode, asyncSave, compressed, token);
        token.ThrowIfCancellationRequested(); return new JsonResult(description);
    }
    public Task<IActionResult> OnGetImageLimitAsync() => ImageLimit(decoded: false);
    public Task<IActionResult> OnGetImageDecodeLimitAsync() => ImageLimit(decoded: true);
    private async Task<IActionResult> ImageLimit(bool decoded)
    {
        Headers(); var token = HttpContext.RequestAborted;
        var limit = decoded ? "MaxLifetimeImageDecodedBytes" : "MaxImages";
        try { await PageImportSample.ImageRefusal(decoded, token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "ImportPages" && error.LimitName == limit)
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                verification = "deferred", message = "The fixed image import exceeded its selected cap; no PDF was published." }) { StatusCode = 422 };
        }
        throw new InvalidOperationException("The fixed image-import limit recipe unexpectedly succeeded.");
    }

    public async Task<IActionResult> OnGetReimportCombinedAsync()
    {
        Headers(); var token = HttpContext.RequestAborted;
        var bytes = await PageImportSample.ReimportCombinedImages(token);
        token.ThrowIfCancellationRequested();
        return File(bytes, "application/pdf", "fixed-combined-reimport.pdf");
    }

    public async Task<IActionResult> OnGetLatePayloadRefusalAsync()
    {
        Headers(); var token = HttpContext.RequestAborted;
        var result = await PageImportSample.LatePayloadRefusal(token);
        token.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public IActionResult OnGetUnsupportedRelationship(string preset = "signature")
    {
        Headers(); var token = HttpContext.RequestAborted;
        if (preset is not ("signature" or "form" or "annotation")) return BadRequest("Choose a fixed relationship preset.");
        var result = PageImportSample.UnsupportedRelationship(preset, token);
        token.ThrowIfCancellationRequested(); return new JsonResult(result) { StatusCode = 422 };
    }

    public async Task<IActionResult> OnGetAsyncImportAsync(string preset = "mixed", string embedding = "subset", bool split = false, bool duplicate = false)
    {
        Headers(); var token = HttpContext.RequestAborted;
        if (!SelectImage(preset, embedding, out var mode) || (split && duplicate))
            return BadRequest("Choose a fixed image/font preset and at most one selection mode.");
        var bytes = await PageImportSample.AsyncImageImport(preset, mode, split, duplicate, token);
        token.ThrowIfCancellationRequested(); return File(bytes, "application/pdf", "fixed-async-import.pdf");
    }

    public async Task<IActionResult> OnGetAsyncImportLimitAsync(bool decoded = false)
    {
        Headers(); var token = HttpContext.RequestAborted;
        var expected = decoded ? "MaxLifetimeImageDecodedBytes" : "MaxPagesPerImport";
        try { await PageImportSample.AsyncImportRefusal(decoded, token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "ImportPagesAsync" && error.LimitName == expected)
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                verification = "deferred", message = "The fixed awaited import exceeded its selected cap; no PDF was published." }) { StatusCode = 422 };
        }
        throw new InvalidOperationException("The fixed async-import quota recipe unexpectedly succeeded.");
    }

    public async Task<IActionResult> OnGetScratchImportAsync()
    {
        Headers(); var token = HttpContext.RequestAborted;
        var bytes = await PageImportSample.ScratchImageImport(refuseScratch: false, token);
        token.ThrowIfCancellationRequested(); return File(bytes, "application/pdf", "fixed-scratch-import.pdf");
    }

    public async Task<IActionResult> OnGetScratchImportLimitAsync()
    {
        Headers(); var token = HttpContext.RequestAborted;
        try { _ = await PageImportSample.ScratchImageImport(refuseScratch: true, token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == "OpenAsync" && error.LimitName == "MaxScratchBytes")
        {
            token.ThrowIfCancellationRequested();
            return new JsonResult(new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                verification = "deferred", message = "The fixed nonseekable input exceeds its explicit one-byte scratch grant; no PDF was published." }) { StatusCode = 422 };
        }
        throw new InvalidOperationException("The fixed scratch-import quota recipe unexpectedly succeeded.");
    }

    private void Headers()
    {
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
    }
}
