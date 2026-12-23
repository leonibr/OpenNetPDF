using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class ObjectSummaryFixture : IAsyncLifetime
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "pdf-library-object-summary-source-" + Guid.NewGuid().ToString("N"));
    public async ValueTask InitializeAsync()
    {
        if (R1MeasurementQuarantine.IsActive) return;
        var result = await FlateMeasurementTests.Invoke("--object-experiment", "flate-small", DirectoryPath);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask; // Retain correctness-only producer evidence.
    public string Clone() => FlateSummaryFixture.Clone(DirectoryPath);
}

public sealed class ObjectSummaryTests(ObjectSummaryFixture fixture) : IClassFixture<ObjectSummaryFixture>
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("options")]
    [InlineData("caller-array")]
    [InlineData("runtime-inventory")]
    [InlineData("native-bytes")]
    [InlineData("proof-identity")]
    [InlineData("fixture-review")]
    [InlineData("reader-review")]
    [InlineData("handoff")]
    [InlineData("fixture-author")]
    [InlineData("fixture-manifest")]
    [InlineData("preflight")]
    public async Task RefreshedArchiveHashCannotReplaceRuntimeOrAcceptedProofAnchors(string alteration)
    {
        var directory = fixture.Clone();
        string path;
        if (alteration is "options" or "caller-array")
        {
            path = "child-00.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            if (alteration == "options") row["finiteOptions"]!["MaxIndirectObjects"] = 999999;
            else row["callerRetention"]!["arrayBytes"] = 575;
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        }
        else if (alteration == "runtime-inventory")
        {
            path = "compile-inputs.json";
            var row = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, path)))!;
            row["runtime"]!["frameworkVersion"] = row["runtime"]!["frameworkVersion"]!.GetValue<string>() + "-altered";
            File.WriteAllBytes(Path.Combine(directory, path), JsonSerializer.SerializeToUtf8Bytes(row));
        }
        else if (alteration == "preflight")
        {
            path = "preflight-validation.json";
            var row = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, path)))!;
            row["objectDecodedBytes"] = 188;
            File.WriteAllBytes(Path.Combine(directory, path), JsonSerializer.SerializeToUtf8Bytes(row));
        }
        else
        {
            path = alteration switch
            {
                "native-bytes" => "runtime/System.IO.Compression.Native.dll",
                "proof-identity" => "sources/docs/implementation/evidence/I07-03-runtime-proof-identity.json",
                "reader-review" => "sources/docs/implementation/evidence/I09-reader-review.md",
                "handoff" => "sources/docs/implementation/steps/I09-03-source-handoff.md",
                "fixture-author" => "sources/tests/fixtures/I09/author-measurement.py",
                "fixture-manifest" => "sources/tests/fixtures/I09/measurement-profiles.json",
                _ => "sources/docs/implementation/evidence/I09-measurement-fixture-review.md"
            };
            var original = File.ReadAllBytes(Path.Combine(directory, path));
            if (alteration == "native-bytes") { original[0] ^= 1; File.WriteAllBytes(Path.Combine(directory, path), original); }
            else File.WriteAllBytes(Path.Combine(directory, path), original.Concat(new byte[] { 10 }).ToArray());
        }
        FlateSummaryFixture.Refresh(directory, path);
        await Reject(directory);
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("incomplete")]
    [InlineData("record-kind")]
    [InlineData("input-hash")]
    [InlineData("object-hash")]
    [InlineData("index-hash")]
    [InlineData("private-counter")]
    [InlineData("declared-redecode")]
    [InlineData("chain-policy")]
    [InlineData("decoded-extent")]
    [InlineData("title")]
    [InlineData("entry-count")]
    [InlineData("phase-sum")]
    [InlineData("runtime")]
    public async Task RefreshedCloneMetadataCannotFabricateAdmissibleObjectEvidence(string alteration)
    {
        var directory = fixture.Clone();
        if (alteration == "incomplete")
        {
            var path = Path.Combine(directory, "manifest.json");
            var manifest = JsonNode.Parse(File.ReadAllBytes(path))!;
            manifest["status"] = "incomplete";
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(manifest));
        }
        else
        {
            const string path = "child-00.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            switch (alteration)
            {
                case "record-kind": row["recordKind"] = "ascii-reader-timing"; break;
                case "input-hash": row["inputSha256"] = new string('0', 64); break;
                case "object-hash": row["objectPayloadSha256"] = new string('0', 64); break;
                case "index-hash": row["indexPayloadSha256"] = new string('0', 64); break;
                case "title": row["documentInfo"]!["Title"] = "wrong title"; break;
                case "entry-count": row["indexedEntryCount"] = 999; break;
                case "phase-sum": row["wholeWorkflow"]!["elapsedTicks"] = 0; row["operationTimings"]![0]!["elapsedTicks"] = 1; break;
                case "runtime": row["runtimeVersion"] = "10.0.0"; break;
                case "private-counter": row["actualMemberDecodes"] = 3; break;
                case "declared-redecode": row["declaredDistinctMemberDecodes"] = 2; break;
                case "chain-policy": row["finiteOptions"]!["MaxFilterChainLength"] = 5; break;
                case "decoded-extent": row["objectDecodedBytes"] = 188; break;
            }
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        await Reject(directory);
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ObjectStreamParser.cs")]
    [InlineData("PdfTextReader.cs")]
    public async Task CoherentProducerInventoryOmissionCannotEraseMandatoryObjectSource(string name)
    {
        var directory = fixture.Clone();
        var source = "src/PdfLibrary.Core/" + name;
        var archive = "sources/" + source;
        const string inventoryPath = "compile-inputs.json";
        var inventory = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, inventoryPath)))!;
        var inputs = inventory["projects"]!.AsArray().Single(x => x!["project"]!.GetValue<string>() == "src/PdfLibrary.Core/PdfLibrary.Core.csproj")!["inputs"]!.AsArray();
        inputs.Remove(inputs.Single(x => x!["path"]!.GetValue<string>() == source));
        File.WriteAllBytes(Path.Combine(directory, inventoryPath), JsonSerializer.SerializeToUtf8Bytes(inventory));
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        var files = manifest["files"]!.AsArray();
        files.Remove(files.Single(x => x!["path"]!.GetValue<string>() == archive));
        File.WriteAllBytes(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest));
        File.Delete(Path.Combine(directory, archive));
        FlateSummaryFixture.Refresh(directory, inventoryPath);
        await Reject(directory);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task WorkedWholeStatisticsKeepAdmissibleZeroPhasesAndWarmupsSeparate()
    {
        var directory = fixture.Clone();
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
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(x => x.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        manifest["provenanceKind"] = "synthetic-worked-statistics-not-performance";
        File.WriteAllBytes(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest));
        var result = await FlateMeasurementTests.Invoke("--object-summarize", directory);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        Assert.Equal("synthetic-worked-statistics-not-performance", json.RootElement.GetProperty("provenanceKind").GetString());
        var groups = json.RootElement.GetProperty("groups");
        var cold = groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(3m, cold.GetProperty("median").GetDecimal()); Assert.Equal(5, cold.GetProperty("p95").GetInt64());
        var warm = groups.GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(150, warm.GetProperty("n").GetInt32()); Assert.Equal(75.5m, warm.GetProperty("median").GetDecimal()); Assert.Equal(143, warm.GetProperty("p95").GetInt64());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ReachedHeapProbeMayBeUnavailableOnlyWithItsCollectorReason()
    {
        foreach (var reason in new[] { "ManagedEstimateUnavailable", "OwnerNotCreated" })
        {
            var directory = fixture.Clone();
            const string path = "child-10.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
            var probe = row["heapSamples"]![1]!;
            probe["status"] = "unavailable"; probe["bytes"] = null; probe["reason"] = reason;
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
            FlateSummaryFixture.Refresh(directory, path);
            var result = await FlateMeasurementTests.Invoke("--object-summarize", directory);
            Assert.Equal(reason == "ManagedEstimateUnavailable" ? 0 : 1, result.ExitCode);
            Assert.Equal(reason == "ManagedEstimateUnavailable", File.Exists(Path.Combine(directory, "summary.json")));
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingSummaryIsNeverOverwritten()
    {
        var directory = fixture.Clone();
        var path = Path.Combine(directory, "summary.json");
        var literal = new byte[] { 10, 20, 30 };
        File.WriteAllBytes(path, literal);
        var result = await FlateMeasurementTests.Invoke("--object-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Equal(literal, File.ReadAllBytes(path));
    }

    private static async Task Reject(string directory)
    {
        var result = await FlateMeasurementTests.Invoke("--object-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }
}
