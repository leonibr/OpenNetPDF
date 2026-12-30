using System.Globalization;
using Microsoft.Data.Sqlite;
using OpenNetPdf;

if (args is not [var database, var fontPath, var stagingDirectory, ..] || args.Length > 4)
    throw new ArgumentException("Supply a report database, TrueType font, and staging directory.");

var mode = args.Length == 4 ? args[3] : "staged";
if (mode is not ("buffered" or "staged" or "staged-limit" or "direct" or "direct-limit"))
    throw new ArgumentException("Expected buffered, staged, staged-limit, direct or direct-limit.");
Directory.CreateDirectory(stagingDirectory);
var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = Path.GetFullPath(database),
    Mode = SqliteOpenMode.ReadOnly,
    Pooling = false
}.ToString();
var host = WebApplication.CreateBuilder();
var app = host.Build();
app.MapGet("/report/{shape}", async (string shape, HttpContext context) =>
{
    if (shape is not ("single" or "rows"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    var token = context.RequestAborted;
    long before = args.Length == 4 ? GC.GetTotalAllocatedBytes(precise: true) : 0;
    try
    {
        if (mode is "direct" or "direct-limit")
        {
            SetHeaders(context.Response);
            await BuildReportAsync(shape == "single", context.Response.Body, token);
        }
        else
        {
            var path = Path.Combine(stagingDirectory, Path.GetRandomFileName());
            await using var staged = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            await BuildReportAsync(shape == "single", staged, token);
            token.ThrowIfCancellationRequested();

            staged.Position = 0;
            SetHeaders(context.Response);
            context.Response.ContentLength = staged.Length;
            await staged.CopyToAsync(context.Response.Body, 64 * 1024, token);
        }
    }
    catch (Exception) when (context.Response.HasStarted)
    {
        context.Abort();
        throw;
    }
    finally
    {
        if (args.Length == 4)
        {
            long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            Console.WriteLine(FormattableString.Invariant($"Allocated={allocated} Canceled={token.IsCancellationRequested}"));
        }
    }
});
await app.RunAsync();

static void SetHeaders(HttpResponse response)
{
    response.ContentType = "application/pdf";
    response.Headers.ContentDisposition = "attachment; filename=inventory.pdf";
}

async Task BuildReportAsync(bool single, Stream destination, CancellationToken cancellationToken)
{
    const int linesPerPage = 40;
    const int maxPages = 1000;
    using var document = PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = maxPages,
        MaxLifetimeTextCodeUnits = 4_000_000,
        MaxAccountedStorageBytes = 256 * 1024 * 1024,
        MaxWorkPerOperation = 500_000_000,
        MaxLifetimeWork = 2_000_000_000
    });

    PdfFont font;
    await using (var input = File.OpenRead(fontPath))
        font = await document.EmbedTrueTypeFontAsync(input,
            new PdfFontOptions { MaxInputBytes = 65_536 }, cancellationToken);

    int line = 0;
    int pageNumber = 0;
    PdfPageBuilder? page = null;
    void AddLine(string text)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (line == 0)
        {
            pageNumber++;
            page = document.AddPage(PdfPageSize.Letter);
            page.DrawText(font, "Inventory report", 35, 750, 10, cancellationToken);
        }

        line++;
        page!.DrawText(font, text, 35, 750 - 17 * line, 10, cancellationToken);
        if (line == linesPerPage)
        {
            page.DrawText(font, "Page " + pageNumber.ToString(CultureInfo.InvariantCulture),
                35, 53, 10, cancellationToken);
            line = 0;
        }
    }

    InventoryInput.Read(single, mode == "buffered", connectionString, AddLine, cancellationToken);
    if (pageNumber != maxPages || line != 0)
        throw new InvalidDataException("Expected a complete 1,000-page inventory fixture.");
    await document.SaveAsync(destination, new PdfSaveOptions
    {
        LeaveOpen = true,
        MaxOutputBytes = (mode is "staged-limit" or "direct-limit" ? 8 : 32) * 1024 * 1024
    }, cancellationToken);
}
