using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class FlateSummaryFixture : IAsyncLifetime
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "pdf-library-flate-summary-source-" + Guid.NewGuid().ToString("N"));
    public async ValueTask InitializeAsync()
    {
        if (R1MeasurementQuarantine.IsActive) return;
        var result = await FlateMeasurementTests.Invoke("--flate-experiment", "png-mixed-dense", DirectoryPath);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask; //Retained bounded correctness evidence, never performance capture.

    public string Clone() => Clone(DirectoryPath);

    internal static string Clone(string source)
    {
        var destination = Path.Combine(Path.GetTempPath(), "pdf-library-flate-summary-fixture-" + Guid.NewGuid().ToString("N"));
        var manifest = JsonNode.Parse(File.ReadAllBytes(Path.Combine(source, "manifest.json")))!.AsObject();
        foreach (var entry in manifest["files"]!.AsArray())
        {
            var path = entry!["path"]!.GetValue<string>();
            var target = Path.Combine(destination, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(source, path), target, overwrite: false);
        }
        File.WriteAllText(Path.Combine(destination, "manifest.json"), manifest.ToJsonString());
        return destination;
    }

    internal static void Refresh(string directory, string path)
    {
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!.AsObject();
        var bytes = File.ReadAllBytes(Path.Combine(directory, path));
        var entry = manifest["files"]!.AsArray().Single(x => x!["path"]!.GetValue<string>() == path)!;
        entry["bytes"] = bytes.Length; entry["sha256"] = Convert.ToHexString(SHA256.HashData(bytes));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
    }
}

public sealed class FlateRefusalSummaryTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RefusedOpenCannotClaimMeasuredOwnerHeapStages()
    {
        var source = Path.Combine(Path.GetTempPath(), "pdf-library-flate-refusal-guard-" + Guid.NewGuid().ToString("N"));
        var captured = await FlateMeasurementTests.Invoke("--flate-experiment", "expansion-limit", source);
        Assert.Equal(0, captured.ExitCode); Assert.Equal("", captured.Stderr);
        var valid = await FlateMeasurementTests.Invoke("--flate-summarize", source);
        Assert.Equal(0, valid.ExitCode); Assert.Equal("", valid.Stderr);
        for (var stage = 1; stage <= 3; stage++)
        {
            var directory = FlateSummaryFixture.Clone(source);
            const string path = "child-10.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            var sample = row["heapSamples"]![stage]!;
            sample["status"] = "measured"; sample["bytes"] = 0; sample["reason"] = null;
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
            FlateSummaryFixture.Refresh(directory, path);
            var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
            Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        }
    }
}

