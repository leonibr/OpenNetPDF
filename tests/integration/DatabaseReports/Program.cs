using FontMode = OpenNetPdf.PdfDocumentBuilder.ForwardText.FontMode;
using System.Diagnostics;
using System.Globalization;
using AngleSharp.Html.Parser;
using Microsoft.Data.Sqlite;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
const string folder = "artifacts/database";
Directory.CreateDirectory(folder);
string database = Environment.GetEnvironmentVariable("REPORT_DATABASE") ?? "Data Source=artifacts/database/reports.db;Pooling=False";
if (args[0] == "check-codec")
{
    ManagedCodecChecks.Run();
    return;
}
if (args[0] == "seed")
{
    using var db = new SqliteConnection(database);
    db.Open();
    using var tx = db.BeginTransaction();
    using var cmd = db.CreateCommand();
    cmd.Transaction = tx;
    cmd.CommandText = "CREATE TABLE items(html TEXT); CREATE TABLE whole(html TEXT)";
    cmd.ExecuteNonQuery();
    cmd.CommandText = "INSERT INTO items VALUES ($html)";
    var value = cmd.Parameters.Add("$html", SqliteType.Text);
    for (int id = 1; id <= 500; id++)
    {
        value.Value = string.Concat(Enumerable.Range(1, 80).Select(i => $"<p>{Line(id, i)}</p>"));
        cmd.ExecuteNonQuery();
    }
    cmd.CommandText = "INSERT INTO whole SELECT group_concat(html,'') FROM (SELECT html FROM items ORDER BY rowid)";
    cmd.ExecuteNonQuery();
    tx.Commit();
    return;
}
if (args[0] == "verify")
{
    using var pdf = UglyToad.PdfPig.PdfDocument.Open(args[1]);
    int pages = args.Length == 3 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1000;
    if (pdf.NumberOfPages != pages) throw new InvalidDataException($"Pages {pdf.NumberOfPages}");
    foreach (var p in pdf.GetPages())
    {
        var text = string.Concat(p.Text.Where(c => !char.IsWhiteSpace(c)));
        int page = p.Number;
        var expected = new[] { "Inventory report" }.Concat(Enumerable.Range((page - 1) % 2 * 40 + 1, 40)
            .Select(i => Line((page + 1) / 2, i))).Append($"Page {page}");
        if (!text.Contains(string.Concat(expected).Replace(" ", ""), StringComparison.Ordinal))
            throw new InvalidDataException($"Unexpected content {page} {text[..Math.Min(100,text.Length)]}");
    }
    return;
}
var engine = args[0];
bool combined = engine == "stream-managed";
if (combined) engine = "stream-m10";
var buffers = combined ? new StreamingReport.InputBuffers() : null;
var table = args[1] == "single" ? "whole" : "items";
var builder = WebApplication.CreateSlimBuilder();
OpenNetPdf.PdfDocumentBuilder.ForwardText.Template? template = null;
if (engine.StartsWith("stream", StringComparison.Ordinal))
{
    var allocated = GC.GetTotalAllocatedBytes(true);
    var setup = Stopwatch.StartNew();
    int trial = 0;
    if (engine.StartsWith("stream-m", StringComparison.Ordinal) &&
        (!int.TryParse(engine.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out trial) || trial is < 1 or > 10))
        throw new ArgumentOutOfRangeException(nameof(engine));
    bool retained = engine == "stream-compressed" || trial != 0;
    int round = retained ? 10 : 0;
    if (retained) engine = "stream-literal";
    if (engine.StartsWith("stream-r", StringComparison.Ordinal))
    {
        round = int.Parse(engine.AsSpan(8), CultureInfo.InvariantCulture);
        engine = "stream-literal";
    }
    var mode = engine switch
    {
        "stream" => FontMode.Identity,
        "stream-hex" => FontMode.ABeeZeeHex,
        "stream-literal" => FontMode.ABeeZeeLiteral,
        "stream-helvetica" => FontMode.Helvetica,
        _ => throw new ArgumentException(nameof(engine))
    };
    await using var font = mode == FontMode.Helvetica ? null : File.OpenRead("tests/fixtures/I11/ABeeZee-Regular.ttf");
    template = await OpenNetPdf.PdfDocumentBuilder.ForwardText.Template.PrepareAsync(font, mode, round, retained, trial, CancellationToken.None);
    // Fail before accepting traffic when the configured report source is missing.
    // This query validates column names and reads no report rows.
    await using var check = new SqliteConnection(database);
    await check.OpenAsync();
    await using var schema = check.CreateCommand();
    schema.CommandText = $"SELECT rowid, html FROM {table} LIMIT 0";
    await using var columns = await schema.ExecuteReaderAsync();
    if (columns.FieldCount != 2) throw new InvalidDataException();
    Console.Error.WriteLine($"Report preparation {setup.Elapsed.TotalMilliseconds:F2} ms, {GC.GetTotalAllocatedBytes(true) - allocated} managed bytes");
}
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
var app = builder.Build();
// Only the independent browser probe may pause a request after its first page.
TaskCompletionSource? firstPageRead = null;
if (template is not null && Environment.GetEnvironmentVariable("REPORT_PROBE") == "1")
{
    firstPageRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
    app.MapPost("/ack", () => firstPageRead.TrySetResult() ? Results.NoContent() : Results.Conflict());
}
app.MapGet("/", () => Results.Content("<a href='/report'>Download</a>", "text/html"));
// Keep the buffered HTML parser and peer writers out of the streaming handler.
if (template is not null)
{
    app.MapGet("/report", (HttpContext http) =>
        StreamingReport.Serve(http, database, table, template, buffers, firstPageRead?.Task, http.RequestAborted));
}
else app.MapGet("/report", async (HttpContext http, CancellationToken token) =>
{
    long start = GC.GetTotalAllocatedBytes(true);
    var clock = Stopwatch.StartNew();
    var path = Path.Combine(folder, Path.GetRandomFileName());
    int rows = 0, pages = 0, chars = 0;
    double firstLayout = 0;
    try
    {
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        var writer = await Writers.CreateAsync(engine, file, token);
        Exception? primary = null;
        try
        {
            var parser = new HtmlParser();
            await using var db = new SqliteConnection(database);
            await db.OpenAsync(token);
            await using var cmd = db.CreateCommand();
            cmd.CommandText = $"SELECT html FROM {table} ORDER BY rowid";
            await using var reader = await cmd.ExecuteReaderAsync(System.Data.CommandBehavior.SequentialAccess, token);
            while (await reader.ReadAsync(token))
            {
                rows++;
                var html = reader.GetString(0);
                chars += html.Length;
                using var doc = parser.ParseDocument(html);
                foreach (var block in doc.QuerySelectorAll("p").Chunk(40))
                {
                    token.ThrowIfCancellationRequested();
                    if (block.Length != 40) throw new InvalidDataException();
                    var lines = new[] { "Inventory report" }.Concat(block.Select(p => p.TextContent)).Append($"Page {++pages}").ToArray();
                    await writer.AddAsync(lines);
                    if (pages == 1) firstLayout = clock.Elapsed.TotalMilliseconds;
                }
            }
            await writer.Finish();
        }
        catch (Exception e)
        {
            primary = e;
            throw;
        }
        finally
        {
            try { writer.Dispose(); }
            catch (Exception cleanup) when (primary is not null) { Console.Error.WriteLine(cleanup); }
        }
        file.Position = 0;
        http.Response.ContentType = "application/pdf";
        http.Response.Headers.ContentDisposition = "attachment; filename=inventory.pdf";
        http.Response.ContentLength = file.Length;
        var ready = clock.Elapsed.TotalMilliseconds;
        await file.CopyToAsync(http.Response.Body, 65536, token);
        await http.Response.CompleteAsync();
        Console.WriteLine(FormattableString.Invariant($"RESULT {rows} {pages} {chars} {firstLayout:F2} {ready:F2} {clock.Elapsed.TotalMilliseconds:F2} {GC.GetTotalAllocatedBytes(true)-start} {file.Length}"));
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e);
        Console.WriteLine($"ERROR {rows} {pages} {e.GetType().Name} {e.Message.ReplaceLineEndings(" ")}");
        throw;
    }
});
await app.StartAsync();
Console.WriteLine(app.Urls.Single());
await app.WaitForShutdownAsync();

static string Line(int id, int i) => $"Record {id:D4} item {i:D3}   Distribution center   Batch {id*i:D6}   Quantity {i*17:D5}";
