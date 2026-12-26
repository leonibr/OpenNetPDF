using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using OpenNetPdf;

internal static class VectorCollector
{
    private const int Capacity = 262144;
    private sealed record OperationTiming(string name, long elapsedTicks);
    private sealed record HeapSample(string stage, string status, long? bytes, string? reason,
        long timestampTicks, long probeTicks, int[] gcCounts);

    internal static object CollectTiming(string profile, string phase, int index, CancellationToken token, bool heap = false,
        PdfContentCompression compression = PdfContentCompression.None, Action<MemoryStream, string>? validate = null)
    {
        if (profile is not ("simple" or "dense")) throw new ArgumentOutOfRangeException(nameof(profile));
        const int requestedPages = 1;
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
        var expectedInfo = MultipageCollector.FixedInfo();
        var buildOptions = new PdfBuildOptions();
        var saveOptions = new PdfSaveOptions { MaxOutputBytes = Capacity, LeaveOpen = true, ContentCompression = compression };
        var openOptions = new PdfOpenOptions { MaxInputBytes = Capacity, LeaveOpen = true };
        var letter = new PdfPageSize(100, 100);
        var expectedBox = new PdfPageBox(0, 0, 100, 100);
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
                { token.ThrowIfCancellationRequested(); Draw(builderA.AddPage(letter), profile, token); }
                timings.Add(new("generate-a", Stopwatch.GetTimestamp() - started));
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                var report = builderA.Save(sourceA, saveOptions, token);
                timings.Add(new("save-a", Stopwatch.GetTimestamp() - started));
                if (report.PageCount != requestedPages || report.CleanupFailed) throw new InvalidDataException();
            }
            Probe("after-save-a");
            if (validate is null) ValidatePayload(sourceA, profile); else validate(sourceA, profile);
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
                    Draw(builderB.AddPage(new PdfPageSize(box.Right - box.Left, box.Top - box.Bottom)), profile, token);
                }
                timings.Add(new("generate-b", Stopwatch.GetTimestamp() - started));
                token.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
                var report = builderB.Save(outputB, saveOptions, token);
                timings.Add(new("save-b", Stopwatch.GetTimestamp() - started));
                if (report.PageCount != requestedPages || report.CleanupFailed) throw new InvalidDataException();
            }
            Probe("after-save-b");
            if (validate is null) ValidatePayload(outputB, profile); else validate(outputB, profile);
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
            schemaVersion = 1, recordKind = heap ? "vector-heap" : "vector-timing", instrumented = true,
            profile, declaredCommandCount = Commands(profile), declaredOperatorCount = Commands(profile),
            fixtureContentBytes = ContentBytes(profile), fixtureContentSha256 = ContentHash(profile),
            regeneration = "Fixed declared recipe after detached metadata inspection; not parsed-content reconstruction",
            phase, sampleIndex = index, processId = Environment.ProcessId, capturedUtc,
            runtimeVersion = Environment.Version.ToString(), gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency,
            pageCount = count, validatedPages, mediaBox = Box(detachedPages[0].MediaBox),
            documentInfo = new { title = info!.Title, author = info.Author, subject = info.Subject, keywords = info.Keywords, creator = info.Creator, producer = info.Producer },
            inputBytes, outputBytes, inputSha256, outputSha256,
            maxInputBytes = Capacity, maxOutputBytes = Capacity, bufferCapacity = Capacity, leaveOpen = true, scratchBytes = 0,
            finiteOptions = new
            {
                buildOptions.MaxPages, buildOptions.MaxIndirectObjects, buildOptions.MaxAccountedStorageBytes,
                buildOptions.MaxWorkPerOperation, buildOptions.MaxLifetimeWork, buildOptions.MaxDocumentInfoBytes,
                buildOptions.MaxContentCommandsPerPage, openOptions.MaxContentOperatorsPerPage, buildOptions.MaxGraphicsStateDepth,
                buildOptions.MaxContentBytesPerStream, buildOptions.MaxLifetimeContentBytes,
                deadlineSeconds = buildOptions.Deadline.TotalSeconds,
                openOptions.MaxDirectNesting, openOptions.MaxReferenceTraversalDepth, openOptions.MaxTokenBytes, openOptions.MaxCollectionEntries
            },
            callerRetention = new { simultaneousStreamCapacityBytes = 524288, detachedPageArrayCapacity = detachedPages.Length, referencePayloadBytes = 8L * detachedPages.Length,
                qualification = "Pinned x64 reference payload; array header, detached values/metadata and runtime retention are additional. GC liveness/physical release not guaranteed." },
            operationTimings = heap ? null : timings,
            wholeWorkflow = heap ? null : (object)new { scope = "instrumented-vector-roundtrip", elapsedTicks = wholeElapsed, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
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
    internal static int Commands(string profile) => profile == "simple" ? 6 : 10000;
    internal static int ContentBytes(string profile) => profile == "simple" ? 36 : 59997;
    internal static string ContentHash(string profile) => profile == "simple"
        ? "A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF"
        : "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD";

    internal static void Draw(PdfPageBuilder page, string profile, CancellationToken token)
    {
        for (var i = 0; i < (profile == "simple" ? 1 : 1666); i++)
        {
            token.ThrowIfCancellationRequested();
            page.MoveTo(10, 10, token); page.LineTo(30, 10, token);
            page.LineTo(30, 30, token); page.LineTo(10, 30, token);
            page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        }
        if (profile == "dense")
        {
            page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 0, 0, token);
            page.RestoreGraphicsState(token); page.EndPath(token);
        }
    }

    internal static void ValidatePayload(MemoryStream output, string profile)
    {
        ValidatePayload(output.GetBuffer().AsSpan(0, checked((int)output.Length)), profile);
    }

    internal static void ValidatePayload(ReadOnlySpan<byte> pdf, string profile)
    {
        var marker = pdf.IndexOf("\nstream\n"u8);
        var length = ContentBytes(profile);
        if (marker < 0 || marker + 8 > pdf.Length - length) throw new InvalidDataException();
        var payload = pdf.Slice(marker + 8, length);
        if (Convert.ToHexString(SHA256.HashData(payload)) != ContentHash(profile) ||
            !pdf[(marker + 8 + length)..].StartsWith("\nendstream"u8)) throw new InvalidDataException();
    }
    private static object Box(PdfPageBox box) => new { left = box.Left, bottom = box.Bottom, right = box.Right, top = box.Top };
}
