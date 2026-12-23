using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class AsciiSummaryFixture : IAsyncLifetime
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "pdf-library-ascii-summary-source-" + Guid.NewGuid().ToString("N"));
    public async ValueTask InitializeAsync()
    {
        if (R1MeasurementQuarantine.IsActive) return;
        var result = await FlateMeasurementTests.Invoke("--ascii-experiment", "hex-flate-flate-dense", DirectoryPath);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask; //Retained correctness-only producer evidence.
    public string Clone() => FlateSummaryFixture.Clone(DirectoryPath);
}

public sealed class AsciiSummaryTests(AsciiSummaryFixture fixture) : IClassFixture<AsciiSummaryFixture>
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RefreshedHistoricalProofIdentityCannotReplaceAcceptedObservations()
    {
        var directory = fixture.Clone();
        const string prefix = "sources/docs/implementation/evidence/";
        const string proof = prefix + "I07-chain-runtime-proof/";
        const string outputPath = proof + "default-final.json";
        const string receiptsPath = proof + "process-receipts.json";
        const string identityPath = prefix + "I07-03-runtime-proof-identity.json";
        var output = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, outputPath)))!;
        output["observations"]![0]!["suspensions"] = 9;
        File.WriteAllText(Path.Combine(directory, outputPath), output.ToJsonString());
        string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, path))));
        var receipts = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, receiptsPath)))!;
        receipts[0]!["stdoutBytes"] = new FileInfo(Path.Combine(directory, outputPath)).Length;
        receipts[0]!["stdoutSha256"] = Hash(outputPath);
        File.WriteAllText(Path.Combine(directory, receiptsPath), receipts.ToJsonString());
        var identity = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, identityPath)))!;
        foreach (var path in new[] { outputPath, receiptsPath })
        {
            var suffix = "/" + path["sources/".Length..];
            var row = identity["identities"]!.AsArray().Single(item => item!["path"]!.GetValue<string>().Replace('\\', '/').EndsWith(suffix, StringComparison.Ordinal))!;
            row["length"] = new FileInfo(Path.Combine(directory, path)).Length; row["sha256"] = Hash(path);
            FlateSummaryFixture.Refresh(directory, path);
        }
        File.WriteAllText(Path.Combine(directory, identityPath), identity.ToJsonString());
        FlateSummaryFixture.Refresh(directory, identityPath);
        var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CoherentMandatoryCodecOmissionCannotEraseCapturedSourceCoverage()
    {
        var directory = fixture.Clone();
        const string sourcePath = "src/PdfLibrary.Core/Ascii85ContentCursor.cs";
        const string archivePath = "sources/" + sourcePath;
        const string inventoryPath = "compile-inputs.json";
        var inventory = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, inventoryPath)))!;
        var inputs = inventory["projects"]!.AsArray().Single(project => project!["project"]!.GetValue<string>() == "src/PdfLibrary.Core/PdfLibrary.Core.csproj")!["inputs"]!.AsArray();
        inputs.Remove(inputs.Single(item => item!["path"]!.GetValue<string>() == sourcePath));
        File.WriteAllText(Path.Combine(directory, inventoryPath), inventory.ToJsonString());
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        var files = manifest["files"]!.AsArray();
        files.Remove(files.Single(item => item!["path"]!.GetValue<string>() == archivePath));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        File.Delete(Path.Combine(directory, archivePath));
        FlateSummaryFixture.Refresh(directory, inventoryPath);
        var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task LiteralSyntheticWholeStatisticsKeepAdmissibleZeroPhaseWindows()
    {
        var directory = fixture.Clone();
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        manifest["provenanceKind"] = "synthetic-worked-statistics-not-performance";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        for (var child = 0; child < 10; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            for (var index = 0; index < rows.Length; index++)
            {
                var value = child < 5 ? child + 1 : index < 5 ? (child - 5) * 5 + index + 1 : (child - 5) * 30 + index - 5 + 1;
                rows[index]["wholeWorkflow"]!["elapsedTicks"] = value;
                foreach (var window in rows[index]["operationTimings"]!.AsArray()) window!["elapsedTicks"] = 0;
            }
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        Assert.Equal("synthetic-worked-statistics-not-performance", json.RootElement.GetProperty("provenanceKind").GetString());
        var groups = json.RootElement.GetProperty("groups");
        var cold = groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(5, cold.GetProperty("n").GetInt32()); Assert.Equal(3m, cold.GetProperty("median").GetDecimal()); Assert.Equal(5, cold.GetProperty("p95").GetInt64());
        var warm = groups.GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(150, warm.GetProperty("n").GetInt32()); Assert.Equal(75.5m, warm.GetProperty("median").GetDecimal()); Assert.Equal(143, warm.GetProperty("p95").GetInt64());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("incomplete")]
    [InlineData("missing-source")]
    [InlineData("record-kind")]
    [InlineData("stage-output")]
    [InlineData("impossible-phase-sum")]
    [InlineData("input-hash")]
    public async Task StrictSchemaThreeRefusesAlteredClonesWithoutWritingSummary(string alteration)
    {
        var directory = fixture.Clone();
        if (alteration == "incomplete")
        {
            var path = Path.Combine(directory, "manifest.json");
            var manifest = JsonNode.Parse(File.ReadAllBytes(path))!; manifest["status"] = "incomplete"; File.WriteAllText(path, manifest.ToJsonString());
        }
        else if (alteration == "missing-source") File.Delete(Path.Combine(directory, "sources/tools/PdfLibrary.Measurements/AsciiPreflight.cs"));
        else
        {
            const string path = "child-00.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            switch (alteration)
            {
                case "record-kind": row["recordKind"] = "flate-reader-timing"; break;
                case "stage-output": row["contentAccounting"]!["stageOutputs"]![0] = 85; break;
                case "impossible-phase-sum": row["wholeWorkflow"]!["elapsedTicks"] = 0; row["operationTimings"]![0]!["elapsedTicks"] = 1; break;
                case "input-hash": row["inputSha256"] = new string('0', 64); break;
            }
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingSummaryRemainsByteIdenticalOnRefusal()
    {
        var directory = fixture.Clone();
        var expected = new byte[] { 10, 20, 30, 40 };
        var path = Path.Combine(directory, "summary.json"); await File.WriteAllBytesAsync(path, expected, TestContext.Current.CancellationToken);
        var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }
}

public sealed class AsciiRefusalSummaryTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RefusedOwnerStagesStayUnavailableWhileReachedEstimateFailureIsValid()
    {
        var source = Path.Combine(Path.GetTempPath(), "pdf-library-ascii-refusal-summary-" + Guid.NewGuid().ToString("N"));
        var capture = await FlateMeasurementTests.Invoke("--ascii-experiment", "intermediate-limit", source);
        Assert.Equal(0, capture.ExitCode); Assert.Equal("", capture.Stderr);
        var legitimate = FlateSummaryFixture.Clone(source);
        ChangeProbe(legitimate, 0, "unavailable", null, "ManagedEstimateUnavailable");
        var accepted = await FlateMeasurementTests.Invoke("--ascii-summarize", legitimate);
        Assert.Equal(0, accepted.ExitCode); Assert.Equal("", accepted.Stderr);
        for (var stage = 1; stage <= 3; stage++)
        {
            var directory = FlateSummaryFixture.Clone(source);
            ChangeProbe(directory, stage, "measured", 0, null);
            var result = await FlateMeasurementTests.Invoke("--ascii-summarize", directory);
            Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        }
    }

    private static void ChangeProbe(string directory, int stage, string status, long? bytes, string? reason)
    {
        const string path = "child-10.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        var sample = row["heapSamples"]![stage]!;
        sample["status"] = status; sample["bytes"] = bytes; sample["reason"] = reason;
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
    }
}
