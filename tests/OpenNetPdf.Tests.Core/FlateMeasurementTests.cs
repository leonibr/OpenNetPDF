using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class FlateMeasurementTests
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("png-mixed-dense", "success")]
    [InlineData("expansion-limit", "expected-refusal")]
    public async Task ReaderExperimentBindsAllReachedRecordsToItsExactRetainedInput(string workload, string outcome)
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-flate-reader-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await Invoke("--flate-experiment", workload, directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        Assert.Equal("complete", manifest.RootElement.GetProperty("status").GetString());
        Assert.Equal(15, manifest.RootElement.GetProperty("completedChildren").GetInt32());
        var input = await File.ReadAllBytesAsync(Path.Combine(directory, "preflight.pdf"), TestContext.Current.CancellationToken);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
        var count = 0;
        for (var child = 0; child < 15; child++)
            foreach (var line in await File.ReadAllLinesAsync(Path.Combine(directory, $"child-{child:D2}.stdout.jsonl"), TestContext.Current.CancellationToken))
            {
                using var row = JsonDocument.Parse(line);
                Assert.Equal(hash, row.RootElement.GetProperty("inputSha256").GetString());
                Assert.Equal(outcome, row.RootElement.GetProperty("outcome").GetString());
                count++;
            }
        Assert.Equal(185, count); //180 timing records and5 separate heap workflows.
        var summarized = await Invoke("--flate-summarize", directory);
        Assert.Equal(0, summarized.ExitCode); Assert.Equal("", summarized.Stderr);
        using var summary = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        Assert.Equal(outcome, summary.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(150, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExperimentRetainsFifteenOwnedChildrenAndEvaluatedExecutingSourceInventory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-flate-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await Invoke("--flate-experiment", "flate-simple", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var root = manifest.RootElement;
        Assert.Equal(2, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("complete", root.GetProperty("status").GetString());
        Assert.Equal(15, root.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, root.GetProperty("timingRecords").GetInt32());
        Assert.Equal(25, root.GetProperty("heapObservations").GetInt32());
        Assert.Equal(15, root.GetProperty("children").EnumerateArray().Select(x => x.GetProperty("processId").GetInt32()).Distinct().Count());
        using var inventory = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "compile-inputs.json"), TestContext.Current.CancellationToken));
        var sources = inventory.RootElement.GetProperty("projects").EnumerateArray().SelectMany(x => x.GetProperty("inputs").EnumerateArray()).Select(x => x.GetProperty("path").GetString()).ToArray();
        Assert.Contains("src/OpenNetPdf/FlateContentCursor.cs", sources);
        Assert.Contains("src/OpenNetPdf/VectorCompression.cs", sources);
        Assert.Contains("tools/OpenNetPdf.Tools.Measurements/FlateReaderCollector.cs", sources);
        Assert.True(File.Exists(Path.Combine(directory, "preflight.pdf")));
        var summarized = await Invoke("--flate-summarize", directory);
        Assert.Equal(0, summarized.ExitCode); Assert.Equal("", summarized.Stderr);
        using var summary = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        Assert.Equal("success", summary.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(6, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("operationTimings").GetArrayLength());
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("flate-simple", false, false)]
    [InlineData("png-mixed-dense", true, false)]
    [InlineData("expansion-limit", true, true)]
    public async Task HeapModeReportsActualNamedOwnerStagesAndRefusalAvailability(string workload, bool readerOnly, bool refusal)
    {
        var result = await Invoke("--flate-heap", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(readerOnly ? new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" }
            : new[] { "before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup" }, samples.Select(x => x.GetProperty("stage").GetString()));
        Assert.Equal(refusal ? "unavailable" : "measured", samples[2].GetProperty("status").GetString());
        if (refusal) Assert.Equal("OpenRefused", samples[2].GetProperty("reason").GetString());
        else Assert.All(samples, x => Assert.True(x.GetProperty("bytes").GetInt64() >= 0));
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("none-simple", "flate-timing")]
    [InlineData("png-mixed-dense", "flate-reader-timing")]
    public async Task WarmModeRetainsThirtyFiveActualWorkflowsInOneOwnedChild(string workload, string kind)
    {
        var result = await Invoke("--flate-warm", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(kind, row.GetProperty("recordKind").GetString());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        }
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExpansionLimitReportsActualRefusalAndAbsentInspectionWithoutSuccessfulThroughput()
    {
        var result = await Invoke("--flate-single", "expansion-limit");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("flate-reader-refusal", row.GetProperty("recordKind").GetString());
        Assert.Equal("expected-refusal", row.GetProperty("outcome").GetString());
        var failure = row.GetProperty("failure");
        Assert.Equal("ResourceLimitExceeded", failure.GetProperty("code").GetString());
        Assert.Equal("PDF-080", failure.GetProperty("featureId").GetString());
        Assert.Equal("Open", failure.GetProperty("operation").GetString());
        Assert.Equal("MaxContentBytesPerStream", failure.GetProperty("limitName").GetString());
        Assert.Equal(32, row.GetProperty("finiteOptions").GetProperty("MaxContentBytesPerStream").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("pageCount").ValueKind);
        Assert.Equal(new[] { "input-wrap", "open", "cleanup" }, row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal("OpenRefused", row.GetProperty("absentPhases").GetProperty("inspect").GetString());
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("incompressible-read")]
    [InlineData("expansion-read")]
    public async Task CommentReaderReportsFixedInputAndNoInventedWriterWindows(string workload)
    {
        var result = await Invoke("--flate-single", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(workload, row.GetProperty("workload").GetString());
        Assert.Equal(60038, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("contentAccounting").GetProperty("P").ValueKind);
        Assert.Equal(new[] { "input-wrap", "open", "inspect", "cleanup" }, row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        Assert.True(row.GetProperty("callerRetention").GetProperty("borrowedPinnedArray").GetBoolean());
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("tiff-dense", 59997)]
    [InlineData("png-mixed-dense", 79996)]
    public async Task PredictedDenseReaderReportsOnlyActualReaderWindowsAndStageBytes(string workload, int predictedBytes)
    {
        var result = await Invoke("--flate-single", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(2, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("flate-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal(workload, row.GetProperty("workload").GetString());
        Assert.Equal(new[] { "input-wrap", "open", "inspect", "cleanup" }, row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal(predictedBytes, row.GetProperty("contentAccounting").GetProperty("P").GetInt32());
        Assert.Equal(59997, row.GetProperty("contentAccounting").GetProperty("R").GetInt32());
        Assert.Equal(19999, row.GetProperty("contentAccounting").GetProperty("rows").GetInt32());
        Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        Assert.Equal(100, row.GetProperty("mediaBox").GetProperty("right").GetDouble());
        Assert.Equal("A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD", row.GetProperty("fixtureContentSha256").GetString());
        Assert.True(row.GetProperty("callerRetention").GetProperty("borrowedPinnedArray").GetBoolean());
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("none-simple", "None", 36, "A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF")]
    [InlineData("flate-simple", "Flate", 36, "A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF")]
    [InlineData("none-dense", "None", 59997, "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD")]
    [InlineData("flate-dense", "Flate", 59997, "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD")]
    public async Task GeneratedCollectorReportsActualSchemaTwoWorkflowAndExecutingSources(string workload, string compression, int contentBytes, string contentHash)
    {
        var result = await Invoke("--flate-single", workload);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var document = JsonDocument.Parse(result.Stdout);
        var record = document.RootElement;
        Assert.Equal(2, record.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("flate-timing", record.GetProperty("recordKind").GetString());
        Assert.Equal(workload, record.GetProperty("workload").GetString());
        Assert.Equal(compression, record.GetProperty("compression").GetString());
        Assert.Equal(result.Pid, record.GetProperty("processId").GetInt32());
        Assert.Equal(1, record.GetProperty("pageCount").GetInt32());
        Assert.Equal(contentBytes, record.GetProperty("fixtureContentBytes").GetInt32());
        Assert.Equal(contentHash, record.GetProperty("fixtureContentSha256").GetString());
        Assert.Equal(new[] { "generate-a", "save-a", "open-a", "inspect-a", "generate-b", "save-b" },
            record.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Equal(record.GetProperty("inputSha256").GetString(), record.GetProperty("outputSha256").GetString());
        Assert.Equal(262144, record.GetProperty("bufferCapacity").GetInt32());
        Assert.Equal(100, record.GetProperty("wholeWorkflow").GetProperty("cpuTickNanoseconds").GetInt32());
        var source = record.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == "FlateCollector.cs");
        var path = Path.Combine(Repository(), source.GetProperty("path").GetString()!);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(bytes.Length, source.GetProperty("bytes").GetInt64());
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), source.GetProperty("sha256").GetString());
    }

    internal static string Repository()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent ?? throw new DirectoryNotFoundException();
        return root.FullName;
    }

    internal static async Task<(int Pid, int ExitCode, string Stdout, string Stderr)> Invoke(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(Repository(), "tools", "OpenNetPdf.Tools.Measurements", "bin", "Release", "net10.0", "PdfLibrary.Measurements.dll"));
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        start.Environment.Remove("PDFLIBRARY_MEASUREMENT_READY");
        using var child = Process.Start(start)!;
        var pid = child.Id;
        var stdout = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(120));
        try { await child.WaitForExitAsync(watchdog.Token); }
        finally { if (!child.HasExited) { child.Kill(entireProcessTree: true); Assert.True(child.WaitForExit(10000)); } }
        return (pid, child.ExitCode, await stdout, await stderr);
    }
}
