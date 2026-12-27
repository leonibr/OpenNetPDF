using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Writer = OpenNetPdf.PdfDocumentBuilder.ForwardText;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 2 || args[1] is not ("single" or "rows"))
    throw new ArgumentException("Expected host mode and single or rows.");
var mode = args[0];
var table = args[1] == "single" ? "whole" : "items";
string database = Environment.GetEnvironmentVariable("REPORT_DATABASE") ?? "Data Source=artifacts/database/reports.db;Pooling=False";
var slim = mode == "slim";
var direct = mode == "direct";
var builder = slim ? WebApplication.CreateSlimBuilder() :
    WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
if (!slim)
{
    builder.WebHost.UseKestrelCore();
    builder.Services.AddRoutingCore();
}
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
var buffers = new StreamingReport.InputBuffers();
long allocated = GC.GetTotalAllocatedBytes(true);
var clock = Stopwatch.StartNew();
Writer.Template template;
await using (var font = File.OpenRead("tests/fixtures/I11/ABeeZee-Regular.ttf"))
    template = await Writer.Template.PrepareAsync(font, Writer.FontMode.ABeeZeeLiteral, 10, true, 10, CancellationToken.None);
await using (var check = new SqliteConnection(database))
{
    await check.OpenAsync();
    await using var schema = check.CreateCommand();
    schema.CommandText = $"SELECT rowid, html FROM {table} LIMIT 0";
    await using var columns = await schema.ExecuteReaderAsync();
    if (columns.FieldCount != 2) throw new InvalidDataException();
}
Console.Error.WriteLine($"Report preparation {clock.Elapsed.TotalMilliseconds:F2} ms, {GC.GetTotalAllocatedBytes(true)-allocated} managed bytes");
await using var app = builder.Build();
TaskCompletionSource? gate = Environment.GetEnvironmentVariable("REPORT_PROBE") == "1" ?
    new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
Task Report(HttpContext context) => StreamingReport.Serve(context, database, table, template, buffers, gate?.Task, context.RequestAborted);
Task Home(HttpContext context)
{
    context.Response.ContentType = "text/html";
    return context.Response.WriteAsync("<a href='/report'>Download</a>", context.RequestAborted);
}
Task Acknowledge(HttpContext context)
{
    context.Response.StatusCode = gate?.TrySetResult() == true ? 204 : 409;
    return Task.CompletedTask;
}
if (direct)
{
    app.Run(context =>
    {
        var path = context.Request.Path;
        if (HttpMethods.IsGet(context.Request.Method))
        {
            if (path == "/report") return Report(context);
            if (path == "/") return Home(context);
        }
        if (gate is not null && path == "/ack" && HttpMethods.IsPost(context.Request.Method)) return Acknowledge(context);
        context.Response.StatusCode = 404;
        return Task.CompletedTask;
    });
}
else
{
    app.MapGet("/", (RequestDelegate)Home);
    app.MapGet("/report", (RequestDelegate)Report);
    if (gate is not null) app.MapPost("/ack", (RequestDelegate)Acknowledge);
}
await app.StartAsync();
Console.WriteLine(app.Urls.Single());
await app.WaitForShutdownAsync();