public sealed class FlateSummaryTests(FlateSummaryFixture fixture) : IClassFixture<FlateSummaryFixture>
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("incomplete")]
    [InlineData("omitted-source")]
    [InlineData("record-kind")]
    [InlineData("raw-hash")]
    public async Task InvalidRetainedEvidenceRefusesWithoutCreatingSummary(string alteration)
    {
        var directory = fixture.Clone();
        var manifestPath = Path.Combine(directory, "manifest.json");
        if (alteration is "incomplete" or "omitted-source")
        {
            var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
            if (alteration == "incomplete") manifest["status"] = "incomplete";
            else
            {
                var entries = manifest["files"]!.AsArray();
                var omitted = entries.Single(item => item!["path"]!.GetValue<string>() == "sources/src/PdfLibrary.Core/FlateContentCursor.cs");
                entries.Remove(omitted);
            }
            File.WriteAllText(manifestPath, manifest.ToJsonString());
        }
        else
        {
            const string path = "child-00.stdout.jsonl";
            var lines = File.ReadAllLines(Path.Combine(directory, path));
            var row = JsonNode.Parse(lines[0])!;
            row["recordKind"] = "flate-timing"; //A generated workflow cannot substitute for this reader workflow.
            lines[0] = row.ToJsonString(); File.WriteAllLines(Path.Combine(directory, path), lines);
            if (alteration == "record-kind") FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingSummaryBytesArePreservedOnRefusal()
    {
        var directory = fixture.Clone();
        var path = Path.Combine(directory, "summary.json");
        byte[] sentinel = [0, 255, 65, 10]; File.WriteAllBytes(path, sentinel);
        var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.Equal(sentinel, File.ReadAllBytes(path));
    }
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("runtime-binary")]
    [InlineData("runtime-version")]
    public async Task RuntimeAnchorMismatchRefusesEvenWithUpdatedManifestIdentity(string alteration)
    {
        var directory = fixture.Clone();
        var path = alteration == "runtime-binary" ? "runtime/System.IO.Compression.Native.dll" : "compile-inputs.json";
        var target = Path.Combine(directory, path);
        if (alteration == "runtime-binary")
        {
            var bytes = File.ReadAllBytes(target); bytes[^1] ^= 1; File.WriteAllBytes(target, bytes);
        }
        else
        {
            var inventory = JsonNode.Parse(File.ReadAllBytes(target))!;
            inventory["runtime"]!["frameworkVersion"] = "10.0.999";
            File.WriteAllText(target, inventory.ToJsonString());
        }
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ImpossibleNonoverlappingPhaseSumRefusesEvenWithUpdatedRawIdentity()
    {
        var directory = fixture.Clone();
        var path = "child-00.stdout.jsonl";
        var lines = File.ReadAllLines(Path.Combine(directory, path));
        var row = JsonNode.Parse(lines[0])!.AsObject();
        row["operationTimings"]![0]!["elapsedTicks"] = row["wholeWorkflow"]!["elapsedTicks"]!.GetValue<long>() + 1;
        lines[0] = row.ToJsonString(); File.WriteAllLines(Path.Combine(directory, path), lines);
        FlateSummaryFixture.Refresh(directory, path);
        var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task StrictSummaryReportsIndependentWorkedMedianAndNearestRankWithoutPooling()
    {
        var directory = fixture.Clone();
        //Synthetic timing vectors preserve actual public fixture/source/owner metadata.
        //Cold1..5, warmup1..25 and warm1..150 have literal independent statistics.
        var sequence = new Dictionary<string, int> { ["cold"] = 0, ["warmup"] = 0, ["warm"] = 0 };
        for (var child = 0; child < 10; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path));
            for (var index = 0; index < rows.Length; index++)
            {
                var row = JsonNode.Parse(rows[index])!.AsObject();
                var value = ++sequence[row["phase"]!.GetValue<string>()];
                row["wholeWorkflow"]!["elapsedTicks"] = value;
                row["wholeWorkflow"]!["cpuTicks"] = value * 2;
                row["wholeWorkflow"]!["allocatedBytes"] = 1000 + value;
                //Synthetic phase zeros are admissible at counter granularity; no measured cost claim.
                foreach (var window in row["operationTimings"]!.AsArray()) window!["elapsedTicks"] = 0;
                rows[index] = row.ToJsonString();
            }
            File.WriteAllLines(Path.Combine(directory, path), rows);
            FlateSummaryFixture.Refresh(directory, path);
        }
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!.AsObject();
        manifest["provenanceKind"] = "self-authored-statistics-fixture-with-retained-public-workflow-metadata";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var result = await FlateMeasurementTests.Invoke("--flate-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        var groups = summary.RootElement.GetProperty("groups");
        var warm = groups.GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(150, warm.GetProperty("n").GetInt32());
        Assert.Equal(75.5m, warm.GetProperty("median").GetDecimal());
        Assert.Equal(143, warm.GetProperty("p95").GetInt32());
        var cold = groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(3, cold.GetProperty("median").GetInt32()); Assert.Equal(5, cold.GetProperty("p95").GetInt32());
        Assert.Equal(2, summary.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("png-mixed-dense", summary.RootElement.GetProperty("workload").GetString());
    }
}
