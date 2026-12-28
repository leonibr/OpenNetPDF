using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

if (args.Length == 2 && args[0] == "verify")
{
    using var pdf = UglyToad.PdfPig.PdfDocument.Open(args[1]);
    if (pdf.NumberOfPages != 2) throw new InvalidDataException("Expected two pages.");
    foreach (var page in pdf.GetPages())
    {
        Console.WriteLine($"{args[1]} page {page.Number}, {page.Paths.Sum(path => path.Count)} subpaths");
        if (page.Paths.Sum(path => path.Count) != 100) return 1;
    }
    return 0;
}
if (args.Length != 5)
{
    Console.Error.WriteLine("Usage: <adapter> <workload> <fixture> <expected-page-count> <result.json>");
    return 2;
}

var (key, workload, fixture, result) = (args[0], args[1], args[2], args[4]);
var expectedPages = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
var adapter = Adapters.Select(key);
var rows = new List<Sample>();
string? error = null;
long? bytes = workload == "create" ? null : new FileInfo(fixture).Length;

using var process = Process.GetCurrentProcess();
try
{
    if (key == "gembox") GemBox.Pdf.ComponentInfo.SetLicense("FREE-LIMITED-KEY");
    if (workload == "create" && adapter.Create is null) throw new NotSupportedException("Adapter has no creation interface in this suite.");
    var large = workload == "open-large";
    int warmups = large ? 1 : 5, count = large ? 5 : 31;
    if (workload == "open-report") (warmups, count) = (2, 7);

    void Execute(bool measured)
    {
        using var destination = workload == "create" ? new MemoryStream() : null;
        if (large)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        process.Refresh();
        long startRss = process.WorkingSet64, startAlloc = GC.GetTotalAllocatedBytes(precise: true);
        long start = Stopwatch.GetTimestamp();
        int pages = 0;
        switch (workload)
        {
            case "create": adapter.Create!(destination!); break;
            default: pages = adapter.Open(fixture); break;
        }
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - startAlloc;
        process.Refresh();
        if (destination is not null)
        {
            if (!destination.TryGetBuffer(out var output) || output.Count == 0)
                throw new InvalidDataException("The output stream is empty.");
            bytes = output.Count;
            if (!measured)
                File.WriteAllBytes(Path.ChangeExtension(result, ".pdf"), output.AsSpan());
        }
        else if (pages != expectedPages)
            throw new InvalidDataException($"Expected {expectedPages} pages, got {pages}.");

        if (measured) rows.Add(new(elapsed, allocated, startRss, process.WorkingSet64));
    }

    for (var iteration = 0; iteration < warmups; iteration++)
        Execute(false);
    for (var iteration = 0; iteration < count; iteration++)
        Execute(true);
}
catch (Exception exception)
{
    error = exception.GetType().Name + ": " + exception.Message;
}

var outputResult = new
{
    adapter.Name, adapter.Version, adapter.License, Workload = workload,
    Fixture = Path.GetFileName(fixture), Bytes = bytes, Runtime = RuntimeInformation.FrameworkDescription,
    RssHighWaterBytes = process.PeakWorkingSet64, Error = error, Samples = rows
};
File.WriteAllText(result, JsonSerializer.Serialize(outputResult, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"{adapter.Name,-18} {workload,-13} {rows.Count,2} samples {error}");
return 0;

internal sealed record Sample(double Ms, long AllocatedBytes, long StartRssBytes, long EndRssBytes);
