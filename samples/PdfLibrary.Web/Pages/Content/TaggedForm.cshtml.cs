using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace PdfLibrary.Web.Pages.Content;

public sealed class TaggedFormModel : PageModel
{
    public void OnGet()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public IActionResult OnGetJourney()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return new JsonResult(TaggedFormTextEditSample.Run(HttpContext.RequestAborted));
    }
}
