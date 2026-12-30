using System.Runtime;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.Net.Http.Headers;

if (args is not (["seed", _] or ["seed", _, "4096" or "65536"]
    or ["serve", _] or ["serve", _, "framework" or "direct" or "buffered"]))
{
    Console.Error.WriteLine("Usage: SqliteBrowserDownload seed <database path> [4096|65536]");
    Console.Error.WriteLine("       SqliteBrowserDownload serve <database path> [framework|direct|buffered]");
    return 1;
}

var path = Path.GetFullPath(args[1]);
if (args[0] == "seed")
{
    int pageSize = args.Length == 3 && args[2] == "65536" ? 65536 : 4096;
    var created = Fixture.Create(path, pageSize);
    Console.WriteLine(JsonSerializer.Serialize(created, DownloadJsonContext.Default.Fixture));
    return 0;
}

var fixture = Fixture.Load(path);
var readMode = args.Length == 3 ? args[2] : "direct";
var pageCacheKib = ReadSetting("SQLITE_DOWNLOAD_CACHE_KIB", 64, 2000);
var batchKib = ReadSetting("SQLITE_DOWNLOAD_BATCH_KIB", 512, 1024);
var readKib = ReadSetting("SQLITE_DOWNLOAD_SLICE_KIB", 64, 1024);
var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
var app = builder.Build();
var entityTag = new EntityTagHeaderValue($"\"{fixture.Sha256}\"");
var activeDownloads = 0;
var completedRequests = 0;
var cancelledRequests = 0;
var lastFullDownloadCacheBytes = 0;

app.MapGet("/", () => Results.Content("""
    <!doctype html>
    <html lang="en">
    <head><meta charset="utf-8"><title>SQLite download test</title></head>
    <body><main><h1>SQLite download test</h1><a href="/download">Download 500 MB PDF</a></main></body>
    </html>
    """, "text/html"));

app.MapMethods("/download", ["GET", "HEAD"], async (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    Interlocked.Increment(ref activeDownloads);
    try
    {
        using var connection = Fixture.Open(path);
        if (pageCacheKib > 0)
        {
            using var cache = connection.CreateCommand();
            cache.CommandText = $"PRAGMA cache_size = {-pageCacheKib}";
            cache.ExecuteNonQuery();
        }
        using var blob = readMode == "direct"
            ? new DirectReadBlob(connection)
            : new SqliteBlob(connection, "payload", "content", Fixture.RowId, readOnly: true);
        var headers = context.Request.Headers;
        bool fullDownload = HttpMethods.IsGet(context.Request.Method)
            && !headers.ContainsKey(HeaderNames.Range) && !headers.ContainsKey(HeaderNames.IfRange)
            && !headers.ContainsKey(HeaderNames.IfMatch) && !headers.ContainsKey(HeaderNames.IfNoneMatch)
            && !headers.ContainsKey(HeaderNames.IfModifiedSince) && !headers.ContainsKey(HeaderNames.IfUnmodifiedSince);
        if (fullDownload && readMode == "buffered")
        {
            // This opt-in control intentionally materializes the fixed test
            // payload before sending headers. Conditional requests stay on SQLite.
            var token = context.RequestAborted;
            if (blob.Length != Fixture.Size)
                throw new InvalidDataException("The fixture length changed.");
            var bytes = new byte[Fixture.Size];
            for (int at = 0; at < bytes.Length;)
            {
                token.ThrowIfCancellationRequested();
                int count = Math.Min(64 * 1024, bytes.Length - at);
                blob.ReadExactly(bytes.AsSpan(at, count));
                at += count;
            }
            token.ThrowIfCancellationRequested();
            using var body = new MemoryStream(bytes, writable: false);
            await Results.File(body, Fixture.ContentType, Fixture.FileName,
                entityTag: entityTag, enableRangeProcessing: true).ExecuteAsync(context);
        }
        else if (fullDownload && batchKib > 0 && readMode == "direct")
            await WriteBatchedDownload(context, blob, entityTag, batchKib * 1024, Math.Max(1, readKib) * 1024);
        else
            await Results.File(blob, Fixture.ContentType, Fixture.FileName,
                entityTag: entityTag, enableRangeProcessing: true).ExecuteAsync(context);

        if (fullDownload && !context.RequestAborted.IsCancellationRequested &&
            SQLitePCL.raw.sqlite3_db_status(connection.Handle, SQLitePCL.raw.SQLITE_DBSTATUS_CACHE_USED,
                out int cacheBytes, out _, 0) == SQLitePCL.raw.SQLITE_OK)
            Volatile.Write(ref lastFullDownloadCacheBytes, cacheBytes);
    }
    finally
    {
        if (context.RequestAborted.IsCancellationRequested)
            Interlocked.Increment(ref cancelledRequests);
        else
            Interlocked.Increment(ref completedRequests);

        Interlocked.Decrement(ref activeDownloads);
    }
});

