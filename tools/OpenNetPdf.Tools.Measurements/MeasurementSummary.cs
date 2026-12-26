using System.Diagnostics;
using System.Text;
using System.Text.Json;
using static SummaryBundle;

internal static class MeasurementSummary
{
    private static readonly string[] Stages = ["before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup"];
    internal static int Run(string directory)
    {
        var bundle = new SummaryBundle(directory);
        var latency = bundle.Input.GetProperty("latency");
        var manifest = bundle.Json(Text(latency, "manifestPath"), "latency-manifest");
        Require(Text(manifest, "status") == "complete" && manifest.GetProperty("schemaVersion").GetInt32() == 1 && manifest.GetProperty("completedChildren").GetInt32() == 10 && manifest.GetProperty("operationRecords").GetInt32() == 180 && manifest.GetProperty("warmObservations").GetInt32() == 150);
        var environment = manifest.GetProperty("environment");
        Require(environment.GetProperty("cpuTickNanoseconds").GetInt32() == 100);
        EnvironmentMapping(bundle, latency);
        var source = bundle.ValidateSources(latency, environment.GetProperty("sourceIdentities"), false);
        var declaredChildren = manifest.GetProperty("children").EnumerateArray().ToArray();
        var mappings = latency.GetProperty("children").EnumerateArray().ToArray(); Require(mappings.Length == 10 && declaredChildren.Length == 10);
        var operations = new List<JsonElement>(180); var observers = new List<object>(10); var statuses = new List<JsonElement>(10); 
        for (var index = 0; index < 10; index++)
        {
            var map = mappings[index]; Require(map.GetProperty("childIndex").GetInt32() == index);
            var status = bundle.Json(Text(map, "statusPath"), "latency-status");
            Require(status.GetRawText() == declaredChildren[index].GetRawText());
            var mode = index < 5 ? "--single-letter" : "--warm-letter";
            var pid = status.GetProperty("processId").GetInt32(); Require(pid > 0);
            Require(status.GetProperty("childIndex").GetInt32() == index && Text(status, "mode") == mode && Text(status, "status") == "complete" && status.GetProperty("exitCode").GetInt32() == 0 && status.GetProperty("cleanupComplete").GetBoolean());
            var lines = bundle.Lines(Text(map, "stdoutPath"), "latency-stdout");
            ProcessExperiment.ValidateRecords(lines, mode, pid);
            Require(status.GetProperty("operationRecords").GetInt32() == lines.Length);
            foreach (var line in lines)
            {
                var row = Parse(Encoding.UTF8.GetBytes(line));
                Require(Text(row, "runtimeVersion") == Text(environment, "runtimeVersion") && row.GetProperty("gcServer").GetBoolean() == environment.GetProperty("gcServer").GetBoolean() && row.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
                operations.Add(row);
            }
            var stderr = bundle.Lines(Text(map, "stderrPath"), "latency-stderr"); Require(stderr.Length == 1);
            var ready = Parse(Encoding.UTF8.GetBytes(stderr[0])); Require(ready.EnumerateObject().Count() == 3 && ready.GetProperty("schemaVersion").GetInt32() == 1 && Text(ready, "recordKind") == "ready" && ready.GetProperty("processId").GetInt32() == pid);
            var memory = bundle.Lines(Text(map, "observerPath"), "latency-observer").Select(l => Parse(Encoding.UTF8.GetBytes(l))).ToArray();
            Require(memory.Length is > 0 and <= 10000 && memory.Length == status.GetProperty("observerRecords").GetInt32());
            long previous = 0; var peaks = new Dictionary<string, long?> { ["workingSet"] = null, ["privateBytes"] = null, ["peakWorkingSet"] = null };
            foreach (var sample in memory)
            {
                var timestamp = sample.GetProperty("timestampTicks").GetInt64(); Require(timestamp >= previous && sample.GetProperty("intervalTicks").GetInt64() == timestamp - previous && sample.GetProperty("requestedIntervalMilliseconds").GetInt32() == 10); previous = timestamp;
                foreach (var name in peaks.Keys.ToArray())
                {
                    var value = sample.GetProperty(name); var state = Text(value, "status");
                    if (state == "measured") { var bytes = value.GetProperty("bytes").GetInt64(); Require(bytes >= 0 && value.GetProperty("reason").ValueKind == JsonValueKind.Null); peaks[name] = Math.Max(peaks[name] ?? 0, bytes); }
                    else Require(state == "unavailable" && value.GetProperty("bytes").ValueKind == JsonValueKind.Null && !string.IsNullOrWhiteSpace(Text(value, "reason")));
                }
            }
            foreach (var (key, name) in new[] { ("workingSet", "sampledWorkingSetMaxBytes"), ("privateBytes", "sampledPrivateBytesMaxBytes"), ("peakWorkingSet", "osReportedPeakWorkingSetBytes") })
                Require(status.GetProperty(name).ValueKind == JsonValueKind.Null ? peaks[key] is null : peaks[key] == status.GetProperty(name).GetInt64());
            foreach (var name in new[] { "startupTicks", "firstRecordArrivalTicks", "launchCallTicks" }) Require(status.GetProperty(name).ValueKind == JsonValueKind.Null || status.GetProperty(name).GetInt64() >= 0);
            Require(status.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
            statuses.Add(status); observers.Add(new { processId = pid, samples = memory.Length, sampledWorkingSetMaxBytes = peaks["workingSet"], sampledPrivateBytesMaxBytes = peaks["privateBytes"], osReportedPeakWorkingSetBytes = peaks["peakWorkingSet"], samplesAndUnavailableReasons = memory });
        }
        var cold = operations.Where(r => Text(r, "phase") == "single").ToArray(); var warm = operations.Where(r => Text(r, "phase") == "warm").ToArray(); var warmup = operations.Where(r => Text(r, "phase") == "warmup").ToArray();
        Require(cold.Length == 5 && warm.Length == 150 && warmup.Length == 25);
        object heap = new { status = "unmeasured", reason = "SeparateInstrumentedDatasetNotIncluded" };
        if (bundle.Input.TryGetProperty("heap", out var heapGroup) && heapGroup.ValueKind != JsonValueKind.Null) heap = Heap(bundle, heapGroup);
        bundle.RequireAllMapped();
        var summary = new
        {
            schemaVersion = 1, recordKind = "experiment-summary", provenanceKind = bundle.Provenance, summaryInputSha256 = bundle.InputHash,
            inputFiles = bundle.FileIdentities, latencySourceGroup = source, runtimeGroup = new { runtimeVersion = Text(environment, "runtimeVersion"), gcServer = environment.GetProperty("gcServer").GetBoolean(), stopwatchFrequency = environment.GetProperty("stopwatchFrequency").GetInt64() },
            reportingTool = new { runtimeVersion = Environment.Version.ToString(), assemblyFile = ReportingAssembly(), sourceIdentities = ReportingSources(), sourceProof = "embedded-build-inputs" },
            methods = new { median = "middle sorted value; arithmetic mean of two middle values for even n", p95 = "nearest rank ceil(0.95*n), one-based", elapsedConversion = "elapsedSeconds = elapsedTicks / stopwatchFrequency", cpuConversion = "cpuSeconds = cpuTicks / 10000000", elapsedUnit = "Stopwatch ticks", cpuUnit = "100ns ticks", allocationUnit = "bytes", gcUnit = "collection delta" },
            groups = new { cold = Counters(cold), warm = Counters(warm), warmup = Counters(warmup), warmupExcludedFromSteadyState = true, warmProcesses = warm.Chunk(30).Select((rows, instance) => new { childIndex = instance + 5, processId = rows[0].GetProperty("processId").GetInt32(), counters = Counters(rows) }).ToArray() },
            parent = new { stopwatchFrequency = environment.GetProperty("stopwatchFrequency").GetInt64(), startupTicks = NullableStats(statuses, "startupTicks"), firstRecordArrivalTicks = NullableStats(statuses, "firstRecordArrivalTicks"), launchCallTicks = NullableStats(statuses, "launchCallTicks"), capturedCost = manifest.GetProperty("parentCost") },
            observers, heap, exclusions = Array.Empty<string>(),
            limitations = new[] { "Synthetic provenance is not a measured performance baseline.", "No exclusions, outlier filtering or best-run selection.", "Startup includes host/runtime/transit/scheduling; no subtraction from child durations.", "Sampled process memory and OS working-set peaks are separate; neither is managed heap or library-only cost.", "Heap probes estimate global allocated managed bytes excluding fragmentation; sampled maximum is not true peak.", "Trusted directory checks do not certify a hostile filesystem race boundary.", "Receipt hashes establish retained-byte integrity, not independent authenticity or architect approval.", "Instrumentation/runtime storage and busy-host quality require separate interpretation; no G02 targets approved." }
        };
        bundle.WriteSummary(summary);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 1, recordKind = "summary-status", status = "complete", operationRecords = 180, warmObservations = 150 }));
        return 0;
    }
    private static void EnvironmentMapping(SummaryBundle bundle, JsonElement group)
    {
        var path = group.GetProperty("environmentPath");
        if (path.ValueKind == JsonValueKind.Null) Require(!string.IsNullOrWhiteSpace(Text(group, "environmentReason")));
        else bundle.Json(path.GetString()!, "environment");
    }
    private static object Heap(SummaryBundle bundle, JsonElement group)
    {
        var collection = bundle.Json(Text(group, "manifestPath"), "heap-collection"); EnvironmentMapping(bundle, group);
        Require(Text(collection, "status") == "complete" && collection.GetProperty("children").GetInt32() == 5 && collection.GetProperty("stageSamples").GetInt32() == 25 && collection.GetProperty("allCleanupComplete").GetBoolean());
        var source = bundle.ValidateSources(group, null, true);
        var mappings = group.GetProperty("children").EnumerateArray().ToArray(); Require(mappings.Length == 5);
        var pids = collection.GetProperty("processIds").EnumerateArray().Select(v => v.GetInt32()).ToArray(); Require(pids.Length == 5 && pids.All(p => p > 0));
        var samples = new List<JsonElement>(25); var maxima = new List<long>(5); var records = new List<JsonElement>(5); string? runtime = null; bool? server = null; long? frequency = null;
        for (var index = 0; index < 5; index++)
        {
            var map = mappings[index]; Require(map.GetProperty("childIndex").GetInt32() == index);
            var process = bundle.Json(Text(map, "processPath"), "heap-process");
            Require(process.GetProperty("childIndex").GetInt32() == index && process.GetProperty("processId").GetInt32() == pids[index] && process.GetProperty("exitCode").GetInt32() == 0 && Text(process, "status") == "complete" && process.GetProperty("cleanupComplete").GetBoolean() && process.GetProperty("instrumented").GetBoolean() && !process.GetProperty("forcedCollection").GetBoolean());
            Require(bundle.Bytes(Text(map, "stderrPath"), "heap-stderr").Length == 0);
            var lines = bundle.Lines(Text(map, "stdoutPath"), "heap-stdout"); Require(lines.Length == 1);
            var row = Parse(Encoding.UTF8.GetBytes(lines[0])); Fidelity(row);
            Require(row.GetProperty("processId").GetInt32() == pids[index] && Text(row, "recordKind") == "heap-letter" && row.GetProperty("instrumented").GetBoolean() && Text(row, "method") == "GC.GetTotalMemory(false)" && row.GetProperty("allMeasurementsCompleted").GetBoolean());
            runtime ??= Text(row, "runtimeVersion"); server ??= row.GetProperty("gcServer").GetBoolean(); frequency ??= row.GetProperty("stopwatchFrequency").GetInt64();
            Require(Text(row, "runtimeVersion") == runtime && row.GetProperty("gcServer").GetBoolean() == server && row.GetProperty("stopwatchFrequency").GetInt64() == frequency && frequency > 0);
            var stages = row.GetProperty("heapSamples").EnumerateArray().ToArray(); Require(stages.Length == 5); long previous = 0;
            for (var stage = 0; stage < 5; stage++)
            {
                var value = stages[stage]; Require(Text(value, "stage") == Stages[stage] && Text(value, "status") == "measured" && value.GetProperty("bytes").GetInt64() >= 0 && value.GetProperty("reason").ValueKind == JsonValueKind.Null && value.GetProperty("probeTicks").GetInt64() >= 0);
                var timestamp = value.GetProperty("timestampTicks").GetInt64(); Require(timestamp >= previous); previous = timestamp;
                var counts = value.GetProperty("gcCounts").EnumerateArray().ToArray(); Require(counts.Length == 3 && counts.All(c => c.GetInt32() >= 0)); samples.Add(value);
            }
            maxima.Add(stages.Max(s => s.GetProperty("bytes").GetInt64())); records.Add(row);
        }
        return new { status = "measured", instrumented = true, method = "GC.GetTotalMemory(false)", sourceGroup = source, runtimeGroup = new { runtimeVersion = runtime, gcServer = server, stopwatchFrequency = frequency }, stages = Stages.Select(stage => new { stage, bytes = Stats(samples.Where(s => Text(s, "stage") == stage).Select(s => s.GetProperty("bytes").GetInt64()).ToArray()) }).ToArray(), sampleMaxBytes = Stats(maxima.ToArray()), rawRecords = records };
    }
    private static void Fidelity(JsonElement row)
    {
        Require(row.GetProperty("schemaVersion").GetInt32() == 1 && row.GetProperty("pageCount").GetInt32() == 1 && row.GetProperty("pageIndex").GetInt32() == 0);
        var box = row.GetProperty("mediaBox"); Require(box.GetProperty("left").GetDouble() == 0 && box.GetProperty("bottom").GetDouble() == 0 && box.GetProperty("right").GetDouble() == 612 && box.GetProperty("top").GetDouble() == 792);
        Require(row.GetProperty("maxInputBytes").GetInt64() == 4096 && row.GetProperty("maxOutputBytes").GetInt64() == 4096 && row.GetProperty("leaveOpen").GetBoolean() && row.GetProperty("scratchBytes").GetInt64() == 0 && row.GetProperty("capturedUtc").GetDateTimeOffset().Offset == TimeSpan.Zero);
        foreach (var name in new[] { "inputBytes", "outputBytes" }) Require(row.GetProperty(name).GetInt64() is > 0 and <= 4096);
        foreach (var name in new[] { "inputSha256", "outputSha256" }) { var hash = Text(row, name); Require(hash.Length == 64 && hash.All(Uri.IsHexDigit)); }
    }
    private static object Counters(JsonElement[] rows) => new { elapsedTicks = Stats(rows.Select(r => r.GetProperty("elapsedTicks").GetInt64()).ToArray()), cpuTicks = Stats(rows.Select(r => r.GetProperty("cpuTicks").GetInt64()).ToArray()), allocatedBytes = Stats(rows.Select(r => r.GetProperty("allocatedBytes").GetInt64()).ToArray()), gen0 = Stats(rows.Select(r => (long)r.GetProperty("gcCounts")[0].GetInt32()).ToArray()), gen1 = Stats(rows.Select(r => (long)r.GetProperty("gcCounts")[1].GetInt32()).ToArray()), gen2 = Stats(rows.Select(r => (long)r.GetProperty("gcCounts")[2].GetInt32()).ToArray()) };
    private static object NullableStats(List<JsonElement> rows, string field) => new { measured = Stats(rows.Where(r => r.GetProperty(field).ValueKind != JsonValueKind.Null).Select(r => r.GetProperty(field).GetInt64()).ToArray()), unavailable = rows.Count(r => r.GetProperty(field).ValueKind == JsonValueKind.Null), reason = "Unavailable values remain unavailable; never substituted with zero" };
    private static object Stats(long[] values)
    {
        if (values.Length == 0) return new { n = 0, min = (long?)null, max = (long?)null, median = (decimal?)null, p95 = (long?)null };
        Array.Sort(values); var n = values.Length; var median = n % 2 == 1 ? values[n / 2] : ((decimal)values[n / 2 - 1] + values[n / 2]) / 2;
        return new { n, min = values[0], max = values[^1], median, p95 = values[(95 * n + 99) / 100 - 1] };
    }
    internal static object[] ReportingSources()
    {
        var assembly = typeof(MeasurementSummary).Assembly;
        var names = assembly.GetManifestResourceNames().Where(n => n.StartsWith("measurement-source/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        foreach (var required in new[] { "Program.cs", "ProcessExperiment.cs", "HeapCollector.cs", "SummaryBundle.cs", "MeasurementSummary.cs", "TimingCollector.cs", "MultipageCollector.cs", "MultipageEvidence.cs", "MultipageExperiment.cs", "MultipageSummary.cs", "VectorCollector.cs", "VectorExperiment.cs", "VectorEvidence.cs", "VectorSummary.cs", "FlateCollector.cs", "FlateReaderCollector.cs", "FlateEvidence.cs", "FlateSources.cs", "FlatePayload.cs", "FlatePreflight.cs", "FlateExperiment.cs", "FlateSummary.cs", "AsciiCollector.cs", "AsciiEvidence.cs", "AsciiPreflight.cs", "AsciiSummary.cs", "CapturedSummary.cs", "XrefCollector.cs", "XrefEvidence.cs", "XrefPreflight.cs", "XrefSummary.cs", "ObjectCollector.cs", "ObjectEvidence.cs", "ObjectPreflight.cs", "ObjectSummary.cs" })
            Require(names.Contains("measurement-source/" + required, StringComparer.Ordinal));
        foreach (var required in new[] { "RevisionCollector.cs", "RevisionEvidence.cs", "RevisionPreflight.cs", "RevisionSummary.cs" })
            Require(names.Contains("measurement-source/" + required, StringComparer.Ordinal));
        foreach (var required in new[] { "TextCollector.cs", "TextEvidence.cs", "TextPreflight.cs", "TextExperiment.cs", "TextSummary.cs" })
            Require(names.Contains("measurement-source/" + required, StringComparer.Ordinal));
        return names.Select(name =>
        {
            using var source = assembly.GetManifestResourceStream(name)!;
            return (object)new { name = name["measurement-source/".Length..], path = "tools/OpenNetPdf.Tools.Measurements/" + name["measurement-source/".Length..], bytes = source.Length, sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source)) };
        }).ToArray();
    }
    internal static object ReportingAssembly()
    {
        var assembly = typeof(MeasurementSummary).Assembly;
        var basename = assembly.GetName().Name + ".dll";
        try
        {
            using var file = new FileStream(assembly.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
            return new { status = "measured", sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)), bytes = file.Length, basename, reason = (string?)null };
        }
        catch (Exception)
        {
            return new { status = "unavailable", sha256 = (string?)null, bytes = (long?)null, basename, reason = "AssemblyFileEvidenceUnavailable" };
        }
    }
}
