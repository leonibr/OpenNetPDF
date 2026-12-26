using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Patterns;

public sealed class IndexModel : PageModel
{
    public void OnGet()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
}
