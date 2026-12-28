using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Release;

public sealed class DistributionModel : PageModel
{
    public IActionResult OnGetLicense() => Download("distribution-license", "LICENSE");

    public IActionResult OnGetNotices() => Download("distribution-notices", "THIRD-PARTY-NOTICES");

    public IActionResult OnGetGuide() => Download("distribution-r1-guide", "r1-guide.md");

    private IActionResult Download(string resource, string filename)
    {
        var token = HttpContext.RequestAborted;
        token.ThrowIfCancellationRequested();
        using var source = typeof(DistributionModel).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The distribution notice resource is missing.");
        const int limit = 65_536;
        if (source.Length > limit) throw new InvalidOperationException("The distribution notice exceeds the sample limit.");
        var bytes = new byte[checked((int)source.Length)];
        source.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(bytes, "text/plain; charset=utf-8", filename);
    }
}
