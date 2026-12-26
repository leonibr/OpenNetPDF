using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class DocumentInformationModel : PageModel
{
    public PdfDocumentInfo? Info { get; private set; }
    public IReadOnlyList<PdfPageInfo> Pages { get; private set; } = Array.Empty<PdfPageInfo>();

    public void OnGet() => ReadExample();

    public IActionResult OnGetMetadataLimit()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxDocumentInfoBytes = 1 });
        try { builder.SetDocumentInfo(new PdfDocumentInfo { Title = "Ω" }, token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.Operation == "SetDocumentInfo" && error.LimitName == "MaxDocumentInfoBytes")
        {
            token.ThrowIfCancellationRequested();
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return new ContentResult { StatusCode = StatusCodes.Status422UnprocessableEntity,
                ContentType = "text/plain", Content = "The document information exceeds the sample limit." };
        }
        throw new InvalidOperationException("The fixed information limit unexpectedly admitted its value.");
    }

    public IActionResult OnGetInspect()
    {
        ReadExample();
        var pages = Pages.Select(page => new { pageIndex = page.PageIndex,
            mediaBox = new { left = page.MediaBox.Left, bottom = page.MediaBox.Bottom, right = page.MediaBox.Right, top = page.MediaBox.Top } }).ToArray();
        var info = Info;
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new { pageCount = pages.Length, pages,
            documentInfo = new { title = info?.Title, author = info?.Author, subject = info?.Subject, keywords = info?.Keywords, creator = info?.Creator, producer = info?.Producer } });
    }

    private void ReadExample()
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using (var source = new MemoryStream(SampleDocuments.Limit))
        {
            SampleDocuments.WriteThreePages(source, token);
            source.Position = 0;
            using (var reader = PdfDocument.Open(source,
                new PdfOpenOptions { MaxInputBytes = SampleDocuments.Limit, LeaveOpen = true }, token))
            {
                var pages = new PdfPageInfo[reader.PageCount];
                for (var index = 0; index < pages.Length; index++) pages[index] = reader.GetPageInfo(index, token);
                Info = reader.GetDocumentInfo(token);
                Pages = pages;
            }
        }
        token.ThrowIfCancellationRequested();
    }
}
