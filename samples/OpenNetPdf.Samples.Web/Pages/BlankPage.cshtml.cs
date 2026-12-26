using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class BlankPageModel : PageModel
{
    public IActionResult OnGetMultipage()
    {
        using var output = new MemoryStream(SampleDocuments.Limit);
        SampleDocuments.WriteThreePages(output, HttpContext.RequestAborted);
        var bytes = output.ToArray();
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "three-pages-with-info.pdf");
    }

    public IActionResult OnGetRoundTrip()
    {
        using var source = new MemoryStream(4096);
        using var destination = new MemoryStream(4096);
        using (var builderA = PdfDocumentBuilder.Create())
        {
            builderA.AddPage(new PdfPageSize(612, 792));
            builderA.Save(source, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true },
                HttpContext.RequestAborted);
        }
        source.Position = 0;
        PdfPageInfo info;
        using (var reader = PdfDocument.Open(source,
            new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, HttpContext.RequestAborted))
        {
            info = reader.GetPageInfo(0, HttpContext.RequestAborted);
        }
        var box = info.MediaBox;
        using (var builderB = PdfDocumentBuilder.Create())
        {
            builderB.AddPage(new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom));
            builderB.Save(destination, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true },
                HttpContext.RequestAborted);
        }
        var bytes = destination.ToArray();
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "application/pdf", "roundtrip-letter.pdf");
    }

    public IActionResult OnGetLimit()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new MemoryStream(4096);
        try
        {
            builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 1, LeaveOpen = true },
                HttpContext.RequestAborted);
        }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded")
        {
            return new ContentResult
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain",
                Content = "The PDF could not be created within the output limit."
            };
        }
        throw new InvalidOperationException("The fixed output limit unexpectedly allowed a PDF.");
    }

    public IActionResult OnGetDownload()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new MemoryStream(4096);
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true },
            HttpContext.RequestAborted);
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(output.ToArray(), "application/pdf", "blank-letter.pdf");
    }
}
