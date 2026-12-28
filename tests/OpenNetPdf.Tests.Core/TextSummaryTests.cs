using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TextSummaryFixture : IAsyncLifetime
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "pdf-library-text-summary-source-" + Guid.NewGuid().ToString("N"));
    public async ValueTask InitializeAsync()
    {
        if (R1MeasurementQuarantine.IsActive) return;
        var result = await FlateMeasurementTests.Invoke("--text-experiment", "short-none", DirectoryPath);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public string Clone() => FlateSummaryFixture.Clone(DirectoryPath);
}

public sealed class TextSummaryTests(TextSummaryFixture fixture) : IClassFixture<TextSummaryFixture>
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("childIndex")]
    [InlineData("cleanupComplete")]
    [InlineData("ready")]
    [InlineData("raw")]
    public async Task OwnedInstanceIdentityStillRejectsContradictoryArtifacts(string field)
    {
        var directory = fixture.Clone();
        if (field is "childIndex" or "cleanupComplete")
        {
            const string path = "child-06.status.json";
            var status = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            if (field == "childIndex") status[field] = 5;
            else status[field] = false;
            File.WriteAllText(Path.Combine(directory, path), status.ToJsonString());
            var manifestPath = Path.Combine(directory, "manifest.json");
            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
            manifest["children"]![6] = status.DeepClone();
            File.WriteAllText(manifestPath, manifest.ToJsonString());
            FlateSummaryFixture.Refresh(directory, path);
        }
        else
        {
            var path = field == "ready" ? "child-06.stderr.txt" : "child-06.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            rows[0]["processId"] = 0;
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task SequentialWarmInstancesMayReuseAPidWithoutCombiningStatistics()
    {
        var directory = fixture.Clone();
        var first = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "child-05.status.json")))!;
        var reusedPid = first["processId"]!.GetValue<int>();
        const string statusPath = "child-06.status.json";
        var status = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, statusPath)))!;
        status["processId"] = reusedPid;
        File.WriteAllText(Path.Combine(directory, statusPath), status.ToJsonString());
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["children"]![6] = status.DeepClone();
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        FlateSummaryFixture.Refresh(directory, statusPath);
        foreach (var path in new[] { "child-06.stderr.txt", "child-06.stdout.jsonl" })
        {
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            foreach (var row in rows) row["processId"] = reusedPid;
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode);
        using var summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "summary.json")));
        var processes = summary.RootElement.GetProperty("groups").GetProperty("warmProcesses");
        Assert.Equal(5, processes.GetArrayLength());
        foreach (var process in processes.EnumerateArray())
            Assert.Equal(30, process.GetProperty("counters").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CoherentOwnedChildTupleCannotUseAnImpossibleProcessId(int processId)
    {
        var directory = fixture.Clone();
        const string statusPath = "child-00.status.json";
        var status = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, statusPath)))!;
        Assert.True(status["processId"]!.GetValue<int>() > 0);
        status["processId"] = processId;
        File.WriteAllText(Path.Combine(directory, statusPath), status.ToJsonString());
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["children"]![0] = status.DeepClone();
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        FlateSummaryFixture.Refresh(directory, statusPath);
        foreach (var path in new[] { "child-00.stderr.txt", "child-00.stdout.jsonl" })
        {
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            foreach (var row in rows) row["processId"] = processId;
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("sources/tests/fixtures/I11/text-measurement-profiles.json")]
    [InlineData("sources/tests/fixtures/I11/text-measurement-proof.json")]
    [InlineData("sources/tests/fixtures/I11/ABeeZee-Regular.ttf")]
    [InlineData("sources/tests/fixtures/I11/OFL.txt")]
    [InlineData("sources/tests/fixtures/I11/text-measurement-short-none.pdf")]
    [InlineData("sources/docs/architecture/decisions/I11-measurement-and-web-contract.md")]
    [InlineData("sources/docs/implementation/evidence/I11-04-preparation-binding-review.md")]
    [InlineData("runtime/System.IO.Compression.dll")]
    public async Task RefreshedArchiveHashesCannotAuthorizeChangedTrustedInputs(string path)
    {
        var directory = fixture.Clone();
        var bytes = File.ReadAllBytes(Path.Combine(directory, path));
        bytes[^1] ^= 1;
        File.WriteAllBytes(Path.Combine(directory, path), bytes);
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("src/OpenNetPdf/TrueTypeValidation.cs")]
    [InlineData("tools/OpenNetPdf.Tools.Measurements/TextEvidence.cs")]
    public async Task CoherentCompileInventoryOmissionCannotRemoveCurrentMandatorySources(string source)
    {
        var directory = fixture.Clone();
        const string inventoryPath = "compile-inputs.json";
        var inventory = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, inventoryPath)))!;
        var project = inventory["projects"]!.AsArray().Single(row => source.StartsWith(row!["project"]!.GetValue<string>()[..row["project"]!.GetValue<string>().LastIndexOf('/')], StringComparison.Ordinal))!;
        var inputs = project["inputs"]!.AsArray();
        Assert.True(inputs.Remove(inputs.Single(row => row!["path"]!.GetValue<string>() == source)));
        File.WriteAllText(Path.Combine(directory, inventoryPath), inventory.ToJsonString());
        FlateSummaryFixture.Refresh(directory, inventoryPath);
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var files = manifest["files"]!.AsArray();
        var archive = "sources/" + source;
        Assert.True(files.Remove(files.Single(row => row!["path"]!.GetValue<string>() == archive)));
        File.Delete(Path.Combine(directory, archive));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        if (source.StartsWith("tools/", StringComparison.Ordinal))
            for (var child = 0; child < 15; child++)
            {
                var path = $"child-{child:D2}.stdout.jsonl";
                var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
                foreach (var row in rows)
                {
                    var reporters = row["reportingTool"]!["sourceIdentities"]!.AsArray();
                    Assert.True(reporters.Remove(reporters.Single(item => item!["path"]!.GetValue<string>() == source)));
                }
                File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
                FlateSummaryFixture.Refresh(directory, path);
            }
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task SyntheticKnownStatisticsExcludeWarmupsAndRetainZeroCpuDeltas()
    {
        var directory = fixture.Clone();
        var warmIndex = 0;
        for (var child = 0; child < 10; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            foreach (var row in rows)
            {
                var ticks = child < 5 ? child + 1 : row["phase"]!.GetValue<string>() == "warmup" ? 1000 : ++warmIndex;
                var whole = row["wholeWorkflow"]!;
                whole["elapsedTicks"] = ticks; whole["cpuTicks"] = 0; whole["allocatedBytes"] = ticks;
                foreach (var window in row["operationTimings"]!.AsArray()) window!["elapsedTicks"] = 0;
            }
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["provenanceKind"] = "synthetic-known-statistics-characterization";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var groups = json.RootElement.GetProperty("groups");
        var warm = groups.GetProperty("warm").GetProperty("wholeWorkflow");
        Assert.Equal(150, warm.GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(75.5m, warm.GetProperty("elapsedTicks").GetProperty("median").GetDecimal());
        Assert.Equal(143, warm.GetProperty("elapsedTicks").GetProperty("p95").GetInt64());
        Assert.Equal(150, warm.GetProperty("unresolvedZeroCpuDeltas").GetInt32());
        Assert.Equal(3, groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("median").GetDecimal());
        Assert.Equal(5, groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("p95").GetInt64());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ReachedHeapUnavailableEstimateRetainsItsActualUnavailableReason()
    {
        var directory = fixture.Clone();
        const string path = "child-10.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        var sample = row["heapSamples"]![0]!;
        sample["status"] = "unavailable"; sample["bytes"] = null; sample["reason"] = "ManagedEstimateUnavailable";
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var stage = json.RootElement.GetProperty("heap").GetProperty("stages")[0];
        Assert.Equal(1, stage.GetProperty("unavailable").GetInt32());
        Assert.Equal(0, stage.GetProperty("notApplicable").GetInt32());
        Assert.Equal(4, stage.GetProperty("estimates").GetProperty("n").GetInt32());
        Assert.Equal("ManagedEstimateUnavailable", stage.GetProperty("samples")[0].GetProperty("reason").GetString());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingSummaryIsNeverOverwritten()
    {
        var directory = fixture.Clone();
        var path = Path.Combine(directory, "summary.json");
        var original = System.Text.Encoding.UTF8.GetBytes("preserved-existing-summary");
        File.WriteAllBytes(path, original);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("register-only", 15)]
    [InlineData("short-none", 25)]
    [InlineData("short-flate", 25)]
    [InlineData("latin95-none", 25)]
    [InlineData("latin95-flate", 25)]
    [InlineData("long4096-none", 25)]
    [InlineData("long4096-flate", 25)]
    public async Task EveryFixedWriterRecipeSummarizesItsApplicableWorkflow(string profile, int heapPositions)
    {
        var directory = profile == "short-none" ? fixture.Clone() : Path.Combine(Path.GetTempPath(), "pdf-library-text-summary-profile-" + Guid.NewGuid().ToString("N"));
        if (profile != "short-none")
        {
            var capture = await FlateMeasurementTests.Invoke("--text-experiment", profile, directory);
            Assert.Equal(0, capture.ExitCode); Assert.Equal("", capture.Stderr);
        }
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var row = json.RootElement;
        Assert.Equal(profile, row.GetProperty("textProfile").GetProperty("profile").GetString());
        Assert.Equal(150, row.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(heapPositions, row.GetProperty("heap").GetProperty("stages").EnumerateArray()
            .Sum(stage => stage.GetProperty("estimates").GetProperty("n").GetInt32() + stage.GetProperty("unavailable").GetInt32()));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("schema")]
    [InlineData("kind")]
    [InlineData("profile")]
    [InlineData("manifest")]
    [InlineData("proof")]
    [InlineData("font-bytes")]
    [InlineData("font-hash")]
    [InlineData("output-bytes")]
    [InlineData("output-hash")]
    [InlineData("text-domain")]
    [InlineData("cid-domain")]
    [InlineData("extraction-domain")]
    [InlineData("compression")]
    [InlineData("page-box")]
    [InlineData("position")]
    [InlineData("font-size")]
    [InlineData("fontfile")]
    [InlineData("cid-map")]
    [InlineData("cmap")]
    [InlineData("used-fonts")]
    [InlineData("commands")]
    [InlineData("build-default")]
    [InlineData("font-default")]
    [InlineData("save-cap")]
    [InlineData("actual-storage")]
    [InlineData("private-work")]
    [InlineData("private-reason")]
    [InlineData("caller-capacity")]
    [InlineData("caller-growth")]
    [InlineData("window")]
    [InlineData("negative-time")]
    [InlineData("whole-time")]
    [InlineData("negative-cpu")]
    [InlineData("negative-allocation")]
    [InlineData("runtime")]
    [InlineData("host-architecture")]
    [InlineData("reporter-binary")]
    [InlineData("reporter-source")]
    [InlineData("timing-heap")]
    [InlineData("heap-timing")]
    [InlineData("heap-reason")]
    public async Task CoherentlyRehashedRowsCannotChangeTheClosedRecipeOrCounterSemantics(string alteration)
    {
        var directory = fixture.Clone();
        var path = alteration.StartsWith("heap-", StringComparison.Ordinal) ? "child-10.stdout.jsonl" : "child-00.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        switch (alteration)
        {
            case "schema": row["schemaVersion"] = 6; break;
            case "kind": row["recordKind"] = "revision-reader-timing"; break;
            case "profile": row["profile"] = "short-flate"; break;
            case "manifest": row["fixtureManifestSha256"] = new string('0', 64); break;
            case "proof": row["fixtureProofSha256"] = new string('0', 64); break;
            case "font-bytes": row["fontBytes"] = 46015; break;
            case "font-hash": row["fontSha256"] = new string('0', 64); break;
            case "output-bytes": row["outputBytes"] = 49659; break;
            case "output-hash": row["outputSha256"] = new string('0', 64); break;
            case "text-domain": row["textUtf16BeSha256"] = new string('0', 64); break;
            case "cid-domain": row["cidSha256"] = new string('0', 64); break;
            case "extraction-domain": row["expectedExtractedTextSha256"] = new string('0', 64); break;
            case "compression": row["compression"] = "Flate"; break;
            case "page-box": row["pageBox"]![2] = 100; break;
            case "position": row["x"] = 41; break;
            case "font-size": row["fontSize"] = 9; break;
            case "fontfile": row["fontFile2Bytes"] = 65536; break;
            case "cid-map": row["cidMapBytes"] = 190; break;
            case "cmap": row["toUnicodeBytes"] = 1644; break;
            case "used-fonts": row["declaredUsedFonts"] = 0; break;
            case "commands": row["declaredCommandCount"] = 2; break;
            case "build-default": row["buildOptions"]!["maxWorkPerOperation"] = 1; break;
            case "font-default": row["fontOptions"]!["leaveOpen"] = false; break;
            case "save-cap": row["saveOptions"]!["maxOutputBytes"] = 262145; break;
            case "actual-storage": row["actualAccountedStorageBytes"] = 0; break;
            case "private-work": row["exactPrivateWork"] = 0; break;
            case "private-reason": row["privateCounterReason"] = "measured"; break;
            case "caller-capacity": row["callerRetention"]!["outputCapacity"] = 262145; break;
            case "caller-growth": row["callerRetention"]!["outputMayGrow"] = true; break;
            case "window": row["operationTimings"]![0]!["name"] = "open"; break;
            case "negative-time": row["operationTimings"]![0]!["elapsedTicks"] = -1; break;
            case "whole-time": row["wholeWorkflow"]!["elapsedTicks"] = 0; break;
            case "negative-cpu": row["wholeWorkflow"]!["cpuTicks"] = -1; break;
            case "negative-allocation": row["wholeWorkflow"]!["allocatedBytes"] = -1; break;
            case "runtime": row["runtimeVersion"] = "0.0-invalid"; row["host"]!["runtimeVersion"] = "0.0-invalid"; break;
            case "host-architecture": row["host"]!["architecture"] = "invalid"; break;
            case "reporter-binary": row["reportingTool"]!["assemblyFile"]!["sha256"] = new string('0', 64); break;
            case "reporter-source": row["reportingTool"]!["sourceIdentities"]![0]!["sha256"] = new string('0', 64); break;
            case "timing-heap": row["heapSamples"] = new JsonArray(); break;
            case "heap-timing": row["wholeWorkflow"] = new JsonObject(); break;
            case "heap-reason": row["heapSamples"]![0]!["status"] = "unavailable"; row["heapSamples"]![0]!["bytes"] = null; row["heapSamples"]![0]!["reason"] = "OwnerNotCreated"; break;
            default: throw new ArgumentOutOfRangeException(nameof(alteration));
        }
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RecordedAfterHostCannotClaimADifferentRuntimeForTheCompletedGroup()
    {
        var directory = fixture.Clone();
        var path = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(path))!;
        manifest["after"]!["runtimeVersion"] = "0.0-invalid";
        File.WriteAllText(path, manifest.ToJsonString());
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CoherentlyRehashedChildHostCannotDisagreeWithItsRuntime()
    {
        var directory = fixture.Clone();
        const string path = "child-00.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        row["host"]!["runtimeVersion"] = "0.0-invalid";
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RegistrationOnlySummarySeparatesNotApplicableSlotsFromUnavailableReachedProbes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-text-registration-summary-" + Guid.NewGuid().ToString("N"));
        var capture = await FlateMeasurementTests.Invoke("--text-experiment", "register-only", directory);
        Assert.Equal(0, capture.ExitCode); Assert.Equal("", capture.Stderr);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        foreach (var stage in json.RootElement.GetProperty("heap").GetProperty("stages").EnumerateArray().Skip(2).Take(2))
        {
            Assert.Equal(0, stage.GetProperty("unavailable").GetInt32());
            Assert.Equal(5, stage.GetProperty("notApplicable").GetInt32());
            Assert.Equal("RegistrationOnly", stage.GetProperty("notApplicableReason").GetString());
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CoherentlyRehashedHeapRecordCannotClaimNegativeCollectionCount()
    {
        var directory = fixture.Clone();
        const string path = "child-10.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        row["heapSamples"]![0]!["gcCounts"]![0] = -1;
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task PublicTextSummaryUsesArchivedWriterWindowsAndExcludesWarmups()
    {
        var directory = fixture.Clone();
        var result = await FlateMeasurementTests.Invoke("--text-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        var row = json.RootElement;
        Assert.Equal(7, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("text-summary", row.GetProperty("recordKind").GetString());
        Assert.Equal(150, row.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(5, row.GetProperty("groups").GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.True(row.GetProperty("groups").GetProperty("warmupExcludedFromSteadyState").GetBoolean());
        Assert.Equal("short-none", row.GetProperty("textProfile").GetProperty("profile").GetString());
    }
}
