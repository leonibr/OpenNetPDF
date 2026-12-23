using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using PdfLibrary;

internal static class HeapCollector
{
    private sealed record HeapSample(string stage, string status, long? bytes, string? reason,
        long timestampTicks, long probeTicks, int[] gcCounts);

    public static object Collect(CancellationToken cancellationToken)
    {
        var capturedUtc = DateTimeOffset.UtcNow;
        var samples = new List<HeapSample>(5);
        var started = Stopwatch.GetTimestamp();
        void Probe(string stage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var before = Stopwatch.GetTimestamp();
            long? bytes = null;
            string? reason = null;
            try { bytes = GC.GetTotalMemory(forceFullCollection: false); }
            catch (Exception) { reason = "ManagedEstimateUnavailable"; }
            var after = Stopwatch.GetTimestamp();
            samples.Add(new HeapSample(stage, bytes.HasValue ? "measured" : "unavailable", bytes, reason,
                before - started, after - before,
                [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)]));
        }

        long inputBytes;
        long outputBytes;
        string inputSha256;
        string outputSha256;
        int pageCount;
        PdfPageInfo info;
        Probe("before-builder");
        using (var outputA = new MemoryStream(4096))
        using (var outputB = new MemoryStream(4096))
        {
            using (var builderA = PdfDocumentBuilder.Create())
            {
                builderA.AddPage(new PdfPageSize(612, 792));
                builderA.Save(outputA, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, cancellationToken);
            }
            Probe("after-save-a");
            inputBytes = outputA.Length;
            inputSha256 = Convert.ToHexString(SHA256.HashData(outputA.GetBuffer().AsSpan(0, checked((int)inputBytes))));
            outputA.Position = 0;
            using (var reader = PdfDocument.Open(outputA, new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, cancellationToken))
            {
                pageCount = reader.PageCount;
                info = reader.GetPageInfo(0, cancellationToken);
            }
            Probe("after-inspect-a");
            var box = info.MediaBox;
            if (pageCount != 1 || info.PageIndex != 0 || box != new PdfPageBox(0, 0, 612, 792))
                throw new InvalidOperationException("Fixed workflow fidelity check failed.");
            using (var builderB = PdfDocumentBuilder.Create())
            {
                builderB.AddPage(new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom));
                builderB.Save(outputB, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, cancellationToken);
            }
            Probe("after-save-b");
            outputBytes = outputB.Length;
            outputSha256 = Convert.ToHexString(SHA256.HashData(outputB.GetBuffer().AsSpan(0, checked((int)outputBytes))));
        }
        Probe("after-cleanup");
        var geometry = info.MediaBox;
        return new
        {
            schemaVersion = 1, recordKind = "heap-letter", instrumented = true,
            processId = Environment.ProcessId, capturedUtc, runtimeVersion = Environment.Version.ToString(),
            gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            pageCount, pageIndex = info.PageIndex,
            mediaBox = new { left = geometry.Left, bottom = geometry.Bottom, right = geometry.Right, top = geometry.Top },
            inputBytes, outputBytes, inputSha256, outputSha256,
            maxInputBytes = 4096, maxOutputBytes = 4096, leaveOpen = true, scratchBytes = 0,
            method = "GC.GetTotalMemory(false)", allMeasurementsCompleted = samples.All(s => s.status == "measured"),
            heapSamples = samples
        };
    }
}
