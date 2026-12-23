using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class ExtractionSummaryTests
{
    private static string CloneCorrectness() => FlateSummaryFixture.Clone(Path.Combine(FlateMeasurementTests.Repository(), "docs", "implementation", "evidence", "I12-extraction-correctness-group"));
    private static string Repository => FlateMeasurementTests.Repository();
    private static byte[] Input(string archivePath, string? alteredPath = null)
    {
        const string sourcePrefix = "sources/";
        var path = archivePath.StartsWith(sourcePrefix, StringComparison.Ordinal) ? archivePath[sourcePrefix.Length..] : archivePath;
        var bytes = File.ReadAllBytes(Path.Combine(Repository, path.Replace('/', Path.DirectorySeparatorChar)));
        return path == alteredPath ? bytes.Concat(new byte[] { 0x20 }).ToArray() : bytes;
    }

    private static HashSet<string> CompleteCoreSources() => Directory.EnumerateFiles(Path.Combine(Repository, "src", "PdfLibrary.Core"), "*.cs")
        .Select(path => "src/PdfLibrary.Core/" + Path.GetFileName(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> RetainedProofParts() => Directory.EnumerateFiles(Path.Combine(Repository, "tests", "fixtures", "I12", "extraction-proof-parts"), "*.json")
        .Select(path => "sources/tests/fixtures/I12/extraction-proof-parts/" + Path.GetFileName(path))
        .Append("sources/tests/fixtures/I12/extraction-measurement-profiles-v3.json")
        .ToHashSet(StringComparer.Ordinal);

    [Fact(Skip = R1MeasurementQuarantine.Reason)]
    public void CompleteCoreCompileInventoryAcceptsCuratedSourceSubset()
    {
        var prepared = ExtractionSummary.ValidateFixtureProvenance("simple-short", path => Input(path), CompleteCoreSources(), RetainedProofParts());
        Assert.Equal("simple-short", prepared.Recipe.GetProperty("profile").GetString());
        Assert.Equal(47926, prepared.Input.Length);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason)]
    public void MissingCuratedSourceFromCompleteInventoryIsRejected()
    {
        var sourcePaths = CompleteCoreSources();
        sourcePaths.Remove("src/PdfLibrary.Core/PdfPageText.cs");
        Assert.Throws<InvalidDataException>(() => ExtractionSummary.ValidateFixtureProvenance("simple-short", path => Input(path), sourcePaths, RetainedProofParts()));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason)]
    public void AlteredCuratedSourceBytesAreRejected()
    {
        const string source = "src/PdfLibrary.Core/PdfPageText.cs";
        Assert.Throws<InvalidDataException>(() => ExtractionSummary.ValidateFixtureProvenance("simple-short", path => Input(path, source), CompleteCoreSources(), RetainedProofParts()));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("src/PdfLibrary.Core/PdfTextReader.cs")]
    [InlineData("tools/PdfLibrary.Measurements/ExtractionEvidence.cs")]
    public async Task CoherentSourceOmissionCannotRemoveMandatoryArchiveFloor(string source)
    {
        var directory = CloneCorrectness(); const string inventoryPath = "compile-inputs.json";
        var inventory = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, inventoryPath)))!;
        var project = inventory["projects"]!.AsArray().Single(row => source.StartsWith(row!["project"]!.GetValue<string>()[..row["project"]!.GetValue<string>().LastIndexOf('/')], StringComparison.Ordinal))!;
        var inputs = project["inputs"]!.AsArray(); Assert.True(inputs.Remove(inputs.Single(row => row!["path"]!.GetValue<string>() == source)));
        File.WriteAllText(Path.Combine(directory, inventoryPath), inventory.ToJsonString()); FlateSummaryFixture.Refresh(directory, inventoryPath);
        var manifestPath = Path.Combine(directory, "manifest.json"); var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var files = manifest["files"]!.AsArray(); var archive = "sources/" + source;
        Assert.True(files.Remove(files.Single(row => row!["path"]!.GetValue<string>() == archive))); File.Delete(Path.Combine(directory, archive));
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
                File.WriteAllLines(Path.Combine(directory, path), rows.Select(row => row.ToJsonString(new JsonSerializerOptions { WriteIndented = false })));
                FlateSummaryFixture.Refresh(directory, path);
            }
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("schema")]
    [InlineData("default-open")]
    [InlineData("default-extract")]
    [InlineData("default-search")]
    [InlineData("capacity")]
    [InlineData("private-storage")]
    [InlineData("private-work")]
    [InlineData("private-decode")]
    [InlineData("private-forms")]
    [InlineData("private-reason")]
    [InlineData("host-runtime")]
    [InlineData("host-os")]
    [InlineData("host-gc")]
    [InlineData("digest")]
    [InlineData("reparses")]
    [InlineData("window")]
    [InlineData("heap-gc")]
    [InlineData("heap-reason")]
    public async Task CoherentlyRehashedRowContractViolationRefuses(string mutation)
    {
        var directory = CloneCorrectness();
        var path = mutation.StartsWith("heap-", StringComparison.Ordinal) ? "child-10.stdout.jsonl" : "child-00.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        switch (mutation)
        {
            case "schema": row["schemaVersion"] = 7; break;
            case "default-open": row["openOptions"]!["MaxInputBytes"] = 262143; break;
            case "default-extract": row["extractionOptions"]!["MaxGlyphs"] = 99999; break;
            case "default-search": row["searchOptions"]!["MaxMatches"] = 9999; break;
            case "capacity": row["callerInputCapacity"] = 262144; break;
            case "private-storage": row["actualAccountedStorageBytes"] = 0; break;
            case "private-work": row["exactPrivateWork"] = 0; break;
            case "private-decode": row["exactDecodedLifetimeBytes"] = 0; break;
            case "private-forms": row["exactFormInvocations"] = 0; break;
            case "private-reason": row["privateCounterReason"] = "Measured"; break;
            case "host-runtime": row["runtimeVersion"] = "0.0-invalid"; row["host"]!["runtimeVersion"] = "0.0-invalid"; break;
            case "host-os": row["host"]!["os"] = "wrong-os"; break;
            case "host-gc": row["gcServer"] = true; row["host"]!["gcServer"] = true; break;
            case "digest": row["glyphDigest"] = new string('0', 64); break;
            case "reparses": row["twoReparses"] = false; break;
            case "window": row["operationTimings"]![0]!["name"] = "inspect"; break;
            case "heap-gc": row["heapSamples"]![0]!["gcCounts"]![0] = -1; break;
            case "heap-reason": row["heapSamples"]![0]!["reason"] = "ManagedEstimateUnavailable"; break;
        }
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        File.WriteAllText(directory + "-row-observation.json", JsonSerializer.Serialize(new { mutation, directory, result.ExitCode, result.Stdout, result.Stderr,
            manifestSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, "manifest.json")))) }));
        Assert.Equal(1, result.ExitCode); Assert.Equal("", result.Stdout);
        using var error = JsonDocument.Parse(result.Stderr);
        Assert.Equal("InvalidEvidence", error.RootElement.GetProperty("code").GetString());
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task SyntheticStatisticsExcludeWarmupsAndPreserveZeroCpu()
    {
        var directory = CloneCorrectness(); var warmIndex = 0;
        for (var child = 0; child < 10; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            foreach (var row in rows)
            {
                var ticks = child < 5 ? child + 1 : row["phase"]!.GetValue<string>() == "warmup" ? 1000 : ++warmIndex;
                row["wholeWorkflow"]!["elapsedTicks"] = ticks; row["wholeWorkflow"]!["cpuTicks"] = 0; row["wholeWorkflow"]!["allocatedBytes"] = ticks;
                foreach (var window in row["operationTimings"]!.AsArray()) window!["elapsedTicks"] = 0;
            }
            File.WriteAllLines(Path.Combine(directory, path), rows.Select(row => row.ToJsonString(new JsonSerializerOptions { WriteIndented = false })));
            FlateSummaryFixture.Refresh(directory, path);
        }
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["provenanceKind"] = "synthetic-known-statistics-characterization";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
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
    public async Task ReachedUnavailableHeapProbeIsNotAnEstimate()
    {
        var directory = CloneCorrectness(); const string path = "child-10.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        var sample = row["heapSamples"]![0]!;
        sample["status"] = "unavailable"; sample["bytes"] = null; sample["reason"] = "ManagedEstimateUnavailable";
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var stage = json.RootElement.GetProperty("heap").GetProperty("stages")[0];
        Assert.Equal(1, stage.GetProperty("unavailable").GetInt32());
        Assert.Equal(4, stage.GetProperty("estimates").GetProperty("n").GetInt32());
        Assert.Equal("ManagedEstimateUnavailable", stage.GetProperty("samples")[0].GetProperty("reason").GetString());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingExtractionSummaryIsNeverOverwritten()
    {
        var directory = CloneCorrectness(); var path = Path.Combine(directory, "summary.json");
        var bytes = System.Text.Encoding.UTF8.GetBytes("preserved-existing-summary"); File.WriteAllBytes(path, bytes);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TimingRowCannotClaimHeapMethod()
    {
        var directory = FlateSummaryFixture.Clone(Path.Combine(FlateMeasurementTests.Repository(), "docs", "implementation", "evidence", "I12-extraction-correctness-group"));
        const string path = "child-00.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        row["method"] = "GC.GetTotalMemory(false)";
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        using var error = JsonDocument.Parse(result.Stderr);
        Assert.Equal("InvalidEvidence", error.RootElement.GetProperty("code").GetString());
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("overlap")]
    [InlineData("wrong-profile")]
    [InlineData("data")]
    [InlineData("precision")]
    [InlineData("extra")]
    [InlineData("closed-key")]
    public async Task CoherentlyRehashedPartitionTamperRefusesWithoutSummary(string mutation)
    {
        var original = Path.Combine(FlateMeasurementTests.Repository(), "docs", "implementation", "evidence", "I12-extraction-correctness-group");
        var directory = FlateSummaryFixture.Clone(original);
        const string prefix = "sources/tests/fixtures/I12/";
        const string indexPath = prefix + "extraction-proof-partition-index.json";
        var index = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, indexPath)))!.AsObject();
        var parts = index["parts"]!.AsArray();
        var descriptor = parts.Single(p => p!["profile"]?.GetValue<string>() == "simple-short")!.AsObject();
        var partPath = prefix + descriptor["path"]!.GetValue<string>();
        if (mutation == "missing")
        {
            File.Delete(Path.Combine(directory, partPath));
            var manifest = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, "manifest.json")))!;
            var files = manifest["files"]!.AsArray();
            files.Remove(files.Single(p => p!["path"]!.GetValue<string>() == partPath));
            File.WriteAllText(Path.Combine(directory, "manifest.json"), manifest.ToJsonString());
        }
        else if (mutation == "duplicate") parts.Add(descriptor.DeepClone());
        else if (mutation == "overlap") descriptor["glyphExtent"]!["start"] = 1;
        else if (mutation == "closed-key") index["unapproved"] = true;
        else if (mutation == "extra")
        {
            var extraPath = prefix + "extraction-proof-parts/extra.json";
            File.Copy(Path.Combine(directory, partPath), Path.Combine(directory, extraPath));
            var manifest = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, "manifest.json")))!;
            manifest["files"]!.AsArray().Add(new JsonObject { ["path"] = extraPath, ["bytes"] = new FileInfo(Path.Combine(directory, extraPath)).Length,
                ["sha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, extraPath)))) });
            File.WriteAllText(Path.Combine(directory, "manifest.json"), manifest.ToJsonString());
        }
        else
        {
            var part = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, partPath)))!;
            if (mutation == "wrong-profile") part["profile"] = "identity-short";
            else part["expectedGlyphs"]![0]!["baseline"]![0] = mutation == "precision" ? 40.0000001m : 41m;
            File.WriteAllText(Path.Combine(directory, partPath), part.ToJsonString());
            var bytes = File.ReadAllBytes(Path.Combine(directory, partPath));
            descriptor["bytes"] = bytes.Length;
            descriptor["sha256"] = Convert.ToHexString(SHA256.HashData(bytes));
            FlateSummaryFixture.Refresh(directory, partPath);
        }
        index["partBytesTotal"] = parts.Sum(p => (long)p!["bytes"]!.GetValue<int>());
        File.WriteAllText(Path.Combine(directory, indexPath), index.ToJsonString());
        FlateSummaryFixture.Refresh(directory, indexPath);
        var indexHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, indexPath))));
        for (var child = 0; child < 15; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            foreach (var row in rows) row["fixtureProofIndexSha256"] = indexHash;
            File.WriteAllLines(Path.Combine(directory, path), rows.Select(row => row.ToJsonString(new JsonSerializerOptions { WriteIndented = false })));
            FlateSummaryFixture.Refresh(directory, path);
        }
        const string preflightPath = "preflight-validation.json";
        var preflight = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, preflightPath)))!;
        preflight["fixtureProofIndexSha256"] = indexHash;
        File.WriteAllText(Path.Combine(directory, preflightPath), preflight.ToJsonString());
        FlateSummaryFixture.Refresh(directory, preflightPath);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        File.WriteAllText(directory + "-tamper-observation.json", JsonSerializer.Serialize(new
        {
            scope = "Public strict-summary clone correctness; no owned group or benchmark",
            mutation, directory, command = "--extract-summarize", result.ExitCode, result.Stdout, result.Stderr,
            manifestSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, "manifest.json")))),
            indexSha256 = indexHash,
            expected = "InvalidEvidence/no summary",
            summaryExists = File.Exists(Path.Combine(directory, "summary.json"))
        }, new JsonSerializerOptions { WriteIndented = true }));
        Assert.Equal(1, result.ExitCode); Assert.Equal("", result.Stdout);
        using var error = JsonDocument.Parse(result.Stderr);
        Assert.Equal("InvalidEvidence", error.RootElement.GetProperty("code").GetString());
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CompleteCorrectnessArchiveSummarizesWithoutAnotherOwnedGroup()
    {
        var original = Path.Combine(FlateMeasurementTests.Repository(), "docs", "implementation", "evidence", "I12-extraction-correctness-group");
        var directory = FlateSummaryFixture.Clone(original);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory,"summary.json"),TestContext.Current.CancellationToken));
        var row = summary.RootElement;
        Assert.Equal(8,row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("extraction-summary",row.GetProperty("recordKind").GetString());
        Assert.Equal(150,row.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.False(File.Exists(Path.Combine(original,"summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task IncompleteExtractionArchiveRefusesWithoutCreatingSummary()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-extraction-incomplete-literal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        const string literal = "{\"schemaVersion\":8,\"recordKind\":\"extraction-experiment\",\"status\":\"incomplete\",\"profile\":\"simple-short\"}";
        var path = Path.Combine(directory, "manifest.json");
        await File.WriteAllTextAsync(path, literal, TestContext.Current.CancellationToken);
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var result = await FlateMeasurementTests.Invoke("--extract-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Equal("", result.Stdout);
        using var error = JsonDocument.Parse(result.Stderr);
        Assert.Equal("InvalidEvidence", error.RootElement.GetProperty("code").GetString());
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        Assert.Equal(before, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }
}
