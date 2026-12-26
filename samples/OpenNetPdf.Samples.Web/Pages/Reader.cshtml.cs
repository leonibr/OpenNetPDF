using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class ReaderModel : PageModel
{
    public IActionResult OnGetInheritance()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        PdfPageInfo[] pages;
        using (var source = typeof(ReaderModel).Assembly.GetManifestResourceStream("sample-inheritance.pdf")
            ?? throw new InvalidOperationException("The fixed sample fixture is missing."))
        using (var reader = PdfDocument.Open(source,
            new PdfOpenOptions { MaxInputBytes = SampleDocuments.Limit, LeaveOpen = true }, token))
        {
            pages = new PdfPageInfo[reader.PageCount];
            for (var index = 0; index < pages.Length; index++) pages[index] = reader.GetPageInfo(index, token);
        }
        var detached = pages.Select(page => new { pageIndex = page.PageIndex,
            mediaBox = new { left = page.MediaBox.Left, bottom = page.MediaBox.Bottom, right = page.MediaBox.Right, top = page.MediaBox.Top } }).ToArray();
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { pageCount = pages.Length, pages = detached });
    }

    public IActionResult OnGetLimit()
    {
        var rejected = false;
        using (var source = new MemoryStream(4096))
        {
            using (var builder = PdfDocumentBuilder.Create())
            {
                builder.AddPage(new PdfPageSize(612, 792));
                builder.Save(source, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true },
                    HttpContext.RequestAborted);
            }
            source.Position = 0;
            try
            {
                using var reader = PdfDocument.Open(source,
                    new PdfOpenOptions { MaxInputBytes = 1, LeaveOpen = true }, HttpContext.RequestAborted);
            }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.LimitName == "MaxInputBytes")
            {
                rejected = true;
            }
        }
        if (!rejected) throw new InvalidOperationException("The fixed input limit unexpectedly allowed a PDF.");
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new ContentResult
        {
            StatusCode = StatusCodes.Status422UnprocessableEntity,
            ContentType = "text/plain",
            Content = "The PDF example exceeds the input limit."
        };
    }

    public IActionResult OnGetMalformed()
    {
        var rejected = false;
        using (var source = new MemoryStream("%PDF-1.7\n"u8.ToArray(), writable: false))
        {
            try
            {
                using var reader = PdfDocument.Open(source,
                    new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, HttpContext.RequestAborted);
            }
            catch (PdfException error) when (error.Code == "MalformedInput")
            {
                rejected = true;
            }
        }
        if (!rejected) throw new InvalidOperationException("The fixed malformed example unexpectedly opened.");
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new ContentResult
        {
            StatusCode = StatusCodes.Status422UnprocessableEntity,
            ContentType = "text/plain",
            Content = "The PDF example could not be read."
        };
    }

    public IActionResult OnGetInspect()
    {
        int pageCount;
        PdfPageInfo info;
        using (var source = new MemoryStream(4096))
        {
            using (var builder = PdfDocumentBuilder.Create())
            {
                builder.AddPage(new PdfPageSize(612, 792));
                builder.Save(source, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true },
                    HttpContext.RequestAborted);
            }
            source.Position = 0;
            using (var reader = PdfDocument.Open(source,
                new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, HttpContext.RequestAborted))
            {
                pageCount = reader.PageCount;
                info = reader.GetPageInfo(0, HttpContext.RequestAborted);
            }
        }
        var box = info.MediaBox;
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new
        {
            pageCount,
            pageIndex = info.PageIndex,
            mediaBox = new { left = box.Left, bottom = box.Bottom, right = box.Right, top = box.Top }
        });
    }
}
