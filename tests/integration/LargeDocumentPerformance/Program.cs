using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenNetPdf;
using OpenNetPdf.Tests;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var limits = new PdfOpenOptions
{
    MaxWorkPerOperation = 500_000_000,
    MaxLifetimeWork = 2_000_000_000,
    Deadline = TimeSpan.FromMinutes(2)
};

if (args is ["prepare", var fixture, var fontPath, var root])
{
    byte[] compact = ContentFixture.Create(fixture, 500);
    await File.WriteAllBytesAsync(Path.Combine(root, "compact.pdf"), compact);

    using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 500_000_000 });
    await using var fontFile = File.OpenRead(fontPath);
    var font = await builder.EmbedTrueTypeFontAsync(fontFile);
    for (int number = 1; number <= 20; number++)
        builder.AddPage(PdfPageSize.Letter).DrawText(font, $"Attachment report page {number}", 36, 720, 12);
    byte[] payload = new byte[8 * 1024 * 1024];
    new Random(42).NextBytes(payload);
    using var attachment = new MemoryStream(payload, writable: false);
    await builder.AddAttachmentAsync("payload.bin", attachment, new PdfAttachmentOptions { FileName = "payload.bin" });
    await using var destination = File.Create(Path.Combine(root, "attachment-heavy.pdf"));
    await builder.SaveAsync(destination, new PdfSaveOptions { MaxOutputBytes = 16 * 1024 * 1024 });
    return;
}

if (args is not [var path, var operation])
    throw new ArgumentException("Supply a PDF path and operation.");

await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
    bufferSize: 4096, FileOptions.Asynchronous | FileOptions.RandomAccess);
var preview = operation == "validate" ? await PdfDocument.OpenPreviewAsync(source, limits) : null;
using var lazy = operation == "selected-text" ? await PdfDocument.OpenLazyAsync(source, limits) : null;
using var process = Process.GetCurrentProcess();
long workingSet = process.WorkingSet64;
long peakBefore = process.PeakWorkingSet64;
long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
long time = Stopwatch.GetTimestamp();
using var documentResult = operation switch
{
    "strict-open" => await PdfDocument.OpenAsync(source, limits),
    "validate" => await preview!.ValidateAsync(),
    _ => null
};
var previewResult = operation == "preview" ? await PdfDocument.OpenPreviewAsync(source, limits) : null;
using var indexResult = operation == "lazy-index" ? await PdfDocument.OpenLazyAsync(source, limits) : null;
var text = lazy is null ? null : await lazy.GetPageTextAsync(lazy.PageCount - 1);
double elapsed = Stopwatch.GetElapsedTime(time).TotalMilliseconds;
long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
process.Refresh();
long peakAfter = process.PeakWorkingSet64;

int count = documentResult?.PageCount ?? previewResult?.PageCount ?? indexResult?.PageCount
    ?? lazy?.PageCount ?? throw new ArgumentException($"Unknown operation {operation}.");
int last = count - 1;
var page = documentResult?.GetPageInfo(last) ?? previewResult?.GetPageInfo(last)
    ?? await (indexResult ?? lazy!).GetPageInfoAsync(last);
if (documentResult is not null)
    text = await documentResult.GetPageTextAsync(last);

Console.WriteLine(JsonSerializer.Serialize(new
{
    Operation = operation,
    PageCount = count,
    LastPage = page,
    TextSha256 = text is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Text))),
    Milliseconds = elapsed,
    AllocatedBytes = allocated,
    StartRssBytes = workingSet,
    PeakBeforeBytes = peakBefore,
    PeakAfterBytes = peakAfter,
    NewPeakBytes = Math.Max(0, peakAfter - peakBefore),
    Runtime = Environment.Version.ToString(),
    Assembly = typeof(PdfDocument).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
}));
