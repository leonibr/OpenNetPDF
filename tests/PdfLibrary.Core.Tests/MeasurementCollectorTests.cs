using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class MeasurementCollectorTests(ITestOutputHelper output)
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("tamper")]
    [InlineData("missing-source")]
    [InlineData("incomplete")]
    public async Task VectorSummaryRefusesInconsistentIncompleteOrMissingMandatorySource(string defect)
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-vector-refusal-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(0, (await Invoke("--vector-experiment", "simple", destination)).ExitCode);
        var manifestPath = Path.Combine(destination, "manifest.json");
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken))!;
        if (defect == "incomplete") manifest["status"] = "incomplete";
        else if (defect == "missing-source")
        {
            var files = manifest["files"]!.AsArray();
            files.Remove(files.Single(f => f!["path"]!.GetValue<string>() == "sources/src/PdfLibrary.Core/VectorContentParser.cs"));
        }
        else
        {
            var path = Path.Combine(destination, "environment.json");
            var environment = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))!;
            environment["cpuTickNanoseconds"] = 101;
            await File.WriteAllTextAsync(path, environment.ToJsonString(), TestContext.Current.CancellationToken);
            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            var identity = manifest["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == "environment.json")!;
            identity["bytes"] = bytes.Length; identity["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), TestContext.Current.CancellationToken);
        var result = await Invoke("--vector-summarize", destination);
        Assert.Equal(1, result.ExitCode); Assert.Equal("", result.Stdout); Assert.Contains("InvalidEvidence", result.Stderr);
        Assert.DoesNotContain(destination, result.Stderr); Assert.False(File.Exists(Path.Combine(destination, "summary.json")));
        output.WriteLine($"Retained vector refusal control={destination}; defect={defect}");
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task VectorArgumentsAndExistingEvidenceRefusalsPreserveSentinel()
    {
        foreach (var mode in new[] { "--vector-single", "--vector-warm", "--vector-heap" })
        {
            var invalid = await Invoke(mode, "arbitrary"); Assert.Equal(2, invalid.ExitCode); Assert.Equal("", invalid.Stdout);
        }
        var destination = Path.Combine(Path.GetTempPath(), "pdf-vector-sentinel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        var path = Path.Combine(destination, "summary.json");
        await File.WriteAllTextAsync(path, "preserved existing evidence", TestContext.Current.CancellationToken);
        Assert.Equal(2, (await Invoke("--vector-experiment", "simple", destination)).ExitCode);
        Assert.Equal(1, (await Invoke("--vector-summarize", destination)).ExitCode);
        Assert.Equal("preserved existing evidence", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Single(Directory.EnumerateFiles(destination));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task HistoricalMultipageSummaryUsesItsRetainedSchemaSourceSet()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        Assert.NotNull(root);
        var original = Path.Combine(root.FullName, "docs/implementation/evidence/I04-04-collection-20261011T040344Z/count-1");
        var destination = Path.Combine(Path.GetTempPath(), "pdf-historical-multipage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(original, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(original, source);
            if (relative == "summary.json") continue;
            var target = Path.Combine(destination, relative); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: false);
        }
        var result = await Invoke("--multipage-summarize", destination);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "summary.json"), TestContext.Current.CancellationToken));
        Assert.Equal(1, summary.RootElement.GetProperty("requestedPages").GetInt32());
        Assert.Equal("multipage-summary", summary.RootElement.GetProperty("recordKind").GetString());
        output.WriteLine($"Retained historical-copy regression={destination}; original untouched.");
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple")]
    [InlineData("dense")]
    public async Task VectorSummaryValidatesFixedProfileAndIndependentWorkedStatistics(string profile)
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-vector-summary-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(0, (await Invoke("--vector-experiment", profile, destination)).ExitCode);
        var manifestPath = Path.Combine(destination, "manifest.json");
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken))!;
        manifest["provenanceKind"] = "self-authored-statistics-control";
        for (var child = 0; child < 5; child++)
        {
            var relative = $"child-{child:D2}.stdout.jsonl";
            var path = Path.Combine(destination, relative);
            var row = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))!;
            row["wholeWorkflow"]!["elapsedTicks"] = 2 * (child + 1);
            await File.WriteAllTextAsync(path, row.ToJsonString() + "\n", TestContext.Current.CancellationToken);
            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            var identity = manifest["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == relative)!;
            identity["bytes"] = bytes.Length; identity["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), TestContext.Current.CancellationToken);
        var result = await Invoke("--vector-summarize", destination);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "summary.json"), TestContext.Current.CancellationToken));
        var root = summary.RootElement;
        Assert.Equal("vector-summary", root.GetProperty("recordKind").GetString());
        Assert.Equal(profile, root.GetProperty("profile").GetString());
        var cold = root.GetProperty("groups").GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(5, cold.GetProperty("n").GetInt32()); Assert.Equal(6, cold.GetProperty("median").GetDecimal()); Assert.Equal(10, cold.GetProperty("p95").GetInt64());
        Assert.Equal(150, root.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(5, root.GetProperty("heap").GetProperty("stages").GetArrayLength());
        Assert.Equal("self-authored-statistics-control", root.GetProperty("provenanceKind").GetString());
        Assert.Equal("embedded-build-inputs", root.GetProperty("reportingTool").GetProperty("sourceProof").GetString());
        var sources = root.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray().ToArray();
        Assert.Contains(sources, item => item.GetProperty("name").GetString() == "VectorCollector.cs");
        output.WriteLine($"Retained self-authored vector statistics control={destination}");
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple")]
    [InlineData("dense")]
    public async Task VectorExperimentRetainsFifteenOwnedChildrenAndLiteralPreflight(string profile)
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-vector-contract-" + Guid.NewGuid().ToString("N"));
        output.WriteLine($"Retained vector correctness experiment={destination}");
        var result = await Invoke("--vector-experiment", profile, destination);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "manifest.json"), TestContext.Current.CancellationToken));
        var manifest = json.RootElement;
        Assert.Equal("vector-experiment", manifest.GetProperty("recordKind").GetString());
        Assert.Equal(profile, manifest.GetProperty("profile").GetString());
        Assert.Equal("complete", manifest.GetProperty("status").GetString());
        Assert.Equal(15, manifest.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, manifest.GetProperty("timingRecords").GetInt32());
        Assert.Equal(25, manifest.GetProperty("heapObservations").GetInt32());
        Assert.Equal(150, manifest.GetProperty("warmObservations").GetInt32());
        var pids = new HashSet<int>();
        for (var i = 0; i < 15; i++)
        {
            using var status = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, $"child-{i:D2}.status.json"), TestContext.Current.CancellationToken));
            Assert.True(status.RootElement.GetProperty("cleanupComplete").GetBoolean());
            Assert.Equal("complete", status.RootElement.GetProperty("status").GetString());
            Assert.True(pids.Add(status.RootElement.GetProperty("processId").GetInt32()));
            var lines = await File.ReadAllLinesAsync(Path.Combine(destination, $"child-{i:D2}.stdout.jsonl"), TestContext.Current.CancellationToken);
            Assert.Equal(i is >= 5 and < 10 ? 35 : 1, lines.Length);
            foreach (var line in lines)
            {
                using var row = JsonDocument.Parse(line);
                Assert.Equal(profile, row.RootElement.GetProperty("profile").GetString());
                Assert.Equal(profile == "simple" ? 6 : 10000, row.RootElement.GetProperty("declaredCommandCount").GetInt32());
            }
        }
        var pdf = await File.ReadAllBytesAsync(Path.Combine(destination, "preflight.pdf"), TestContext.Current.CancellationToken);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(pdf);
        Assert.Equal(1, oracle.NumberOfPages); Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        var start = pdf.AsSpan().IndexOf("\nstream\n"u8) + 8;
        Assert.True(start >= 8);
        var length = profile == "simple" ? 36 : 59997;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf.AsSpan(start, length)));
        Assert.Equal(profile == "simple" ? "A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF" : "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD", hash);
        Assert.True(File.Exists(Path.Combine(destination, "sources/src/PdfLibrary.Core/VectorContent.cs")));
        Assert.True(File.Exists(Path.Combine(destination, "sources/tools/PdfLibrary.Measurements/VectorCollector.cs")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple", "--vector-warm")]
    [InlineData("dense", "--vector-warm")]
    [InlineData("simple", "--vector-heap")]
    [InlineData("dense", "--vector-heap")]
    public async Task VectorWarmAndHeapRetainQualifiedPerProcessFixedWorkflows(string profile, string mode)
    {
        var result = await Invoke(mode, profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(mode == "--vector-warm" ? 35 : 1, lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            using var json = JsonDocument.Parse(lines[i]); var row = json.RootElement;
            Assert.Equal(profile, row.GetProperty("profile").GetString());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(i, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(mode == "--vector-warm" ? i < 5 ? "warmup" : "warm" : "cold", row.GetProperty("phase").GetString());
            Assert.Equal(profile == "simple" ? 6 : 10000, row.GetProperty("declaredCommandCount").GetInt32());
            Assert.Equal(row.GetProperty("inputSha256").GetString(), row.GetProperty("outputSha256").GetString());
            if (mode == "--vector-heap")
            {
                Assert.Equal("vector-heap", row.GetProperty("recordKind").GetString());
                Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
                Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
                Assert.Equal(new[] { "before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup" }, row.GetProperty("heapSamples").EnumerateArray().Select(h => h.GetProperty("stage").GetString()).ToArray());
                Assert.All(row.GetProperty("heapSamples").EnumerateArray(), h => Assert.True(h.GetProperty("probeTicks").GetInt64() >= 0));
            }
            else
            {
                Assert.Equal("vector-timing", row.GetProperty("recordKind").GetString());
                Assert.Equal(6, row.GetProperty("operationTimings").GetArrayLength());
            }
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple", 6, 36, "A9603AE08BCEAD2BAD237DCC9F32BF6C8670BB048BB739D7A0206FEF0A9F18CF")]
    [InlineData("dense", 10000, 59997, "A223DF0A6C0639CF735DE96D431CF038BCEB045F47A5CAB5F33835D12A0CABAD")]
    public async Task VectorSingleReportsActualFixedRecipeAndDetachedWorkflow(string profile, int commands, int contentBytes, string contentHash)
    {
        var result = await Invoke("--vector-single", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout); var row = json.RootElement;
        Assert.Equal("vector-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal(1, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(profile, row.GetProperty("profile").GetString());
        Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
        Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
        Assert.Equal(1, row.GetProperty("validatedPages").GetInt32());
        Assert.Equal(commands, row.GetProperty("declaredCommandCount").GetInt32());
        Assert.Equal(commands, row.GetProperty("declaredOperatorCount").GetInt32());
        Assert.Equal(contentBytes, row.GetProperty("fixtureContentBytes").GetInt32());
        Assert.Equal(contentHash, row.GetProperty("fixtureContentSha256").GetString());
        Assert.Equal(row.GetProperty("inputSha256").GetString(), row.GetProperty("outputSha256").GetString());
        Assert.Equal(row.GetProperty("inputBytes").GetInt64(), row.GetProperty("outputBytes").GetInt64());
        Assert.InRange(row.GetProperty("inputBytes").GetInt64(), contentBytes, 262144);
        Assert.Equal(100, row.GetProperty("mediaBox").GetProperty("right").GetInt32());
        Assert.Equal(100, row.GetProperty("mediaBox").GetProperty("top").GetInt32());
        Assert.Equal("I04 multipage Ω 😀", row.GetProperty("documentInfo").GetProperty("title").GetString());
        Assert.Equal(262144, row.GetProperty("bufferCapacity").GetInt32());
        var options = row.GetProperty("finiteOptions");
        Assert.Equal(100000, options.GetProperty("MaxContentCommandsPerPage").GetInt32());
        Assert.Equal(100000, options.GetProperty("MaxContentOperatorsPerPage").GetInt32());
        Assert.Equal(64, options.GetProperty("MaxGraphicsStateDepth").GetInt32());
        Assert.Equal(67108864, options.GetProperty("MaxContentBytesPerStream").GetInt64());
        Assert.Equal(536870912, options.GetProperty("MaxLifetimeContentBytes").GetInt64());
        Assert.Equal(new[] { "generate-a", "save-a", "open-a", "inspect-a", "generate-b", "save-b" }, row.GetProperty("operationTimings").EnumerateArray().Select(w => w.GetProperty("name").GetString()).ToArray());
        Assert.Equal(100, row.GetProperty("wholeWorkflow").GetProperty("cpuTickNanoseconds").GetInt32());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("tamper")]
    [InlineData("missing-source")]
    [InlineData("incomplete")]
    public async Task MultipageSummaryRefusesInvalidRetainedEvidenceWithoutOutput(string defect)
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-multipage-refusal-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(0, (await Invoke("--multipage-experiment", "1", destination)).ExitCode);
        var manifestPath = Path.Combine(destination, "manifest.json");
        if (defect == "tamper") await File.AppendAllTextAsync(Path.Combine(destination, "environment.json"), " ", TestContext.Current.CancellationToken);
        else
        {
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken))!;
            if (defect == "incomplete") manifest["status"] = "incomplete";
            else
            {
                var files = manifest["files"]!.AsArray();
                files.Remove(files.Single(f => f!["path"]!.GetValue<string>() == "sources/src/PdfLibrary.Core/PdfLexer.cs"));
            }
            await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), TestContext.Current.CancellationToken);
        }
        var result = await Invoke("--multipage-summarize", destination);
        Assert.Equal(1, result.ExitCode); Assert.Equal("", result.Stdout);
        Assert.Contains("InvalidEvidence", result.Stderr);
        Assert.DoesNotContain(destination, result.Stderr);
        Assert.False(File.Exists(Path.Combine(destination, "summary.json")));
        output.WriteLine($"Retained invalid control={destination}; defect={defect}");
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task MultipageCommandsRefuseInvalidCountsAndPreserveExistingOutput()
    {
        foreach (var mode in new[] { "--multipage-single", "--multipage-warm", "--multipage-heap" })
        {
            var invalid = await Invoke(mode, "2"); Assert.Equal(2, invalid.ExitCode); Assert.Equal("", invalid.Stdout);
        }
        var destination = Path.Combine(Path.GetTempPath(), "pdf-multipage-sentinel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        var sentinel = Path.Combine(destination, "summary.json");
        await File.WriteAllTextAsync(sentinel, "existing operator evidence", TestContext.Current.CancellationToken);
        Assert.Equal(2, (await Invoke("--multipage-experiment", "1", destination)).ExitCode);
        Assert.Equal(1, (await Invoke("--multipage-summarize", destination)).ExitCode);
        Assert.Equal("existing operator evidence", await File.ReadAllTextAsync(sentinel, TestContext.Current.CancellationToken));
        Assert.Single(Directory.EnumerateFiles(destination));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task MultipageSummaryValidatesRetainedGroupAndWorkedColdMedianAndPercentile()
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-multipage-summary-" + Guid.NewGuid().ToString("N"));
        var experiment = await Invoke("--multipage-experiment", "1", destination);
        Assert.Equal(0, experiment.ExitCode);
        // Self-authored statistics vector, not a measured performance capture.
        var manifestPath = Path.Combine(destination, "manifest.json");
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, TestContext.Current.CancellationToken))!;
        manifest["provenanceKind"] = "self-authored-statistics-control";
        for (var child = 0; child < 5; child++)
        {
            var relative = $"child-{child:D2}.stdout.jsonl";
            var path = Path.Combine(destination, relative);
            var row = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))!;
            row["wholeWorkflow"]!["elapsedTicks"] = 2 * (child + 1); // 2,4,6,8,10: median6, nearest-rank p9510.
            await File.WriteAllTextAsync(path, row.ToJsonString() + "\n", TestContext.Current.CancellationToken);
            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            var identity = manifest["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == relative)!;
            identity["bytes"] = bytes.Length;
            identity["sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), TestContext.Current.CancellationToken);
        var result = await Invoke("--multipage-summarize", destination);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "summary.json"), TestContext.Current.CancellationToken));
        var root = summary.RootElement;
        Assert.Equal(1, root.GetProperty("requestedPages").GetInt32());
        var cold = root.GetProperty("groups").GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(5, cold.GetProperty("n").GetInt32());
        Assert.Equal(6, cold.GetProperty("median").GetDecimal());
        Assert.Equal(10, cold.GetProperty("p95").GetInt64());
        Assert.Equal(150, root.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(5, root.GetProperty("heap").GetProperty("stages").GetArrayLength());
        Assert.Equal("embedded-build-inputs", root.GetProperty("reportingTool").GetProperty("sourceProof").GetString());
        output.WriteLine($"Retained self-authored statistics control={destination}");
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task MultipageExperimentPersistsFifteenOwnedChildrenWithSeparateTimingAndHeap()
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-multipage-contract-" + Guid.NewGuid().ToString("N"));
        output.WriteLine($"Retained multipage experiment={destination}");
        var result = await Invoke("--multipage-experiment", "1", destination);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "manifest.json"), TestContext.Current.CancellationToken));
        var root = manifest.RootElement;
        Assert.Equal("complete", root.GetProperty("status").GetString());
        Assert.Equal(15, root.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, root.GetProperty("timingRecords").GetInt32());
        Assert.Equal(25, root.GetProperty("heapObservations").GetInt32());
        Assert.Equal(150, root.GetProperty("warmObservations").GetInt32());
        var pids = new HashSet<int>();
        for (var childIndex = 0; childIndex < 15; childIndex++)
        {
            var prefix = Path.Combine(destination, $"child-{childIndex:D2}");
            using var status = JsonDocument.Parse(await File.ReadAllTextAsync(prefix + ".status.json", TestContext.Current.CancellationToken));
            var child = status.RootElement;
            Assert.Equal("complete", child.GetProperty("status").GetString());
            Assert.True(child.GetProperty("cleanupComplete").GetBoolean());
            Assert.True(pids.Add(child.GetProperty("processId").GetInt32()));
            Assert.True(child.GetProperty("startupTicks").GetInt64() >= 0);
            var lines = await File.ReadAllLinesAsync(prefix + ".stdout.jsonl", TestContext.Current.CancellationToken);
            Assert.Equal(childIndex is >= 5 and < 10 ? 35 : 1, lines.Length);
            foreach (var line in lines)
            {
                using var row = JsonDocument.Parse(line);
                Assert.Equal(childIndex < 10 ? "multipage-timing" : "multipage-heap", row.RootElement.GetProperty("recordKind").GetString());
                Assert.Equal(1, row.RootElement.GetProperty("validatedPages").GetInt32());
            }
            Assert.InRange((await File.ReadAllLinesAsync(prefix + ".observer.jsonl", TestContext.Current.CancellationToken)).Length, 1, 10000);
        }
        Assert.True(File.Exists(Path.Combine(destination, "environment.json")));
        Assert.True(Directory.EnumerateFiles(Path.Combine(destination, "sources"), "*", SearchOption.AllDirectories).Any());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(1000)]
    public async Task MultipageHeapReportsFiveQualifiedStagesFromActualThousandPageWorkflow(int pages)
    {
        var result = await Invoke("--multipage-heap", pages.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("multipage-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
        Assert.Equal(pages, row.GetProperty("validatedPages").GetInt32());
        Assert.Equal("I04 multipage Ω 😀", row.GetProperty("documentInfo").GetProperty("title").GetString());
        Assert.Equal(row.GetProperty("inputSha256").GetString(), row.GetProperty("outputSha256").GetString());
        Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup" }, samples.Select(s => s.GetProperty("stage").GetString()));
        Assert.All(samples, sample =>
        {
            Assert.Equal("measured", sample.GetProperty("status").GetString());
            Assert.True(sample.GetProperty("bytes").GetInt64() >= 0);
            Assert.True(sample.GetProperty("probeTicks").GetInt64() >= 0);
            Assert.Equal(3, sample.GetProperty("gcCounts").GetArrayLength());
        });
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(1000)]
    public async Task MultipageWarmRetainsThirtyFiveFreshTenPageWorkflows(int pages)
    {
        var result = await Invoke("--multipage-warm", pages.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        string? hash = null;
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal("multipage-timing", row.GetProperty("recordKind").GetString());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(pages, row.GetProperty("requestedPages").GetInt32());
            Assert.Equal(pages, row.GetProperty("validatedPages").GetInt32());
            Assert.Equal(6, row.GetProperty("operationTimings").GetArrayLength());
            hash ??= row.GetProperty("inputSha256").GetString();
            Assert.Equal(hash, row.GetProperty("inputSha256").GetString());
            Assert.Equal(hash, row.GetProperty("outputSha256").GetString());
            Assert.Equal("I04 multipage Ω 😀", row.GetProperty("documentInfo").GetProperty("title").GetString());
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(1000)]
    public async Task MultipageSingleReportsActualInfoFidelityAndSixPublicWindows(int pages)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.SetDocumentInfo(new PdfDocumentInfo
        {
            Title = "I04 multipage Ω 😀", Author = "Example author", Subject = "Fixed blank-page workflow",
            Keywords = "blank,multipage", Creator = "Measurement fixture", Producer = "Explicit sample value"
        }, TestContext.Current.CancellationToken);
        for (var i = 0; i < pages; i++) builder.AddPage(new PdfPageSize(612, 792));
        using var preflight = new MemoryStream(262144);
        builder.Save(preflight, new PdfSaveOptions { MaxOutputBytes = 262144 }, TestContext.Current.CancellationToken);
        var bytes = preflight.ToArray(); // Independent preflight outside measured process.
        using var independent = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(pages, independent.NumberOfPages);
        Assert.Equal(612, independent.GetPage(pages).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(pages).MediaBox.Bounds.Top);
        Assert.Equal("I04 multipage Ω 😀", independent.Information.Title);
        Assert.Equal("Example author", independent.Information.Author);
        Assert.Equal("Fixed blank-page workflow", independent.Information.Subject);
        Assert.Equal("blank,multipage", independent.Information.Keywords);
        Assert.Equal("Measurement fixture", independent.Information.Creator);
        Assert.Equal("Explicit sample value", independent.Information.Producer);
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        var result = await Invoke("--multipage-single", pages.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("multipage-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal(1, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
        Assert.Equal(pages, row.GetProperty("requestedPages").GetInt32());
        Assert.Equal(pages, row.GetProperty("pageCount").GetInt32());
        Assert.Equal(pages, row.GetProperty("validatedPages").GetInt32());
        Assert.Equal("cold", row.GetProperty("phase").GetString());
        foreach (var field in new[] { "inputSha256", "outputSha256" }) Assert.Equal(sha, row.GetProperty(field).GetString());
        foreach (var field in new[] { "inputBytes", "outputBytes" }) Assert.Equal(bytes.Length, row.GetProperty(field).GetInt32());
        Assert.Equal(262144, row.GetProperty("bufferCapacity").GetInt32());
        Assert.Equal(262144, row.GetProperty("maxInputBytes").GetInt32());
        Assert.Equal(262144, row.GetProperty("maxOutputBytes").GetInt32());
        Assert.Equal("I04 multipage Ω 😀", row.GetProperty("documentInfo").GetProperty("title").GetString());
        var windows = row.GetProperty("operationTimings").EnumerateArray().ToArray();
        Assert.Equal(new[] { "generate-a", "save-a", "open-a", "inspect-a", "generate-b", "save-b" }, windows.Select(w => w.GetProperty("name").GetString()));
        Assert.All(windows, w => Assert.True(w.GetProperty("elapsedTicks").GetInt64() >= 0));
        Assert.Equal(100, row.GetProperty("wholeWorkflow").GetProperty("cpuTickNanoseconds").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TimingWarmRetainsThirtyFiveSameProcessWorkflowsAndSixWindowsEach()
    {
        var result = await Invoke("--timing-warm-letter");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            AssertTimingRecord(json.RootElement, result.Pid, index, index < 5 ? "warmup" : "warm");
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TimingSingleReportsSixPublicWindowsAndActualLiteralWorkflow()
    {
        var result = await Invoke("--timing-single-letter");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.Single(result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(result.Stdout);
        AssertTimingRecord(json.RootElement, result.Pid, 0, "cold");
    }

    private static void AssertTimingRecord(JsonElement record, int pid, int index, string phase)
    {
        Assert.Equal(1, record.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("timing-letter", record.GetProperty("recordKind").GetString());
        Assert.True(record.GetProperty("instrumented").GetBoolean());
        Assert.Equal(pid, record.GetProperty("processId").GetInt32()); Assert.Equal(index, record.GetProperty("sampleIndex").GetInt32());
        Assert.Equal(phase, record.GetProperty("phase").GetString());
        Assert.Equal(TimeSpan.Zero, record.GetProperty("capturedUtc").GetDateTimeOffset().Offset);
        Assert.Equal("10.0.12", record.GetProperty("runtimeVersion").GetString());
        Assert.Contains(record.GetProperty("gcServer").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        Assert.True(record.GetProperty("stopwatchFrequency").GetInt64() > 0);
        Assert.Equal(1, record.GetProperty("pageCount").GetInt32()); Assert.Equal(0, record.GetProperty("pageIndex").GetInt32());
        var box = record.GetProperty("mediaBox");
        Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
        Assert.Equal(612, box.GetProperty("right").GetDouble()); Assert.Equal(792, box.GetProperty("top").GetDouble());
        foreach (var name in new[] { "inputBytes", "outputBytes" }) Assert.Equal(346, record.GetProperty(name).GetInt32());
        foreach (var name in new[] { "inputSha256", "outputSha256" }) Assert.Equal("7DAF58905C774F187DC00774D1BBA81282B2F1C48CA1AABBEE8AAB1E9B8D459E", record.GetProperty(name).GetString());
        Assert.Equal(4096, record.GetProperty("maxInputBytes").GetInt32()); Assert.Equal(4096, record.GetProperty("maxOutputBytes").GetInt32());
        Assert.True(record.GetProperty("leaveOpen").GetBoolean()); Assert.Equal(0, record.GetProperty("scratchBytes").GetInt32());
        var windows = record.GetProperty("operationTimings").EnumerateArray().ToArray();
        Assert.Equal(new[] { "generate-a", "save-a", "open-a", "inspect-a", "generate-b", "save-b" }, windows.Select(w => w.GetProperty("name").GetString()));
        Assert.All(windows, w => Assert.True(w.GetProperty("elapsedTicks").GetInt64() >= 0));
        var whole = record.GetProperty("wholeWorkflow");
        foreach (var name in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) Assert.True(whole.GetProperty(name).GetInt64() >= 0);
        Assert.Equal(100, whole.GetProperty("cpuTickNanoseconds").GetInt32());
        Assert.Equal(3, whole.GetProperty("gcCounts").GetArrayLength());
        Assert.All(whole.GetProperty("gcCounts").EnumerateArray(), c => Assert.True(c.GetInt32() >= 0));
        Assert.True(whole.GetProperty("elapsedTicks").GetInt64() >= windows.Sum(w => w.GetProperty("elapsedTicks").GetInt64()));
        foreach (var name in new[] { "cpu", "allocatedBytes", "gc" }) Assert.Equal("unmeasured", record.GetProperty("perPhaseCounters").GetProperty(name).GetString());
        Assert.False(string.IsNullOrWhiteSpace(record.GetProperty("counterPlacement").GetString()));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task HeapLetterReportsFiveNamedInstrumentedStageEstimates()
    {
        var result = await Invoke("--heap-letter");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        Assert.Single(result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(result.Stdout);
        var record = json.RootElement;
        Assert.Equal(1, record.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("heap-letter", record.GetProperty("recordKind").GetString());
        Assert.True(record.GetProperty("instrumented").GetBoolean());
        Assert.Equal(result.Pid, record.GetProperty("processId").GetInt32());
        Assert.Equal(TimeSpan.Zero, record.GetProperty("capturedUtc").GetDateTimeOffset().Offset);
        Assert.False(string.IsNullOrWhiteSpace(record.GetProperty("runtimeVersion").GetString()));
        Assert.Contains(record.GetProperty("gcServer").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        Assert.True(record.GetProperty("stopwatchFrequency").GetInt64() > 0);
        Assert.Equal(1, record.GetProperty("pageCount").GetInt32());
        Assert.Equal(0, record.GetProperty("pageIndex").GetInt32());
        var box = record.GetProperty("mediaBox");
        Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
        Assert.Equal(612, box.GetProperty("right").GetDouble()); Assert.Equal(792, box.GetProperty("top").GetDouble());
        foreach (var field in new[] { "inputBytes", "outputBytes" }) Assert.InRange(record.GetProperty(field).GetInt64(), 1, 4096);
        foreach (var field in new[] { "inputSha256", "outputSha256" }) Assert.Matches("^[0-9A-F]{64}$", record.GetProperty(field).GetString()!);
        Assert.Equal(4096, record.GetProperty("maxInputBytes").GetInt64()); Assert.Equal(4096, record.GetProperty("maxOutputBytes").GetInt64());
        Assert.True(record.GetProperty("leaveOpen").GetBoolean()); Assert.Equal(0, record.GetProperty("scratchBytes").GetInt64());
        Assert.Equal("GC.GetTotalMemory(false)", record.GetProperty("method").GetString());
        var samples = record.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-builder", "after-save-a", "after-inspect-a", "after-save-b", "after-cleanup" }, samples.Select(s => s.GetProperty("stage").GetString()));
        long previousTimestamp = 0;
        foreach (var sample in samples)
        {
            var status = sample.GetProperty("status").GetString();
            Assert.Contains(status, new[] { "measured", "unavailable" });
            Assert.True(sample.GetProperty("probeTicks").GetInt64() >= 0);
            var timestamp = sample.GetProperty("timestampTicks").GetInt64();
            Assert.True(timestamp >= previousTimestamp);
            previousTimestamp = timestamp;
            if (status == "measured") Assert.True(sample.GetProperty("bytes").GetInt64() >= 0);
            else
            {
                Assert.Equal(JsonValueKind.Null, sample.GetProperty("bytes").ValueKind);
                Assert.False(string.IsNullOrWhiteSpace(sample.GetProperty("reason").GetString()));
            }
        }
        Assert.Equal(samples.All(s => s.GetProperty("status").GetString() == "measured"), record.GetProperty("allMeasurementsCompleted").GetBoolean());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExperimentRefusesNonemptyDestinationWithoutChangingSentinel()
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-measurement-sentinel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        var sentinel = Path.Combine(destination, "preserve.txt");
        await File.WriteAllTextAsync(sentinel, "existing operator evidence", TestContext.Current.CancellationToken);
        var refused = await Invoke("--experiment", destination);
        Assert.Equal(2, refused.ExitCode);
        Assert.Equal("", refused.Stdout);
        Assert.Equal("existing operator evidence", await File.ReadAllTextAsync(sentinel, TestContext.Current.CancellationToken));
        Assert.Single(Directory.EnumerateFileSystemEntries(destination));
        var fileDestination = await Invoke("--experiment", sentinel);
        Assert.Equal(2, fileDestination.ExitCode);
        Assert.Equal("existing operator evidence", await File.ReadAllTextAsync(sentinel, TestContext.Current.CancellationToken));
        var empty = Path.Combine(Path.GetTempPath(), "pdf-measurement-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        var accepted = await Invoke("--experiment", empty);
        Assert.Equal(0, accepted.ExitCode);
        Assert.True(File.Exists(Path.Combine(empty, "manifest.json")));
        output.WriteLine($"Retained sentinel={destination}; accepted empty experiment={empty}");
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExperimentPersistsTenChildrenAllRawRecordsAndMemoryObservations()
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-measurement-contract-" + Guid.NewGuid().ToString("N"));
        output.WriteLine($"Retained experiment directory={destination}");
        var result = await Invoke("--experiment", destination);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "manifest.json"), TestContext.Current.CancellationToken));
        Assert.Equal("complete", manifest.RootElement.GetProperty("status").GetString());
        Assert.Equal(10, manifest.RootElement.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, manifest.RootElement.GetProperty("operationRecords").GetInt32());
        Assert.Equal(150, manifest.RootElement.GetProperty("warmObservations").GetInt32());
        var pids = new HashSet<int>();
        var count = 0;
        for (var childIndex = 0; childIndex < 10; childIndex++)
        {
            var prefix = Path.Combine(destination, $"child-{childIndex:D2}");
            using var status = JsonDocument.Parse(await File.ReadAllTextAsync(prefix + ".status.json", TestContext.Current.CancellationToken));
            var child = status.RootElement;
            Assert.Equal("complete", child.GetProperty("status").GetString());
            Assert.True(child.GetProperty("cleanupComplete").GetBoolean());
            Assert.Equal(0, child.GetProperty("exitCode").GetInt32());
            var pid = child.GetProperty("processId").GetInt32();
            Assert.True(pids.Add(pid));
            Assert.True(child.GetProperty("startupTicks").GetInt64() >= 0);
            Assert.True(child.GetProperty("launchCallTicks").GetInt64() >= 0);
            Assert.True(child.GetProperty("firstRecordArrivalTicks").GetInt64() >= 0);
            var records = await File.ReadAllLinesAsync(prefix + ".stdout.jsonl", TestContext.Current.CancellationToken);
            Assert.Equal(childIndex < 5 ? 1 : 35, records.Length);
            count += records.Length;
            for (var index = 0; index < records.Length; index++)
            {
                using var operation = JsonDocument.Parse(records[index]);
                var row = operation.RootElement;
                Assert.Equal(1, row.GetProperty("schemaVersion").GetInt32());
                Assert.Equal(pid, row.GetProperty("processId").GetInt32());
                Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
                Assert.Equal(childIndex < 5 ? "single" : index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
                Assert.Equal(1, row.GetProperty("pageCount").GetInt32());
                Assert.Equal(612, row.GetProperty("mediaBox").GetProperty("right").GetDouble());
                Assert.Equal(792, row.GetProperty("mediaBox").GetProperty("top").GetDouble());
            }
            var observations = await File.ReadAllLinesAsync(prefix + ".observer.jsonl", TestContext.Current.CancellationToken);
            Assert.InRange(observations.Length, 1, 10000);
            foreach (var line in observations)
            {
                using var sample = JsonDocument.Parse(line);
                Assert.True(sample.RootElement.GetProperty("timestampTicks").GetInt64() >= 0);
                foreach (var counter in new[] { "workingSet", "privateBytes", "peakWorkingSet" })
                {
                    var value = sample.RootElement.GetProperty(counter);
                    Assert.Contains(value.GetProperty("status").GetString(), new[] { "measured", "unavailable" });
                    if (value.GetProperty("status").GetString() == "measured") Assert.True(value.GetProperty("bytes").GetInt64() >= 0);
                    else Assert.Equal(JsonValueKind.Null, value.GetProperty("bytes").ValueKind);
                }
            }
            Assert.True(File.Exists(prefix + ".stderr.txt"));
        }
        Assert.Equal(180, count);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task OptInReadinessReportsActualChildBeforeResult()
    {
        var result = await Invoke(true, "--single-letter");
        Assert.Equal(0, result.ExitCode);
        Assert.Single(result.Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(result.Stderr);
        var ready = json.RootElement;
        Assert.Equal(new[] { "processId", "recordKind", "schemaVersion" }, ready.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(1, ready.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ready", ready.GetProperty("recordKind").GetString());
        Assert.Equal(result.Pid, ready.GetProperty("processId").GetInt32());
        Assert.Single(result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task InvalidArgumentsReturnOnlySafeFailureMetadata()
    {
        foreach (var arguments in new[] { Array.Empty<string>(), new[] { "--unknown-private-marker" }, new[] { "--warm-letter", "--extra-private-marker" } })
        {
            var result = await Invoke(arguments);
            Assert.Equal(2, result.ExitCode);
            Assert.Equal("", result.Stdout);
            Assert.Single(result.Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.StartsWith("{", result.Stderr);
            using var failure = JsonDocument.Parse(result.Stderr);
            var record = failure.RootElement;
            Assert.Equal(new[] { "code", "completedOperations", "failedSampleIndex", "recordKind", "schemaVersion" }, record.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(1, record.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("failure", record.GetProperty("recordKind").GetString());
            Assert.Equal("InvalidArguments", record.GetProperty("code").GetString());
            Assert.Equal(0, record.GetProperty("completedOperations").GetInt32());
            Assert.Equal(JsonValueKind.Null, record.GetProperty("failedSampleIndex").ValueKind);
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task WarmLetterInvocationPreservesAllThirtyFiveOrderedRecords()
    {
        var result = await Invoke("--warm-letter");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var record = json.RootElement;
            Assert.Equal(1, record.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("warm-letter", record.GetProperty("recordKind").GetString());
            Assert.Equal(28, record.EnumerateObject().Count());
            Assert.Equal(TimeSpan.Zero, record.GetProperty("capturedUtc").GetDateTimeOffset().Offset);
            Assert.False(string.IsNullOrWhiteSpace(record.GetProperty("runtimeVersion").GetString()));
            Assert.Contains(record.GetProperty("gcServer").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
            Assert.True(record.GetProperty("stopwatchFrequency").GetInt64() > 0);
            Assert.Equal(result.Pid, record.GetProperty("processId").GetInt32());
            Assert.Equal(index, record.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", record.GetProperty("phase").GetString());
            Assert.Equal(1, record.GetProperty("pageCount").GetInt32());
            Assert.Equal(0, record.GetProperty("pageIndex").GetInt32());
            var box = record.GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
            Assert.Equal(612, box.GetProperty("right").GetDouble()); Assert.Equal(792, box.GetProperty("top").GetDouble());
            foreach (var field in new[] { "inputBytes", "outputBytes" }) Assert.InRange(record.GetProperty(field).GetInt64(), 1, 4096);
            foreach (var field in new[] { "inputSha256", "outputSha256" }) Assert.Matches("^[0-9A-F]{64}$", record.GetProperty(field).GetString()!);
            Assert.Equal(4096, record.GetProperty("maxInputBytes").GetInt64()); Assert.Equal(4096, record.GetProperty("maxOutputBytes").GetInt64());
            Assert.True(record.GetProperty("leaveOpen").GetBoolean()); Assert.Equal(0, record.GetProperty("scratchBytes").GetInt64());
            foreach (var field in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) Assert.True(record.GetProperty(field).GetInt64() >= 0);
            var collections = record.GetProperty("gcCounts").EnumerateArray().ToArray();
            Assert.Equal(3, collections.Length); Assert.All(collections, count => Assert.True(count.GetInt32() >= 0));
            foreach (var field in new[] { "startupTicks", "observer", "managedHeap" }) Assert.Equal(JsonValueKind.Null, record.GetProperty(field).ValueKind);
            Assert.Equal("not-configured", record.GetProperty("isolation").GetString());
        }
    }

    private Task<(int Pid, int ExitCode, string Stdout, string Stderr)> Invoke(params string[] arguments) => Invoke(false, arguments);

    private async Task<(int Pid, int ExitCode, string Stdout, string Stderr)> Invoke(bool readiness, params string[] arguments)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        Assert.NotNull(root);
        var binary = Path.Combine(root.FullName, "tools", "PdfLibrary.Measurements", "bin", "Release", "net10.0", "PdfLibrary.Measurements.dll");
        Assert.True(File.Exists(binary));
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(binary);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        start.Environment.Remove("PDFLIBRARY_MEASUREMENT_READY");
        if (readiness) start.Environment["PDFLIBRARY_MEASUREMENT_READY"] = "1";
        using var child = Process.Start(start)!;
        var pid = child.Id;
        var stdout = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(120));
        try { await child.WaitForExitAsync(watchdog.Token); }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); Assert.True(child.WaitForExit(10000)); }
            output.WriteLine($"Owned child PID={pid}; binary={binary}; watchdog120s; exited={child.HasExited}; exitCode={child.ExitCode}.");
        }
        var result = (pid, child.ExitCode, await stdout, await stderr);
        output.WriteLine(result.Item3);
        output.WriteLine(result.Item4);
        return result;
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task SingleLetterInvocationReturnsActualBoundedWorkflowRecord()
    {
        var result = await Invoke("--single-letter");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        var text = result.Stdout;
        Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(text);
        var record = json.RootElement;
        Assert.True(record.TryGetProperty("schemaVersion", out var schema), "schemaVersion missing from successful collector result.");
        Assert.Equal(1, schema.GetInt32());
        var names = new[] { "schemaVersion", "recordKind", "phase", "sampleIndex", "processId", "capturedUtc", "runtimeVersion", "gcServer", "stopwatchFrequency", "pageCount", "pageIndex", "mediaBox", "inputBytes", "outputBytes", "inputSha256", "outputSha256", "maxInputBytes", "maxOutputBytes", "leaveOpen", "scratchBytes", "elapsedTicks", "cpuTicks", "allocatedBytes", "gcCounts", "startupTicks", "observer", "managedHeap", "isolation" };
        Assert.Equal(names.Order(), record.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("single-letter", record.GetProperty("recordKind").GetString());
        Assert.Equal("single", record.GetProperty("phase").GetString());
        Assert.Equal(0, record.GetProperty("sampleIndex").GetInt32());
        Assert.Equal(result.Pid, record.GetProperty("processId").GetInt32());
        Assert.Equal(TimeSpan.Zero, record.GetProperty("capturedUtc").GetDateTimeOffset().Offset);
        Assert.False(string.IsNullOrWhiteSpace(record.GetProperty("runtimeVersion").GetString()));
        Assert.Contains(record.GetProperty("gcServer").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        Assert.True(record.GetProperty("stopwatchFrequency").GetInt64() > 0);
        Assert.Equal(1, record.GetProperty("pageCount").GetInt32());
        Assert.Equal(0, record.GetProperty("pageIndex").GetInt32());
        var box = record.GetProperty("mediaBox");
        Assert.Equal(new[] { "bottom", "left", "right", "top" }, box.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
        Assert.Equal(612, box.GetProperty("right").GetDouble()); Assert.Equal(792, box.GetProperty("top").GetDouble());
        foreach (var field in new[] { "inputBytes", "outputBytes" }) Assert.InRange(record.GetProperty(field).GetInt64(), 1, 4096);
        foreach (var field in new[] { "inputSha256", "outputSha256" }) Assert.Matches("^[0-9A-F]{64}$", record.GetProperty(field).GetString()!);
        Assert.Equal(4096, record.GetProperty("maxInputBytes").GetInt64()); Assert.Equal(4096, record.GetProperty("maxOutputBytes").GetInt64());
        Assert.True(record.GetProperty("leaveOpen").GetBoolean()); Assert.Equal(0, record.GetProperty("scratchBytes").GetInt64());
        foreach (var field in new[] { "elapsedTicks", "cpuTicks", "allocatedBytes" }) Assert.True(record.GetProperty(field).GetInt64() >= 0);
        var collections = record.GetProperty("gcCounts").EnumerateArray().ToArray();
        Assert.Equal(3, collections.Length); Assert.All(collections, count => Assert.True(count.GetInt32() >= 0));
        foreach (var field in new[] { "startupTicks", "observer", "managedHeap" }) Assert.Equal(JsonValueKind.Null, record.GetProperty(field).ValueKind);
        Assert.Equal("not-configured", record.GetProperty("isolation").GetString());
    }
}
