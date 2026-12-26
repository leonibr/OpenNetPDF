using Microsoft.AspNetCore.StaticFiles;
using OpenNetPdf;
using System.Text.Json;
using OpenNetPdf.Samples.Reporting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 20_000_000);
var app = builder.Build();
var assets = Path.GetFullPath(builder.Configuration["assets"] ?? "artifacts/report-studio/assets");
var scenes = Path.GetFullPath(builder.Configuration["scenes"] ?? "artifacts/report-studio");
var fontFiles = new[] { "Lato-Regular.ttf", "Lato-Bold.ttf", "Spectral-Regular.ttf", "IBMPlexMono-Regular.ttf" };
var fontMetrics = new Lazy<FontMetrics[]>(() => FontMetrics.Read(assets, fontFiles));
var reportFiles = new[] { "the-grid-at-dusk", "how-a-leaf-learns-summer" };
var photoFiles = new[] { "wind", "solar", "crops", "greenhouse" };

var staticTypes = new FileExtensionContentTypeProvider();
staticTypes.Mappings[".mjs"] = "text/javascript";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = staticTypes });
app.MapGet("/", () =>
{
    var index = Path.Combine(app.Environment.WebRootPath, "folio-app", "index.html");
    return File.Exists(index)
        ? Results.File(index, "text/html; charset=utf-8")
        : Results.Problem("Install and build the Angular editor with npm ci and npm run build in samples/OpenNetPdf.Samples.ReportStudio.", statusCode: 503);
});
app.MapGet("/api/font-metrics", () => fontMetrics.Value);
app.MapPost("/api/fonts/inspect", (SceneFont font, CancellationToken token) =>
{
    try
    {
        return Results.Ok(FontMetrics.ReadImported(font, token));
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (OpenNetPdf.PdfException error)
    {
        return Results.BadRequest(new { error = $"OpenNetPdf could not embed this font. {error.Message}" });
    }
});
app.MapGet("/api/templates", () => reportFiles);
app.MapGet("/api/templates/{name}", (string name) => KnownFile(reportFiles, name, scenes, ".json", "application/json"));
app.MapGet("/photos/{name}", (string name) => KnownFile(photoFiles, name, assets, ".jpg", "image/jpeg"));
app.MapGet("/fonts/{name}", (string name) => KnownFile(fontFiles, name, Path.Combine(assets, "fonts"), "", "font/ttf"));
app.MapPost("/api/export", async (ReportScene scene, bool? proof, HttpContext context, CancellationToken token) =>
{
    try
    {
        List<ScenePrintBoxes>? proofBoxes = proof is true ? [] : null;
        var pdf = await ScenePdf.RenderAsync(scene, assets, fontFiles, photoFiles, token, proofBoxes);
        if (proofBoxes is not null)
        {
            var boxes = proofBoxes.Select(page => new[] { Coordinates(page.Trim), Coordinates(page.Bleed), Coordinates(page.Sheet) });
            context.Response.Headers["X-Folio-Print-Boxes"] = JsonSerializer.Serialize(boxes);
            context.Response.Headers.CacheControl = "no-store";
        }
        return Results.File(pdf, "application/pdf", "report.pdf");
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (OpenNetPdf.PdfException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
});
app.Run();

static double[] Coordinates(PdfPageBox box) => [box.Left, box.Bottom, box.Right, box.Top];

static IResult KnownFile(string[] permitted, string name, string root, string extension, string contentType)
{
    if (!permitted.Contains(name, StringComparer.Ordinal))
        return Results.NotFound();
    var path = Path.Combine(root, name + extension);
    return File.Exists(path) ? Results.File(path, contentType) : Results.NotFound();
}
