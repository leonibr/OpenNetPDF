using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using PdfLibrary;

internal static class MultipageCollector
{
    private const int Capacity = 262144;
    private sealed record OperationTiming(string name, long elapsedTicks);
    private sealed record HeapSample(string stage, string status, long? bytes, string? reason,
        long timestampTicks, long probeTicks, int[] gcCounts);

    internal static object CollectTiming(int requestedPages, string phase, int index, CancellationToken token, bool heap = false)
    {
        if (requestedPages is not (1 or 10 or 1000)) throw new ArgumentOutOfRangeException(nameof(requestedPages));
        var capturedUtc = DateTimeOffset.UtcNow;
        using var process = Process.GetCurrentProcess();
        var gcBefore = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var cpuBefore = process.TotalProcessorTime.Ticks;
        var allocationBefore = GC.GetTotalAllocatedBytes(precise: true);
        var wholeStarted = Stopwatch.GetTimestamp();
        var heapSamples = heap ? new List<HeapSample>(5) : null;
        void Probe(string stage)
        {
            if (!heap) return;
            token.ThrowIfCancellationRequested();
            var before = Stopwatch.GetTimestamp();
            long? bytes = null;
            string? reason = null;
            try { bytes = GC.GetTotalMemory(forceFullCollection: false); }
            catch (Exception) { reason = "ManagedEstimateUnavailable"; }
            var after = Stopwatch.GetTimestamp();
            heapSamples!.Add(new(stage, bytes.HasValue ? "measured" : "unavailable", bytes, reason,
                before - wholeStarted, after - before,
                [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)]));
        }
        var timings = new List<OperationTiming>(6);
        var detachedPages = new PdfPageInfo[requestedPages];
        var expectedInfo = FixedInfo();
        var buildOptions = new PdfBuildOptions();
        var saveOptions = new PdfSaveOptions { MaxOutputBytes = Capacity, LeaveOpen = true };
        var openOptions = new PdfOpenOptions { MaxInputBytes = Capacity, LeaveOpen = true };
        var letter = new PdfPageSize(612, 792);
        var expectedBox = new PdfPageBox(0, 0, 612, 792);
        int count;
        PdfDocumentInfo? info;
        long inputBytes;
        long outputBytes;
        string inputSha256;
        string outputSha256;
        var validatedPages = 0;
        Probe("before-builder");
        using (var sourceA = new MemoryStream(Capacity))
        using (var outputB = new MemoryStream(Capacity))
        {
            token.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            using (var builderA = PdfDocumentBuilder.Create(buildOptions))
            {
                builderA.SetDocumentInfo(expectedInfo, token);
                for (var i = 0; i < requestedPages; i++)
                { token.ThrowIfCancellationRequested(); builderA.AddPage(letter); }
                timings.Add(new("generate-a", Stopwatch.GetTimestamp() - started));
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                var report = builderA.Save(sourceA, saveOptions, token);
                timings.Add(new("save-a", Stopwatch.GetTimestamp() - started));
                if (report.PageCount != requestedPages || report.CleanupFailed) throw new InvalidDataException();
            }
            Probe("after-save-a");
            inputBytes = sourceA.Length;
            inputSha256 = Hash(sourceA);
            sourceA.Position = 0;
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            using (var reader = PdfDocument.Open(sourceA, openOptions, token))
            {
                timings.Add(new("open-a", Stopwatch.GetTimestamp() - started));
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                count = reader.PageCount;
                for (var i = 0; i < requestedPages; i++)
                { token.ThrowIfCancellationRequested(); detachedPages[i] = reader.GetPageInfo(i, token); }
                info = reader.GetDocumentInfo(token);
                timings.Add(new("inspect-a", Stopwatch.GetTimestamp() - started));
            }
            Probe("after-inspect-a");
            if (count != requestedPages || info != expectedInfo) throw new InvalidDataException();
            for (var i = 0; i < requestedPages; i++)
            {
                token.ThrowIfCancellationRequested();
                if (detachedPages[i].PageIndex != i || detachedPages[i].MediaBox != expectedBox)
                    throw new InvalidDataException();
                validatedPages++;
            }
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            using (var builderB = PdfDocumentBuilder.Create(buildOptions))
            {
                builderB.SetDocumentInfo(info, token);
                for (var i = 0; i < requestedPages; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var box = detachedPages[i].MediaBox;
                    builderB.AddPage(new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom));
                }
                timings.Add(new("generate-b", Stopwatch.GetTimestamp() - started));
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                var report = builderB.Save(outputB, saveOptions, token);
                timings.Add(new("save-b", Stopwatch.GetTimestamp() - started));
                if (report.PageCount != requestedPages || report.CleanupFailed) throw new InvalidDataException();
            }
            Probe("after-save-b");
            outputBytes = outputB.Length;
            outputSha256 = Hash(outputB);
            if (inputBytes != outputBytes || inputSha256 != outputSha256 || sourceA.GetBuffer().Length != Capacity || outputB.GetBuffer().Length != Capacity)
                throw new InvalidDataException();
        }
        Probe("after-cleanup");
        var wholeElapsed = Stopwatch.GetTimestamp() - wholeStarted;
        var cpuTicks = process.TotalProcessorTime.Ticks - cpuBefore;
        var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocationBefore;
        var gcCounts = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] };
        return new
        {
            schemaVersion = 1, recordKind = heap ? "multipage-heap" : "multipage-timing", instrumented = true,
            requestedPages, phase, sampleIndex = index, processId = Environment.ProcessId, capturedUtc,
            runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            pageCount = count, validatedPages, firstBox = Box(detachedPages[0].MediaBox), lastBox = Box(detachedPages[^1].MediaBox),
            documentInfo = new { title = info!.Title, author = info.Author, subject = info.Subject, keywords = info.Keywords, creator = info.Creator, producer = info.Producer },
            inputBytes, outputBytes, inputSha256, outputSha256,
            maxInputBytes = Capacity, maxOutputBytes = Capacity, bufferCapacity = Capacity, leaveOpen = true, scratchBytes = 0,
            finiteOptions = new
            {
                buildOptions.MaxPages, buildOptions.MaxIndirectObjects, buildOptions.MaxAccountedStorageBytes,
                buildOptions.MaxWorkPerOperation, buildOptions.MaxLifetimeWork, buildOptions.MaxDocumentInfoBytes,
                deadlineSeconds = buildOptions.Deadline.TotalSeconds,
                openOptions.MaxDirectNesting, openOptions.MaxReferenceTraversalDepth, openOptions.MaxTokenBytes, openOptions.MaxCollectionEntries
            },
            callerRetention = new { simultaneousStreamCapacityBytes = 524288, detachedPageArrayCapacity = detachedPages.Length, referencePayloadBytes = 8L * detachedPages.Length,
                qualification = "Pinned x64 reference payload; array header, detached values/metadata and runtime retention are additional. GC liveness/physical release not guaranteed." },
            operationTimings = heap ? null : timings,
            wholeWorkflow = heap ? null : (object)new { scope = "instrumented-multipage-roundtrip", elapsedTicks = wholeElapsed, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
            method = heap ? "GC.GetTotalMemory(false)" : null,
            heapSamples,
            allMeasurementsCompleted = heap ? heapSamples!.All(s => s.status == "measured") : (bool?)null,
            heapQualification = heap ? "Process-wide managed estimate at five instrumented stages; not a peak or a library-only allocation. No forced collection; GC liveness and physical release are not guaranteed." : null,
            perPhaseCounters = new { cpu = "unmeasured", allocatedBytes = "unmeasured", gc = "unmeasured" },
            counterPlacement = "Before GC/CPU/precise allocations/whole Stopwatch; after owner/stream disposal whole Stopwatch/CPU/allocations/GC. Six windows include application loops and token checks. Options/arrays/hashes/resets/validation/disposal outside windows inside whole. No overhead subtraction; serialization outside whole.",
            isolation = "not-configured"
        };
    }

    private static string Hash(MemoryStream stream) => Convert.ToHexString(SHA256.HashData(stream.GetBuffer().AsSpan(0, checked((int)stream.Length))));
    internal static PdfDocumentInfo FixedInfo() => new()
    {
        Title = "I04 multipage Ω 😀", Author = "Example author", Subject = "Fixed blank-page workflow",
        Keywords = "blank,multipage", Creator = "Measurement fixture", Producer = "Explicit sample value"
    };
    private static object Box(PdfPageBox box) => new { left = box.Left, bottom = box.Bottom, right = box.Right, top = box.Top };
}
