using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using OpenNetPdf;

internal static class TimingCollector
{
    internal static object Collect(string phase, int index, CancellationToken token)
    {
        var capturedUtc = DateTimeOffset.UtcNow;
        using var process = Process.GetCurrentProcess();
        var gcBefore = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var cpuBefore = process.TotalProcessorTime.Ticks;
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var wholeStarted = Stopwatch.GetTimestamp();
        var timings = new List<OperationTiming>(6);
        PdfPageInfo info; int count; long inputBytes; long outputBytes; string inputSha256; string outputSha256;
        using (var sourceA = new MemoryStream(capacity: 4096))
        using (var outputB = new MemoryStream(capacity: 4096))
        {
            token.ThrowIfCancellationRequested();
            var letterSize = new PdfPageSize(612, 792);
            var started = Stopwatch.GetTimestamp();
            using (var builderA = PdfDocumentBuilder.Create())
            {
                builderA.AddPage(letterSize);
                var elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("generate-a", elapsed));
                token.ThrowIfCancellationRequested();
                var saveOptions = new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true };
                started = Stopwatch.GetTimestamp();
                builderA.Save(sourceA, saveOptions, token);
                elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("save-a", elapsed));
            }
            inputBytes = sourceA.Length;
            inputSha256 = Convert.ToHexString(SHA256.HashData(sourceA.GetBuffer().AsSpan(0, checked((int)inputBytes))));
            sourceA.Position = 0;
            token.ThrowIfCancellationRequested();
            var openOptions = new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true };
            started = Stopwatch.GetTimestamp();
            using (var document = PdfDocument.Open(sourceA, openOptions, token))
            {
                var elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("open-a", elapsed));
                count = document.PageCount;
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                info = document.GetPageInfo(0, token);
                elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("inspect-a", elapsed));
            }
            var box = info.MediaBox;
            if (count != 1 || info.PageIndex != 0 || box.Left != 0 || box.Bottom != 0 || box.Right != 612 || box.Top != 792) throw new InvalidDataException();
            var pageSize = new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom);
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            using (var builderB = PdfDocumentBuilder.Create())
            {
                builderB.AddPage(pageSize);
                var elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("generate-b", elapsed));
                token.ThrowIfCancellationRequested();
                var saveOptions = new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true };
                started = Stopwatch.GetTimestamp();
                builderB.Save(outputB, saveOptions, token);
                elapsed = Stopwatch.GetTimestamp() - started;
                timings.Add(new("save-b", elapsed));
            }
            outputBytes = outputB.Length;
            outputSha256 = Convert.ToHexString(SHA256.HashData(outputB.GetBuffer().AsSpan(0, checked((int)outputBytes))));
        }
        var wholeElapsed = Stopwatch.GetTimestamp() - wholeStarted;
        var cpuTicks = process.TotalProcessorTime.Ticks - cpuBefore;
        var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
        var gcCounts = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] };
        return new
        {
            schemaVersion = 1, recordKind = "timing-letter", instrumented = true, phase, sampleIndex = index,
            processId = Environment.ProcessId, capturedUtc, runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            pageCount = count, pageIndex = info.PageIndex, mediaBox = new { left = info.MediaBox.Left, bottom = info.MediaBox.Bottom, right = info.MediaBox.Right, top = info.MediaBox.Top },
            inputBytes, outputBytes, inputSha256, outputSha256, maxInputBytes = 4096, maxOutputBytes = 4096, leaveOpen = true, scratchBytes = 0,
            operationTimings = timings,
            wholeWorkflow = new { scope = "instrumented-roundtrip", elapsedTicks = wholeElapsed, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
            perPhaseCounters = new { cpu = "unmeasured", allocatedBytes = "unmeasured", gc = "unmeasured" },
            counterPlacement = "Before: generation GC counts, process CPU, precise allocated bytes, whole Stopwatch. After owners/buffers disposal: whole Stopwatch, CPU, allocated bytes, GC counts. Phase Stopwatch brackets only named public calls; options, hashing, resets, validation and disposal outside phase windows. Probe/read/collection storage overhead retained; no subtraction or phase sum reconstruction. JSON serialization outside whole counter interval.",
            isolation = "not-configured"
        };
    }
    private sealed record OperationTiming(string name, long elapsedTicks);
}
