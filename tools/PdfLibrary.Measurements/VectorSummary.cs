using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static VectorEvidence;

internal static class VectorSummary
{
    internal static int Run(string destination)
    {
        var directory = Path.GetFullPath(destination);
        MultipageExperiment.RejectReparse(directory);
        Require(!System.IO.File.Exists(Path.Combine(directory, "summary.json")));
        var manifestBytes = ReadBounded(directory, "manifest.json", null, 4194304);
        using var document = JsonDocument.Parse(manifestBytes);
        var manifest = document.RootElement;
        Require(manifest.GetProperty("schemaVersion").GetInt32() == 1 && manifest.GetProperty("recordKind").GetString() == "vector-experiment" && manifest.GetProperty("status").GetString() == "complete");
        var profile = manifest.GetProperty("profile").GetString()!; Require(profile is "simple" or "dense");
        Require(manifest.GetProperty("declaredCommandCount").GetInt32() == VectorCollector.Commands(profile) && manifest.GetProperty("fixtureContentBytes").GetInt32() == VectorCollector.ContentBytes(profile) && manifest.GetProperty("fixtureContentSha256").GetString() == VectorCollector.ContentHash(profile));
        Require(manifest.GetProperty("completedChildren").GetInt32() == 15 && manifest.GetProperty("timingRecords").GetInt32() == 180 && manifest.GetProperty("heapObservations").GetInt32() == 25 && manifest.GetProperty("warmObservations").GetInt32() == 150);
        var identities = manifest.GetProperty("files").EnumerateArray().ToArray(); Require(identities.Length is > 60 and <= 512);
        var retained = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long remaining = 67108864;
        foreach (var identity in identities)
        {
            var path = identity.GetProperty("path").GetString()!;
            var length = identity.GetProperty("bytes").GetInt64(); Require(length >= 0 && length <= remaining);
            var bytes = ReadBounded(directory, path, length, Math.Min(4194304, remaining));
            Require(Convert.ToHexString(SHA256.HashData(bytes)) == identity.GetProperty("sha256").GetString());
            Require(retained.TryAdd(path, bytes)); remaining -= length;
        }
        byte[] File(string name) => retained.TryGetValue(name, out var bytes) ? bytes : throw new InvalidDataException();
        JsonElement Json(string name) { using var json = JsonDocument.Parse(File(name)); return json.RootElement.Clone(); }
        foreach (var required in new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/PdfLibrary.Core/PdfLibrary.Core.csproj", "src/PdfLibrary.Core/packages.lock.json", "tools/PdfLibrary.Measurements/PdfLibrary.Measurements.csproj", "tests/PdfLibrary.Core.Tests/PdfLibrary.Core.Tests.csproj", "tests/PdfLibrary.Core.Tests/packages.lock.json", "tests/PdfLibrary.Web.Tests/packages.lock.json" }) File("sources/" + required);
        foreach (var source in new[] { "ReaderBudget.cs", "PdfPageValues.cs", "PdfPageInfo.cs", "PdfOptions.cs", "PdfOpenOptions.cs", "PdfLexer.cs", "PdfException.cs", "PdfDocumentInfo.cs", "PdfDocumentBuilder.cs", "PdfDocument.cs", "BlankPageParser.cs", "VectorContent.cs", "VectorContentParser.cs" }) File("sources/src/PdfLibrary.Core/" + source);
        foreach (var name in new[] { "HeapCollector.cs", "MeasurementSummary.cs", "MultipageCollector.cs", "MultipageEvidence.cs", "MultipageExperiment.cs", "MultipageSummary.cs", "ProcessExperiment.cs", "Program.cs", "SummaryBundle.cs", "TimingCollector.cs", "VectorCollector.cs", "VectorEvidence.cs", "VectorExperiment.cs", "VectorSummary.cs" }) File("sources/tools/PdfLibrary.Measurements/" + name);
        File("binaries/PdfLibrary.Measurements.dll"); File("binaries/PdfLibrary.Core.dll");
        File("sources/tests/fixtures/I05/rectangle.pdf"); File("sources/tests/fixtures/I05/rectangle-provenance.json");
        var environment = Json("environment.json");
        Require(environment.GetProperty("schemaVersion").GetInt32() == 1 && environment.GetProperty("profile").GetString() == profile && environment.GetProperty("cpuTickNanoseconds").GetInt32() == 100 && environment.GetProperty("stopwatchFrequency").GetInt64() > 0 && environment.GetProperty("concurrency").GetInt32() == 1 && environment.GetProperty("watchdogSeconds").GetInt32() == 120 && environment.GetProperty("observerIntervalMilliseconds").GetInt32() == 10 && environment.GetProperty("pipeLimitBytes").GetInt32() == 1048576 && environment.GetProperty("observerLimit").GetInt32() == 10000 && environment.GetProperty("isolation").GetString() == "not-configured");
        foreach (var name in new[] { "bufferCapacity", "maxInputBytes", "maxOutputBytes" }) Require(environment.GetProperty(name).GetInt32() == 262144);
        Require(environment.GetProperty("leaveOpen").GetBoolean() && environment.GetProperty("scratchBytes").GetInt64() == 0);
        Require(JsonElement.DeepEquals(manifest.GetProperty("before"), environment.GetProperty("before")));
        Require(manifest.GetProperty("after").ValueKind == JsonValueKind.Object);
        var children = manifest.GetProperty("children").EnumerateArray().ToArray(); Require(children.Length == 15);
        var operations = new List<JsonElement>(180); var heaps = new List<JsonElement>(5);
        var statuses = new List<JsonElement>(15); var observers = new List<object>(15); 
        string? groupHash = null; long? groupBytes = null;
        for (var childIndex = 0; childIndex < 15; childIndex++)
        {
            var prefix = $"child-{childIndex:D2}";
            var status = Json(prefix + ".status.json");
            Require(JsonElement.DeepEquals(status, children[childIndex]));
            var mode = childIndex < 5 ? "--vector-single" : childIndex < 10 ? "--vector-warm" : "--vector-heap";
            var pid = status.GetProperty("processId").GetInt32();
            Require(pid > 0 && status.GetProperty("childIndex").GetInt32() == childIndex && status.GetProperty("mode").GetString() == mode && status.GetProperty("status").GetString() == "complete" && status.GetProperty("cleanupComplete").GetBoolean() && status.GetProperty("exitCode").GetInt32() == 0);
            foreach (var name in new[] { "startupTicks", "firstRecordArrivalTicks", "launchCallTicks" }) Require(status.GetProperty(name).GetInt64() >= 0);
            Require(status.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
            var stderr = Encoding.UTF8.GetString(File(prefix + ".stderr.txt")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Require(stderr.Length == 1);
            using (var ready = JsonDocument.Parse(stderr[0])) Require(ready.RootElement.EnumerateObject().Count() == 3 && ready.RootElement.GetProperty("schemaVersion").GetInt32() == 1 && ready.RootElement.GetProperty("recordKind").GetString() == "ready" && ready.RootElement.GetProperty("processId").GetInt32() == pid);
            var lines = Encoding.UTF8.GetString(File(prefix + ".stdout.jsonl")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            ValidateRecords(lines, mode, pid, profile);
            Require(status.GetProperty("operationRecords").GetInt32() == lines.Length);
            foreach (var line in lines)
            {
                using var json = JsonDocument.Parse(line); var row = json.RootElement.Clone();
                groupHash ??= row.GetProperty("inputSha256").GetString(); groupBytes ??= row.GetProperty("inputBytes").GetInt64();
                Require(groupHash == row.GetProperty("inputSha256").GetString() && groupBytes == row.GetProperty("inputBytes").GetInt64());
                Require(row.GetProperty("runtimeVersion").GetString() == environment.GetProperty("before").GetProperty("runtimeVersion").GetString() && row.GetProperty("gcServer").GetBoolean() == environment.GetProperty("before").GetProperty("gcServer").GetBoolean() && row.GetProperty("stopwatchFrequency").GetInt64() == environment.GetProperty("stopwatchFrequency").GetInt64());
                if (childIndex < 10) operations.Add(row); else heaps.Add(row);
            }
            var samples = Encoding.UTF8.GetString(File(prefix + ".observer.jsonl")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => { using var json = JsonDocument.Parse(line); return json.RootElement.Clone(); }).ToArray();
            Require(samples.Length is > 0 and <= 10000 && status.GetProperty("observerRecords").GetInt32() == samples.Length);
            long previous = 0; var maxima = new Dictionary<string, long?> { ["workingSet"] = null, ["privateBytes"] = null, ["peakWorkingSet"] = null };
            foreach (var sample in samples)
            {
                var timestamp = sample.GetProperty("timestampTicks").GetInt64(); Require(timestamp >= previous && sample.GetProperty("intervalTicks").GetInt64() == timestamp - previous && sample.GetProperty("requestedIntervalMilliseconds").GetInt32() == 10); previous = timestamp;
                foreach (var name in maxima.Keys.ToArray())
                {
                    var counter = sample.GetProperty(name);
                    if (counter.GetProperty("status").GetString() == "measured") { var value = counter.GetProperty("bytes").GetInt64(); Require(value >= 0 && counter.GetProperty("reason").ValueKind == JsonValueKind.Null); maxima[name] = Math.Max(maxima[name] ?? 0, value); }
                    else Require(counter.GetProperty("status").GetString() == "unavailable" && counter.GetProperty("bytes").ValueKind == JsonValueKind.Null && !string.IsNullOrWhiteSpace(counter.GetProperty("reason").GetString()));
                }
            }
            foreach (var (key, name) in new[] { ("workingSet", "sampledWorkingSetMaxBytes"), ("privateBytes", "sampledPrivateBytesMaxBytes"), ("peakWorkingSet", "osReportedPeakWorkingSetBytes") }) Require(status.GetProperty(name).ValueKind == JsonValueKind.Null ? maxima[key] is null : maxima[key] == status.GetProperty(name).GetInt64());
            observers.Add(new { processId = pid, samplesAndUnavailableReasons = samples }); statuses.Add(status);
        }
        var cold = operations.Where(r => r.GetProperty("phase").GetString() == "cold").ToArray();
        var warm = operations.Where(r => r.GetProperty("phase").GetString() == "warm").ToArray();
        var warmup = operations.Where(r => r.GetProperty("phase").GetString() == "warmup").ToArray();
        Require(cold.Length == 5 && warm.Length == 150 && warmup.Length == 25 && heaps.Count == 5);
        var preflight = File("preflight.pdf");
        VectorCollector.ValidatePayload(preflight, profile);
        Require(preflight.Length == groupBytes && Convert.ToHexString(SHA256.HashData(preflight)) == groupHash);
        var summary = new
        {
            schemaVersion = 1, recordKind = "vector-summary", profile, declaredCommandCount = VectorCollector.Commands(profile), fixtureContentBytes = VectorCollector.ContentBytes(profile), fixtureContentSha256 = VectorCollector.ContentHash(profile),
            manifestSha256 = Convert.ToHexString(SHA256.HashData(manifestBytes)), inputFiles = identities,
            provenanceKind = manifest.TryGetProperty("provenanceKind", out var provenance) ? provenance.GetString() : "retained-operator-capture",
            measuredSource = new { archives = identities.Where(i => i.GetProperty("path").GetString()!.StartsWith("sources/", StringComparison.Ordinal)).ToArray(), binaries = identities.Where(i => i.GetProperty("path").GetString()!.StartsWith("binaries/", StringComparison.Ordinal)).ToArray(), sourceBytes = "available", authenticity = "Retained-byte hashes; operator capture is not cryptographic build attestation or architect acceptance." },
            reportingTool = new { assemblyFile = MeasurementSummary.ReportingAssembly(), sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" },
            environment, before = manifest.GetProperty("before"), after = manifest.GetProperty("after"), fixture = new { inputSha256 = groupHash, outputSha256 = groupHash, inputBytes = groupBytes, outputBytes = groupBytes },
            groups = new { cold = Counters(cold), warm = Counters(warm), warmup = Counters(warmup), warmupExcludedFromSteadyState = true, warmProcesses = warm.Chunk(30).Select((rows, instance) => new { childIndex = instance + 5, processId = rows[0].GetProperty("processId").GetInt32(), counters = Counters(rows) }).ToArray() },
            parent = new { startupTicks = Stats(statuses.Select(s => s.GetProperty("startupTicks").GetInt64()).ToArray()), firstRecordArrivalTicks = Stats(statuses.Select(s => s.GetProperty("firstRecordArrivalTicks").GetInt64()).ToArray()), launchCallTicks = Stats(statuses.Select(s => s.GetProperty("launchCallTicks").GetInt64()).ToArray()), capturedCost = manifest.GetProperty("parentCost") },
            observers,
            heap = new { status = "separately-instrumented", method = "GC.GetTotalMemory(false)", stages = Stages.Select((stage, i) => { var samples = heaps.Select(h => h.GetProperty("heapSamples")[i]).ToArray(); return new { stage, estimates = Stats(samples.Where(s => s.GetProperty("status").GetString() == "measured").Select(s => s.GetProperty("bytes").GetInt64()).ToArray()), unavailable = samples.Count(s => s.GetProperty("status").GetString() != "measured"), samples }; }).ToArray() },
            methods = new { median = "Middle sorted value or arithmetic mean of middle pair", p95 = "Nearest rank ceil(0.95*n), one-based", elapsedUnit = "Stopwatch ticks", cpuUnit = "100ns ticks", allocationUnit = "bytes" },
            limitations = new[] { "No outliers removed or groups pooled; all warmups retained separately.", "Instrumentation overhead is present; six operation windows are not pure call costs.", "Zero CPU deltas reflect unresolved counter granularity; no per-phase CPU or allocation attribution.", "Process samples and managed heap estimates are neither a true peak nor a library-only/process-cap guarantee.", "GC liveness, native/runtime/stack and busy-host costs remain additional; no G02 target or calibration claim.", "Host CPU load/physical RAM may be unavailable; SDK label comes from pinned build environment, not an independent runtime probe.", "Trusted evidence path checks are not a hostile concurrent-filesystem race guarantee." }
        };
        MultipageExperiment.WriteNew(directory, "summary.json", JsonSerializer.SerializeToUtf8Bytes(summary));
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = 1, recordKind = "vector-summary-status", status = "complete", profile, declaredCommandCount = VectorCollector.Commands(profile), fixtureContentBytes = VectorCollector.ContentBytes(profile), fixtureContentSha256 = VectorCollector.ContentHash(profile), timingRecords = 180, heapObservations = 25 }));
        return 0;
    }

    private static object Counters(JsonElement[] rows) => new
    {
        wholeWorkflow = new { elapsedTicks = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetInt64()).ToArray()), cpuTicks = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("cpuTicks").GetInt64()).ToArray()), unresolvedZeroCpuDeltas = rows.Count(r => r.GetProperty("wholeWorkflow").GetProperty("cpuTicks").GetInt64() == 0), allocatedBytes = Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("allocatedBytes").GetInt64()).ToArray()), gcCounts = Enumerable.Range(0, 3).Select(i => Stats(rows.Select(r => r.GetProperty("wholeWorkflow").GetProperty("gcCounts")[i].GetInt64()).ToArray())).ToArray() },
        operationTimings = Windows.Select((name, i) => new { name, elapsedTicks = Stats(rows.Select(r => r.GetProperty("operationTimings")[i].GetProperty("elapsedTicks").GetInt64()).ToArray()) }).ToArray()
    };
    private static object Stats(long[] values)
    {
        if (values.Length == 0) return new { status = "unavailable", n = 0 };
        Array.Sort(values); var n = values.Length;
        return new { status = "measured", n, min = values[0], max = values[^1], median = n % 2 == 1 ? (decimal)values[n / 2] : ((decimal)values[n / 2 - 1] + values[n / 2]) / 2, p95 = values[(95 * n + 99) / 100 - 1] };
    }
    private static byte[] ReadBounded(string directory, string relative, long? expected, long maximum)
    {
        Require(!string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative) && !relative.Contains('\\') && !relative.Contains(':') && relative.Split('/').All(s => s is not ("" or "." or "..")));
        var path = Path.GetFullPath(Path.Combine(directory, relative)); Require(path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!); Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(file.Length >= 0 && file.Length <= maximum && (!expected.HasValue || file.Length == expected.Value));
        var bytes = new byte[checked((int)file.Length)]; file.ReadExactly(bytes); Require(file.ReadByte() == -1); return bytes;
    }
}
