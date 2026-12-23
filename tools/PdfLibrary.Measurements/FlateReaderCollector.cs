using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using PdfLibrary;

// Fixed input is loaded once per child, outside every measured operation.
internal static class FlateReaderCollector
{
    private sealed record HeapSample(string stage, string status, long? bytes, string? reason,
        long timestampTicks, long probeTicks, int[] gcCounts);
    internal static byte[] Load(string workload)
    {
        var (name, length, hash) = workload switch
        {
            "tiff-dense" => ("measurement-tiff-dense.pdf", 790, "231EEBA502B7C21D61AC97104C9ED1B76837AA850DBEC2010210C96742F25084"),
            "png-mixed-dense" => ("measurement-png-mixed-dense.pdf", 1115, "72545AD632CC88DDE10797CAAE9CE713DA1A05B79AEBA22003560AD71AD23178"),
            "incompressible-read" => ("measurement-incompressible-read.pdf", 50434, "BD3484F8FA454B37AB241D9E55C1AA4DD87D55CD02AC847A761D77BEA5F22AF4"),
            "expansion-read" or "expansion-limit" => ("measurement-expansion-read.pdf", 565, "0386D857EFEDB898DA21A687CAD156EB082FB5E8E6F668F7F5942C18E0BD7FAE"),
            _ => throw new ArgumentOutOfRangeException(nameof(workload))
        };
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        var path = Path.Combine(root.FullName, "tests", "fixtures", "I06", name);
        for (var entry = new FileInfo(path) as FileSystemInfo; entry is not null;
             entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent)
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != length) throw new InvalidDataException();
        var bytes = new byte[length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != hash)
            throw new InvalidDataException();
        return bytes;
    }

    internal static object Collect(string workload, byte[] input, string phase, int index, CancellationToken token, bool heap = false,
        bool? expectedRefusalOverride = null, long? contentLimit = null, string? expectedTitle = null,
        PdfPageBox? expectedBox = null)
    {
        var predicted = workload is "tiff-dense" or "png-mixed-dense";
        var expectedRefusal = expectedRefusalOverride ?? (workload == "expansion-limit");
        using var process = Process.GetCurrentProcess();
        var capturedUtc = DateTimeOffset.UtcNow;
        var gcBefore = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var cpuBefore = process.TotalProcessorTime.Ticks;
        var allocationBefore = GC.GetTotalAllocatedBytes(precise: true);
        var wholeStarted = Stopwatch.GetTimestamp();
        var heapSamples = heap ? new List<HeapSample>(5) : null;
        void Probe(string stage, string? unavailable = null)
        {
            if (!heap) return;
            token.ThrowIfCancellationRequested();
            var before = Stopwatch.GetTimestamp();
            long? bytes = null;
            var reason = unavailable;
            if (reason is null)
            {
                try { bytes = GC.GetTotalMemory(forceFullCollection: false); }
                catch (Exception) { reason = "ManagedEstimateUnavailable"; }
            }
            var after = Stopwatch.GetTimestamp();
            heapSamples!.Add(new(stage, bytes.HasValue ? "measured" : "unavailable", bytes, reason,
                before - wholeStarted, after - before, [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)]));
        }
        var timings = new List<object>(4);
        var options = new PdfOpenOptions { MaxInputBytes = 262144, LeaveOpen = true,
            MaxContentBytesPerStream = contentLimit ?? (expectedRefusal ? 32 : 64 * 1024 * 1024) };
        MemoryStream? source = null;
        PdfDocument? reader = null;
        PdfPageInfo? page = null;
        PdfDocumentInfo? info = null;
        int? count = null;
        PdfException? refusal = null;
        Probe("before-wrap");
        try
        {
            token.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            source = new MemoryStream(input, writable: false);
            timings.Add(new { name = "input-wrap", elapsedTicks = Stopwatch.GetTimestamp() - started });
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            try { reader = PdfDocument.Open(source, options, token); }
            catch (PdfException failure) when (expectedRefusal && failure.Code == "ResourceLimitExceeded" &&
                failure.FeatureId == "PDF-080" && failure.Operation == "Open" && failure.LimitName == "MaxContentBytesPerStream")
            { refusal = failure; }
            finally { timings.Add(new { name = "open", elapsedTicks = Stopwatch.GetTimestamp() - started }); }
            if (expectedRefusal && refusal is null) throw new InvalidDataException();
            Probe("after-open", refusal is null ? null : "OpenRefused");
            if (reader is not null)
            {
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            count = reader.PageCount;
            page = reader.GetPageInfo(0, token);
            info = reader.GetDocumentInfo(token);
            if (expectedBox is not null && (count != 1 || page.PageIndex != 0 || page.MediaBox != expectedBox))
                throw new InvalidDataException();
            if (expectedTitle is not null && (info?.Title != expectedTitle || info.Author is not null ||
                info.Subject is not null || info.Keywords is not null || info.Creator is not null || info.Producer is not null))
                throw new InvalidDataException();
            timings.Add(new { name = "inspect", elapsedTicks = Stopwatch.GetTimestamp() - started });
            }
            Probe("after-inspect", refusal is null ? null : "OpenRefused");
            token.ThrowIfCancellationRequested();
            started = Stopwatch.GetTimestamp();
            reader?.Dispose(); reader = null;
            Probe("after-owner-dispose", refusal is null ? null : "OwnerNotCreated");
            source.Dispose(); source = null;
            timings.Add(new { name = "cleanup", elapsedTicks = Stopwatch.GetTimestamp() - started });
        }
        finally { try { reader?.Dispose(); } finally { source?.Dispose(); } }
        Probe("after-cleanup");
        GC.KeepAlive(input);
        GC.KeepAlive(page);
        GC.KeepAlive(info);
        if (refusal is null && (count != 1 || page!.PageIndex != 0 || page.MediaBox != (expectedBox ?? new PdfPageBox(0, 0, 100, 100))))
            throw new InvalidDataException();
        var elapsedTicks = Stopwatch.GetTimestamp() - wholeStarted;
        var cpuTicks = process.TotalProcessorTime.Ticks - cpuBefore;
        var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocationBefore;
        var gcCounts = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] };
        return new
        {
            schemaVersion = 2, recordKind = heap ? (expectedRefusal ? "flate-reader-refusal-heap" : "flate-reader-heap") : (expectedRefusal ? "flate-reader-refusal" : "flate-reader-timing"), workload, instrumented = true,
            outcome = expectedRefusal ? "expected-refusal" : "success",
            failure = refusal is null ? null : new { code = refusal.Code, featureId = refusal.FeatureId, operation = refusal.Operation, limitName = refusal.LimitName },
            absentPhases = refusal is null ? null : new { inspect = "OpenRefused" },
            phase, sampleIndex = index, processId = Environment.ProcessId, capturedUtc,
            runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            pageCount = count, mediaBox = page is null ? null : new { left = page.MediaBox.Left, bottom = page.MediaBox.Bottom, right = page.MediaBox.Right, top = page.MediaBox.Top },
            documentInfo = info, inputBytes = input.Length, inputSha256 = Convert.ToHexString(SHA256.HashData(input)),
            fixtureContentBytes = predicted ? 59997 : 60038,
            fixtureContentSha256 = predicted ? VectorCollector.ContentHash("dense") : workload == "incompressible-read" ? "AA3C84831E3970EA4504B486BF17B2A708916B4C7740BFE1D5090AD376C50B49" : "25F2DC55770D3A7D293819AD715FB17AC3FF93E71C1120E541E0281B73B7A90F",
            contentAccounting = new { C = workload == "tiff-dense" ? 263 : workload == "png-mixed-dense" ? 587 : workload == "incompressible-read" ? 49976 : 111,
                U = predicted ? (int?)null : 60038, P = predicted ? (workload == "tiff-dense" ? 59997 : 79996) : (int?)null,
                R = predicted ? 59997 : (int?)null, rows = predicted ? 19999 : (int?)null,
                actualAcceptedBytes = (long?)null, exactPrivateWork = (long?)null,
                scope = "Fixed independently authored fixture metadata; not exposed private parser counters. Decoded preflight required before capture." },
            callerRetention = new { borrowedPinnedArray = true, arrayBytes = input.Length,
                qualification = "One child-local fixed array loaded before operation counters; wrapper does not copy. Runtime headers and detached metadata are additional." },
            maxInputBytes = options.MaxInputBytes, leaveOpen = options.LeaveOpen,
            finiteOptions = new { options.MaxAccountedStorageBytes, options.MaxWorkPerOperation, options.MaxLifetimeWork,
                options.MaxContentBytesPerStream, options.MaxLifetimeContentBytes, options.MaxPredictorRowBytes,
                options.MaxPages, options.MaxIndirectObjects, options.MaxDirectNesting, options.MaxReferenceTraversalDepth,
                options.MaxTokenBytes, options.MaxCollectionEntries, options.MaxDocumentInfoBytes,
                options.MaxContentOperatorsPerPage, options.MaxGraphicsStateDepth,
                deadlineSeconds = options.Deadline.TotalSeconds },
            operationTimings = heap ? null : timings,
            wholeWorkflow = heap ? null : (object)new { scope = "instrumented-reader-only", elapsedTicks, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
            method = heap ? "GC.GetTotalMemory(false)" : null, heapSamples,
            allMeasurementsCompleted = heap ? heapSamples!.All(x => x.status == "measured") : (bool?)null,
            heapQualification = heap ? "Process-wide managed estimate, not a peak or library-only allocation. No forced GC; caller array and detached metadata kept alive through final probe with GC.KeepAlive. This does not guarantee physical release of disposed owners. Refused unreached owner stages explicitly unavailable." : null,
            perPhaseCounters = new { cpu = "unmeasured", allocatedBytes = "unmeasured", gc = "unmeasured" },
            reportingTool = new { assemblyFile = MeasurementSummary.ReportingAssembly(), sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" },
            counterPlacement = "Only actually reached windows; options, detached validation and finally cleanup inside whole. Fixed fixture loading and reporting projection outside whole; no overhead subtraction. Refusal input U is declared fixture size, not actual accepted decoded bytes.",
            isolation = "not-configured"
        };
    }
}