app.MapGet("/stats", () => Results.Json(new DownloadStats(
    fixture.Length, fixture.Sha256, fixture.PageSize, readMode, pageCacheKib, batchKib,
    Volatile.Read(ref lastFullDownloadCacheBytes), GCSettings.IsServerGC, GC.GetTotalMemory(false),
    Volatile.Read(ref activeDownloads), Volatile.Read(ref completedRequests),
    Volatile.Read(ref cancelledRequests), GC.GetTotalAllocatedBytes(precise: true)),
    DownloadJsonContext.Default.DownloadStats));

await app.StartAsync();
Console.WriteLine($"READY {app.Urls.Single()}");
await app.WaitForShutdownAsync();
return 0;

static int ReadSetting(string name, int fallback, int maximum)
{
    var value = Environment.GetEnvironmentVariable(name);
    if (value is null) return fallback;
    if (int.TryParse(value, out var number) && number >= 0 && number <= maximum) return number;
    throw new ArgumentException($"Expected {name} between 0 and {maximum}.");
}

static async Task WriteBatchedDownload(HttpContext context, SqliteBlob blob, EntityTagHeaderValue entityTag, int batchBytes, int readBytes)
{
    var response = context.Response;
    var token = context.RequestAborted;
    response.ContentType = Fixture.ContentType;
    response.ContentLength = blob.Length;
    response.Headers.ETag = entityTag.ToString();
    response.Headers.AcceptRanges = "bytes";
    var disposition = new ContentDispositionHeaderValue("attachment");
    disposition.SetHttpFileName(Fixture.FileName);
    response.GetTypedHeaders().ContentDisposition = disposition;

    try
    {
        await response.StartAsync(token);
        var writer = response.BodyWriter;
        long remaining = blob.Length;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            int pending = (int)Math.Min(batchBytes, remaining);
            while (pending > 0)
            {
                int size = Math.Min(readBytes, pending);
                int read = blob.Read(writer.GetSpan(size)[..size]);
                if (read == 0) throw new EndOfStreamException("SQLite BLOB ended before its stated length.");
                writer.Advance(read);
                remaining -= read;
                pending -= read;
            }
            var flush = await writer.FlushAsync(token);
            if (flush.IsCanceled || flush.IsCompleted)
            {
                if (remaining > 0) context.Abort();
                return;
            }
        }
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
        context.Abort();
    }
}

internal sealed class DirectReadBlob(SqliteConnection connection)
    : SqliteBlob(connection, "payload", "content", Fixture.RowId, readOnly: true)
{
    // SQLite reads are synchronous. Use the caller's copy buffer directly.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<int>(cancellationToken)
            : ValueTask.FromResult(Read(buffer.Span));
}

internal sealed record DownloadStats(long Bytes, string Sha256, long PageSize, string ReadMode,
    int PageCacheKib, int BatchKib, int SqlitePagerBytes, bool ServerGc, long ManagedHeapBytes,
    int Active, int Completed, int Cancelled, long AllocatedBytes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Fixture))]
[JsonSerializable(typeof(DownloadStats))]
internal partial class DownloadJsonContext : JsonSerializerContext;
