using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class AsciiMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExperimentRetainsOwnedChildrenExactPreflightAndExecutingInventory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-ascii-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--ascii-experiment", "hex-flate-flate-dense", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var root = manifest.RootElement;
        Assert.Equal(3, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ascii-experiment", root.GetProperty("recordKind").GetString());
        Assert.Equal("complete", root.GetProperty("status").GetString());
        Assert.Equal(15, root.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, root.GetProperty("timingRecords").GetInt32());
        Assert.Equal(25, root.GetProperty("heapObservations").GetInt32());
        Assert.Equal(150, root.GetProperty("warmObservations").GetInt32());
        Assert.Equal(15, root.GetProperty("children").EnumerateArray().Select(x => x.GetProperty("processId").GetInt32()).Distinct().Count());
        using var preflight = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "preflight-validation.json"), TestContext.Current.CancellationToken));
        Assert.Equal("A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD", preflight.RootElement.GetProperty("decodedHash").GetString());
        using var inventory = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "compile-inputs.json"), TestContext.Current.CancellationToken));
        var inputs = inventory.RootElement.GetProperty("projects").EnumerateArray().SelectMany(x => x.GetProperty("inputs").EnumerateArray()).Select(x => x.GetProperty("path").GetString()).ToArray();
        Assert.Contains("src/OpenNetPdf/FilterChainContentCursor.cs", inputs);
        Assert.Contains("tools/OpenNetPdf.Tools.Measurements/AsciiCollector.cs", inputs);
        Assert.True(File.Exists(Path.Combine(directory, "sources/docs/implementation/evidence/I07-03-runtime-proof-review.md")));
        using var runtimeProof = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory,
            "sources/docs/implementation/evidence/I07-chain-runtime-proof/default-final.json"), TestContext.Current.CancellationToken));
        Assert.Equal(33, runtimeProof.RootElement.GetProperty("observations").GetArrayLength());
        var summarized = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(0, summarized.ExitCode); Assert.Equal("", summarized.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        Assert.Equal(3, summary.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ascii-summary", summary.RootElement.GetProperty("recordKind").GetString());
        Assert.Equal(150, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(4, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("operationTimings").GetArrayLength());
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("hex-flate-flate-dense", false)]
    [InlineData("intermediate-limit", true)]
    public async Task HeapModeReportsOnlyActualOwnersAndExplicitUnavailableStates(string workload, bool refusal)
    {
        var result = await FlateMeasurementTests.Invoke("--ascii-heap", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(3, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(refusal ? "ascii-reader-refusal-heap" : "ascii-reader-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" },
            samples.Select(x => x.GetProperty("stage").GetString()));
        for (var index = 0; index < samples.Length; index++)
        {
            var probe = samples[index];
            if (refusal && index is >= 1 and <= 3)
            {
                Assert.Equal("unavailable", probe.GetProperty("status").GetString());
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("bytes").ValueKind);
                Assert.Equal(index == 3 ? "OwnerNotCreated" : "OpenRefused", probe.GetProperty("reason").GetString());
            }
            else if (probe.GetProperty("status").GetString() == "measured")
            {
                Assert.True(probe.GetProperty("bytes").GetInt64() >= 0);
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("reason").ValueKind);
            }
            else
            {
                Assert.Equal("unavailable", probe.GetProperty("status").GetString());
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("bytes").ValueKind);
                Assert.Equal("ManagedEstimateUnavailable", probe.GetProperty("reason").GetString());
            }
        }
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("hex-flate-flate-dense", "ascii-reader-timing", 4)]
    [InlineData("intermediate-limit", "ascii-reader-refusal", 3)]
    public async Task WarmModeRetainsFiveWarmupsAndThirtyActualWorkflows(string workload, string kind, int windows)
    {
        var result = await FlateMeasurementTests.Invoke("--ascii-warm", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal(3, row.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(kind, row.GetProperty("recordKind").GetString());
            Assert.Equal(workload, row.GetProperty("workload").GetString());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(windows, row.GetProperty("operationTimings").GetArrayLength());
        }
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task IntermediateLimitReportsActualFailedOpenWithoutInventedInspection()
    {
        var result = await FlateMeasurementTests.Invoke("--ascii-single", "intermediate-limit");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(3, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ascii-reader-refusal", row.GetProperty("recordKind").GetString());
        Assert.Equal("expected-refusal", row.GetProperty("outcome").GetString());
        Assert.Equal("ResourceLimitExceeded", row.GetProperty("failure").GetProperty("code").GetString());
        Assert.Equal("PDF-080", row.GetProperty("failure").GetProperty("featureId").GetString());
        Assert.Equal("Open", row.GetProperty("failure").GetProperty("operation").GetString());
        Assert.Equal("MaxContentBytesPerStream", row.GetProperty("failure").GetProperty("limitName").GetString());
        Assert.Equal(new[] { "input-wrap", "open", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal("OpenRefused", row.GetProperty("absentPhases").GetProperty("inspect").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("pageCount").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("mediaBox").ValueKind);
        Assert.Equal(65536, row.GetProperty("finiteOptions").GetProperty("MaxContentBytesPerStream").GetInt64());
        Assert.Equal(239991, row.GetProperty("contentAccounting").GetProperty("C").GetInt32());
        Assert.Equal(59997, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
        Assert.Equal(new[] { 119995, 59997 }, row.GetProperty("contentAccounting").GetProperty("stageOutputs").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("contentAccounting").GetProperty("actualAcceptedBytes").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("contentAccounting").GetProperty("exactPrivateWork").ValueKind);
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ThreeStageDenseReportsEachIndependentIntermediateExtent()
    {
        var result = await FlateMeasurementTests.Invoke("--ascii-single", "hex-flate-flate-dense");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(3, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ascii-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal(new[] { "ASCIIHexDecode", "FlateDecode", "FlateDecode" },
            row.GetProperty("orderedFilters").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(3, row.GetProperty("parameterSlots").GetArrayLength());
        Assert.All(row.GetProperty("parameterSlots").EnumerateArray(), x => Assert.Equal(JsonValueKind.Null, x.ValueKind));
        Assert.Equal(59997, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
        Assert.Equal(169, row.GetProperty("contentAccounting").GetProperty("C").GetInt32());
        Assert.Equal(new[] { 84, 240, 59997 }, row.GetProperty("contentAccounting").GetProperty("stageOutputs").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal("A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD", row.GetProperty("fixtureContentSha256").GetString());
        Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        Assert.Equal(new[] { "input-wrap", "open", "inspect", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("plain-dense", 59997, null)]
    [InlineData("hex-dense", 119995, "ASCIIHexDecode")]
    [InlineData("a85-dense", 74999, "ASCII85Decode")]
    public async Task DenseSingleReportsSchemaThreeEquivalentReaderWindows(string workload, int encodedBytes, string? filter)
    {
        var result = await FlateMeasurementTests.Invoke("--ascii-single", workload);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(3, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ascii-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal(workload, row.GetProperty("workload").GetString());
        Assert.Equal("success", row.GetProperty("outcome").GetString());
        Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
        Assert.Equal(59997, row.GetProperty("fixtureContentBytes").GetInt32());
        Assert.Equal("A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD",
            row.GetProperty("fixtureContentSha256").GetString());
        Assert.Equal(filter is null ? Array.Empty<string>() : [filter],
            row.GetProperty("orderedFilters").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(encodedBytes, row.GetProperty("contentAccounting").GetProperty("C").GetInt32());
        Assert.Equal(59997, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("contentAccounting").GetProperty("P").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("contentAccounting").GetProperty("R").ValueKind);
        Assert.Equal(new[] { "input-wrap", "open", "inspect", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        Assert.Equal(100, row.GetProperty("mediaBox").GetProperty("right").GetDouble());
        Assert.True(row.GetProperty("callerRetention").GetProperty("borrowedPinnedArray").GetBoolean());
    }
}
