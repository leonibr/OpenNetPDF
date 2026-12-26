using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class TransparencyModel : PageModel
{
    public void OnGet()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store"; Response.Headers.XContentTypeOptions = "nosniff";
    }
}
