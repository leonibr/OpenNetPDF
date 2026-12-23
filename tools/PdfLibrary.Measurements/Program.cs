using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using System.Text.Json;
using PdfLibrary;
if (args.Length == 2 && args[0] == "--extract-preflight")
{
    try { return await ExtractionPreflightBatch.Run(args[1]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}
if (args.Length == 3 && args[0] == "--extract-experiment" && ExtractionCollector.IsProfile(args[1]))
{
    try { return await ExtractionExperiment.Run(args[1], args[2]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}
if (args.Length == 2 && args[0] == "--extract-summarize")
{
    try { return ExtractionSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--text-summarize")
{
    try { return TextSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--text-experiment" && TextCollector.IsProfile(args[1]))
{
    try { return await TextExperiment.Run(args[1], args[2]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--revision-summarize")
{
    try { return RevisionSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--revision-experiment" && RevisionCollector.IsWorkload(args[1]))
{
    try { return await FlateExperiment.Run(args[1], args[2], revisions: true); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--object-summarize")
{
    try { return ObjectSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--object-experiment" && ObjectCollector.IsWorkload(args[1]))
{
    try { return await FlateExperiment.Run(args[1], args[2], objects: true); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--xref-summarize")
{
    try { return XrefSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--xref-experiment" && XrefCollector.IsWorkload(args[1]))
{
    try { return await FlateExperiment.Run(args[1], args[2], xref: true); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--ascii-summarize")
{
    try { return AsciiSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--ascii-experiment" && AsciiCollector.IsWorkload(args[1]))
{
    try { return await FlateExperiment.Run(args[1], args[2], ascii: true); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--flate-summarize")
{
    try { return FlateSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--flate-experiment" && FlateCollector.IsWorkload(args[1]))
{
    try { return await FlateExperiment.Run(args[1], args[2]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--vector-summarize")
{
    try { return VectorSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--vector-experiment" && args[1] is "simple" or "dense")
{
    try { return await VectorExperiment.Run(args[1], args[2]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--multipage-summarize")
{
    try { return MultipageSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 3 && args[0] == "--multipage-experiment" && args[1] is "1" or "10" or "1000")
{
    try { return await MultipageExperiment.Run(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), args[2]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--summarize")
{
    try { return MeasurementSummary.Run(args[1]); }
    catch (Exception) { WriteFailure("InvalidEvidence", 0, null); return 1; }
}

if (args.Length == 2 && args[0] == "--experiment")
{
    try { return await ProcessExperiment.Run(args[1]); }
    catch (Exception) { WriteFailure("OperationFailed", 0, null); return 1; }
}

var extractSingle = args.Length == 2 && args[0] == "--extract-single" && ExtractionCollector.IsProfile(args[1]);
var extractWarm = args.Length == 2 && args[0] == "--extract-warm" && ExtractionCollector.IsProfile(args[1]);
var extractHeap = args.Length == 2 && args[0] == "--extract-heap" && ExtractionCollector.IsProfile(args[1]);
var textHeap = args.Length == 2 && args[0] == "--text-heap" && TextCollector.IsProfile(args[1]);
var textWarm = args.Length == 2 && args[0] == "--text-warm" && TextCollector.IsProfile(args[1]);
var textSingle = args.Length == 2 && args[0] == "--text-single" && TextCollector.IsProfile(args[1]);
var vectorSingle = args.Length == 2 && args[0] == "--vector-single" && args[1] is "simple" or "dense";
var objectSingle = args.Length == 2 && args[0] == "--object-single" && ObjectCollector.IsWorkload(args[1]);
var objectWarm = args.Length == 2 && args[0] == "--object-warm" && ObjectCollector.IsWorkload(args[1]);
var objectHeap = args.Length == 2 && args[0] == "--object-heap" && ObjectCollector.IsWorkload(args[1]);
var xrefSingle = args.Length == 2 && args[0] == "--xref-single" && XrefCollector.IsWorkload(args[1]);
var revisionSingle = args.Length == 2 && args[0] == "--revision-single" && RevisionCollector.IsWorkload(args[1]);
var revisionWarm = args.Length == 2 && args[0] == "--revision-warm" && RevisionCollector.IsWorkload(args[1]);
var revisionHeap = args.Length == 2 && args[0] == "--revision-heap" && RevisionCollector.IsWorkload(args[1]);
var xrefWarm = args.Length == 2 && args[0] == "--xref-warm" && XrefCollector.IsWorkload(args[1]);
var xrefHeap = args.Length == 2 && args[0] == "--xref-heap" && XrefCollector.IsWorkload(args[1]);
var asciiSingle = args.Length == 2 && args[0] == "--ascii-single" && AsciiCollector.IsWorkload(args[1]);
var asciiWarm = args.Length == 2 && args[0] == "--ascii-warm" && AsciiCollector.IsWorkload(args[1]);
var asciiHeap = args.Length == 2 && args[0] == "--ascii-heap" && AsciiCollector.IsWorkload(args[1]);
var flateSingle = args.Length == 2 && args[0] == "--flate-single" && FlateCollector.IsWorkload(args[1]);
var flateWarm = args.Length == 2 && args[0] == "--flate-warm" && FlateCollector.IsWorkload(args[1]);
var flateHeap = args.Length == 2 && args[0] == "--flate-heap" && FlateCollector.IsWorkload(args[1]);
var vectorWarm = args.Length == 2 && args[0] == "--vector-warm" && args[1] is "simple" or "dense";
var vectorHeap = args.Length == 2 && args[0] == "--vector-heap" && args[1] is "simple" or "dense";
var multipageSingle = args.Length == 2 && args[0] == "--multipage-single" && args[1] is "1" or "10" or "1000";
var multipageWarm = args.Length == 2 && args[0] == "--multipage-warm" && args[1] is "1" or "10" or "1000";
var multipageHeap = args.Length == 2 && args[0] == "--multipage-heap" && args[1] is "1" or "10" or "1000";
var requestedPages = multipageSingle || multipageWarm || multipageHeap ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 0;
if (!extractSingle && !extractWarm && !extractHeap && !textHeap && !textWarm && !textSingle && !revisionSingle && !revisionWarm && !revisionHeap && !objectSingle && !objectWarm && !objectHeap && !xrefSingle && !xrefWarm && !xrefHeap && !asciiSingle && !asciiWarm && !asciiHeap && !flateSingle && !flateWarm && !flateHeap && !vectorSingle && !vectorWarm && !vectorHeap && !multipageSingle && !multipageWarm && !multipageHeap && (args.Length != 1 || (args[0] != "--single-letter" && args[0] != "--warm-letter" && args[0] != "--heap-letter" && args[0] != "--timing-single-letter" && args[0] != "--timing-warm-letter")))
{
    WriteFailure("InvalidArguments", 0, null);
    return 2;
}

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancelHandler;
var completedOperations = 0;
int? failedSampleIndex = null;
try
{
    var extractionInput = extractSingle || extractWarm || extractHeap ? ExtractionCollector.Load(args[1], cancellation.Token) : null;
    var textInput = textSingle || textWarm || textHeap ? TextCollector.Load(args[1]) : null;
    var revisionInput = revisionSingle || revisionWarm || revisionHeap ? RevisionCollector.Load(args[1]) : null;
    var objectInput = objectSingle || objectWarm || objectHeap ? ObjectCollector.Load(args[1]) : null;
    var xrefInput = xrefSingle || xrefWarm || xrefHeap ? XrefCollector.Load(args[1]) : null;
    var asciiInput = asciiSingle || asciiWarm || asciiHeap ? AsciiCollector.Load(args[1]) : null;
    var flateReaderInput = (flateSingle || flateWarm || flateHeap) && args[1] is "tiff-dense" or "png-mixed-dense" or "incompressible-read" or "expansion-read" or "expansion-limit" ? FlateReaderCollector.Load(args[1]) : null;
    var warm = extractWarm || textWarm || revisionWarm || objectWarm || xrefWarm || asciiWarm || flateWarm || vectorWarm || multipageWarm || args[0] is "--warm-letter" or "--timing-warm-letter";
    if (Environment.GetEnvironmentVariable("PDFLIBRARY_MEASUREMENT_READY") == "1")
        Console.Error.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = 1, recordKind = "ready", processId = Environment.ProcessId
        }));
    for (var index = 0; index < (warm ? 35 : 1); index++)
    {
        failedSampleIndex = index;
        cancellation.Token.ThrowIfCancellationRequested();
        var phase = warm ? (index < 5 ? "warmup" : "warm") : "cold";
        var record = extractionInput is not null ? ExtractionCollector.Collect(args[1], extractionInput, phase, index, cancellation.Token, extractHeap) :
            textInput is not null ? TextCollector.Collect(args[1], textInput, phase, index, cancellation.Token, textHeap) :
            revisionInput is not null ? RevisionCollector.Collect(args[1], revisionInput, phase, index, cancellation.Token, revisionHeap) :
            objectInput is not null ? ObjectCollector.Collect(args[1], objectInput, phase, index, cancellation.Token, objectHeap) :
            xrefInput is not null ? XrefCollector.Collect(args[1], xrefInput, phase, index, cancellation.Token, xrefHeap) :
            asciiInput is not null ? AsciiCollector.Collect(args[1], asciiInput, phase, index, cancellation.Token, asciiHeap) :
            flateReaderInput is not null ? FlateReaderCollector.Collect(args[1], flateReaderInput, phase, index, cancellation.Token, flateHeap) :
            flateSingle || flateWarm || flateHeap ? FlateCollector.Collect(args[1], phase, index, cancellation.Token, flateHeap) :
            vectorSingle || vectorWarm || vectorHeap ? VectorCollector.CollectTiming(args[1], warm ? (index < 5 ? "warmup" : "warm") : "cold", index, cancellation.Token, vectorHeap) :
            multipageSingle || multipageWarm || multipageHeap ? MultipageCollector.CollectTiming(requestedPages, warm ? (index < 5 ? "warmup" : "warm") : "cold", index, cancellation.Token, multipageHeap) :
            args[0] is "--timing-single-letter" or "--timing-warm-letter" ? TimingCollector.Collect(warm ? (index < 5 ? "warmup" : "warm") : "cold", index, cancellation.Token) :
            args[0] == "--heap-letter" ? HeapCollector.Collect(cancellation.Token) :
            Collect(warm ? "warm-letter" : "single-letter",
                warm ? (index < 5 ? "warmup" : "warm") : "single", index, cancellation.Token);
        var line = JsonSerializer.Serialize(record);
        cancellation.Token.ThrowIfCancellationRequested();
        Console.WriteLine(line);
        completedOperations++;
    }
    return 0;
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    WriteFailure("Cancelled", completedOperations, failedSampleIndex);
    return 130;
}
catch (Exception)
{
    WriteFailure("OperationFailed", completedOperations, failedSampleIndex);
    return 1;
}
finally { Console.CancelKeyPress -= cancelHandler; }

static void WriteFailure(string code, int completedOperations, int? failedSampleIndex) =>
    Console.Error.WriteLine(JsonSerializer.Serialize(new
    {
        schemaVersion = 1, recordKind = "failure", code, completedOperations, failedSampleIndex
    }));

static object Collect(string recordKind, string phase, int sampleIndex, CancellationToken cancellationToken)
{
    using var process = Process.GetCurrentProcess();
    var capturedUtc = DateTimeOffset.UtcNow;
    var beforeGc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
    var beforeCpu = process.TotalProcessorTime.Ticks;
    var beforeAllocation = GC.GetTotalAllocatedBytes(precise: true);
    var beforeElapsed = Stopwatch.GetTimestamp();
    long inputBytes;
    long outputBytes;
    string inputSha256;
    string outputSha256;
    int pageCount;
    PdfPageInfo info;
    using (var outputA = new MemoryStream(4096))
    using (var outputB = new MemoryStream(4096))
    {
        using (var builderA = PdfDocumentBuilder.Create())
        {
            builderA.AddPage(new PdfPageSize(612, 792));
            builderA.Save(outputA, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, cancellationToken);
        }
        inputBytes = outputA.Length;
        inputSha256 = Convert.ToHexString(SHA256.HashData(outputA.GetBuffer().AsSpan(0, checked((int)inputBytes))));
        outputA.Position = 0;
        using (var reader = PdfDocument.Open(outputA, new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, cancellationToken))
        {
            pageCount = reader.PageCount;
            info = reader.GetPageInfo(0, cancellationToken);
        }
        var box = info.MediaBox;
        if (pageCount != 1 || info.PageIndex != 0 || box != new PdfPageBox(0, 0, 612, 792))
            throw new InvalidOperationException("Fixed workflow fidelity check failed.");
        using (var builderB = PdfDocumentBuilder.Create())
        {
            builderB.AddPage(new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom));
            builderB.Save(outputB, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, cancellationToken);
        }
        outputBytes = outputB.Length;
        outputSha256 = Convert.ToHexString(SHA256.HashData(outputB.GetBuffer().AsSpan(0, checked((int)outputBytes))));
    }
    var elapsedTicks = Stopwatch.GetTimestamp() - beforeElapsed;
    var cpuTicks = process.TotalProcessorTime.Ticks - beforeCpu;
    var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - beforeAllocation;
    var gcCounts = new[] { GC.CollectionCount(0) - beforeGc[0], GC.CollectionCount(1) - beforeGc[1], GC.CollectionCount(2) - beforeGc[2] };
    var geometry = info.MediaBox;
    var record = new
    {
        schemaVersion = 1, recordKind, phase, sampleIndex,
        processId = process.Id, capturedUtc, runtimeVersion = Environment.Version.ToString(),
        gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
        pageCount, pageIndex = info.PageIndex,
        mediaBox = new { left = geometry.Left, bottom = geometry.Bottom, right = geometry.Right, top = geometry.Top },
        inputBytes, outputBytes, inputSha256, outputSha256,
        maxInputBytes = 4096, maxOutputBytes = 4096, leaveOpen = true, scratchBytes = 0,
        elapsedTicks, cpuTicks, allocatedBytes, gcCounts,
        startupTicks = (long?)null, observer = (object?)null, managedHeap = (object?)null,
        isolation = "not-configured"
    };
    return record;
}
