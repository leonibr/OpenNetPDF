using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages.Structure;

public sealed class ValidationModel : PageModel
{
    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    public IActionResult OnGetReport(string recipe = StructureValidationSample.Recipe)
    {
        Headers();
        if (recipe != StructureValidationSample.Recipe) return NotFound();
        var report = StructureValidationSample.Run(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetControl(string control = StructureValidationSample.Control)
    {
        Headers();
        if (control != StructureValidationSample.Control) return NotFound();
        var refusal = StructureValidationSample.TraversalRefusal(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(refusal) { StatusCode = StatusCodes.Status422UnprocessableEntity };
    }

    public IActionResult OnGetAggregate(string recipe = StructureValidationSample.AggregateRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateRecipe) return NotFound();
        var report = StructureValidationSample.AggregateIdTree(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateDuplicateIdentifiers(string recipe = StructureValidationSample.AggregateDuplicateIdentifiersRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateDuplicateIdentifiersRecipe) return NotFound();
        var report = StructureValidationSample.AggregateDuplicateIdentifiers(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateMissingIdTree(string recipe = StructureValidationSample.AggregateMissingIdTreeRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateMissingIdTreeRecipe) return NotFound();
        var report = StructureValidationSample.AggregateMissingIdTree(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateParentTree(string recipe = StructureValidationSample.AggregateParentTreeRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateParentTreeRecipe) return NotFound();
        var report = StructureValidationSample.AggregateParentTree(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateContent(string recipe = StructureValidationSample.AggregateContentRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateContentRecipe) return NotFound();
        var report = StructureValidationSample.AggregateContent(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetUnsupportedRole(string recipe = StructureValidationSample.UnsupportedRoleRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.UnsupportedRoleRecipe) return NotFound();
        var report = StructureValidationSample.UnsupportedRole(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateUnsupportedRoles(string recipe = StructureValidationSample.AggregateUnsupportedRolesRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateUnsupportedRolesRecipe) return NotFound();
        var report = StructureValidationSample.AggregateUnsupportedRoles(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateParentBacklinks(string recipe = StructureValidationSample.AggregateParentBacklinksRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateParentBacklinksRecipe) return NotFound();
        var report = StructureValidationSample.AggregateParentBacklinks(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateBrokenParentBacklinks(string recipe = StructureValidationSample.AggregateBrokenParentBacklinksRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateBrokenParentBacklinksRecipe) return NotFound();
        var report = StructureValidationSample.AggregateBrokenParentBacklinks(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateDanglingChildren(string recipe = StructureDanglingChildSample.Recipe)
    {
        Headers();
        if (recipe != StructureDanglingChildSample.Recipe) return NotFound();
        var report = StructureDanglingChildSample.Run(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateRootContentChildren(string recipe = StructureValidationSample.AggregateRootContentRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateRootContentRecipe) return NotFound();
        var report = StructureValidationSample.AggregateRootContentChildren(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }

    public IActionResult OnGetAggregateRepeatedStructureReferences(string recipe = StructureValidationSample.AggregateRepeatedStructureRecipe)
    {
        Headers();
        if (recipe != StructureValidationSample.AggregateRepeatedStructureRecipe) return NotFound();
        var report = StructureValidationSample.AggregateRepeatedStructureReferences(HttpContext.RequestAborted);
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        return new JsonResult(report);
    }
}
