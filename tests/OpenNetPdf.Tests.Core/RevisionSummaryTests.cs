using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class RevisionSummaryFixture : IAsyncLifetime
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "pdf-library-revision-summary-source-" + Guid.NewGuid().ToString("N"));
    public async ValueTask InitializeAsync()
    {
        if (R1MeasurementQuarantine.IsActive) return;
        var result = await FlateMeasurementTests.Invoke("--revision-experiment", "hybrid-deep", DirectoryPath);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public string Clone() => FlateSummaryFixture.Clone(DirectoryPath);
}

public sealed class RevisionSummaryTests(RevisionSummaryFixture fixture) : IClassFixture<RevisionSummaryFixture>
{
    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ordinary-small", 1, 0, 5, 5, 0)]
    [InlineData("revision-small", 2, 0, 7, 5, 0)]
    [InlineData("hybrid-small", 2, 1, 11, 7, 104)]
    [InlineData("ordinary-deep", 1, 0, 5, 5, 0)]
    [InlineData("revision-deep", 32, 0, 67, 5, 0)]
    [InlineData("hybrid-deep", 32, 31, 191, 7, 734)]
    public async Task SixFixedProfilesSummarizeTheirEquivalentValuesWithDistinctDeclaredStructure(string profile, int primary, int supplemental, int examined, int effective, int lifetime)
    {
        var directory = profile == "hybrid-deep" ? fixture.Clone() : Path.Combine(Path.GetTempPath(), "pdf-library-revision-summary-profile-" + Guid.NewGuid().ToString("N"));
        if (profile != "hybrid-deep")
        {
            var capture = await FlateMeasurementTests.Invoke("--revision-experiment", profile, directory);
            Assert.Equal(0, capture.ExitCode); Assert.Equal("", capture.Stderr);
        }
        var result = await FlateMeasurementTests.Invoke("--revision-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var row = json.RootElement;
        Assert.Equal(profile, row.GetProperty("workload").GetString());
        var declaration = row.GetProperty("revisionProfile");
        Assert.Equal(primary, declaration.GetProperty("declaredPrimarySectionCount").GetInt32());
        Assert.Equal(supplemental, declaration.GetProperty("declaredSupplementalSectionCount").GetInt32());
        Assert.Equal(examined, declaration.GetProperty("declaredExaminedEntryCount").GetInt32());
        Assert.Equal(effective, declaration.GetProperty("declaredEffectiveEntryCount").GetInt32());
        Assert.Equal(lifetime, declaration.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.Equal(0, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("schema")]
    [InlineData("record-kind")]
    [InlineData("profile")]
    [InlineData("projection")]
    [InlineData("section-origin")]
    [InlineData("section-order")]
    [InlineData("section-pointer")]
    [InlineData("section-eof")]
    [InlineData("section-stage")]
    [InlineData("section-extra")]
    [InlineData("effective-map")]
    [InlineData("latest-root")]
    [InlineData("member-hash")]
    [InlineData("member-container")]
    [InlineData("physical-count")]
    [InlineData("lifetime")]
    [InlineData("private-counter")]
    [InlineData("square-content")]
    [InlineData("title")]
    [InlineData("policy")]
    [InlineData("caller-array")]
    [InlineData("phase-sum")]
    public async Task RefreshedRecordHashesCannotFabricateCompactSectionClosureOrMeasurementSemantics(string alteration)
    {
        var directory = fixture.Clone(); const string path = "child-00.stdout.jsonl";
        var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!;
        switch (alteration)
        {
            case "schema": row["schemaVersion"] = 5; break;
            case "record-kind": row["recordKind"] = "object-reader-timing"; break;
            case "profile": row["profile"] = "hybrid-small"; break;
            case "projection": row["profileProjection"] = "full"; break;
            case "section-origin": row["sectionsOldestFirst"]![1]!["origin"] = 0; break;
            case "section-order": var sections = row["sectionsOldestFirst"]!.AsArray(); var first = sections[0]!.DeepClone(); sections[0] = sections[1]!.DeepClone(); sections[1] = first; break;
            case "section-pointer": row["sectionsOldestFirst"]![2]!["previous"] = 0; break;
            case "section-eof": row["sectionsOldestFirst"]![1]!["containingEofPosition"] = 0; break;
            case "section-stage": row["sectionsOldestFirst"]![1]!["stageOutputs"] = new JsonArray(21); break;
            case "section-extra": row["sectionsOldestFirst"]![1]!["previous"] = null; break;
            case "effective-map": row["effectiveMap"]!["4"]!["memberIndex"] = 1; break;
            case "latest-root": row["latestRoot"]![0] = 2; break;
            case "member-hash": row["objectStreams"]![0]!["payloadSha256"] = new string('0', 64); break;
            case "member-container": row["objectStreams"]![0]!["container"] = 0; break;
            case "physical-count": row["declaredExaminedEntryCount"] = 7; break;
            case "lifetime": row["declaredDecodedLifetimeBytes"] = 104; break;
            case "private-counter": row["actualVisitedSections"] = 63; break;
            case "square-content": row["contentAccounting"]!["U"] = 36; break;
            case "title": row["documentInfo"]!["Title"] = "Original revision"; break;
            case "policy": row["finiteOptions"]!["MaxIndirectObjects"] = 999999; break;
            case "caller-array": row["callerRetention"]!["arrayBytes"] = 262144; break;
            case "phase-sum": row["wholeWorkflow"]!["elapsedTicks"] = 0; row["operationTimings"]![0]!["elapsedTicks"] = 1; break;
        }
        File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n");
        FlateSummaryFixture.Refresh(directory, path);
        await Reject(directory);
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("preflight")]
    [InlineData("fixture-manifest")]
    [InlineData("fixture-author")]
    [InlineData("fixture-proof")]
    [InlineData("accepted-03")]
    [InlineData("projection-authority")]
    [InlineData("runtime")]
    public async Task RefreshedArchiveHashesCannotReplaceTrustedFixtureRuntimeAndAuthorityInputs(string alteration)
    {
        var directory = fixture.Clone();
        var path = alteration switch {
            "preflight" => "preflight-validation.json",
            "fixture-manifest" => "sources/tests/fixtures/I10/revision-measurement-profiles.json",
            "fixture-author" => "sources/tests/fixtures/I10/author-revision-measurements.py",
            "fixture-proof" => "sources/docs/implementation/evidence/I10-revision-measurement-fixture-review.md",
            "accepted-03" => "sources/docs/implementation/evidence/I10-03-review.md",
            "projection-authority" => "sources/docs/architecture/decisions/I10-bounded-record-projection.md",
            _ => "runtime/System.IO.Compression.Native.dll" };
        if (alteration == "preflight")
        {
            var row = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, path)))!;
            row["declaredExaminedEntryCount"] = 7;
            File.WriteAllBytes(Path.Combine(directory, path), JsonSerializer.SerializeToUtf8Bytes(row));
        }
        else
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory, path));
            if (alteration == "runtime") bytes[0] ^= 1;
            else bytes = bytes.Concat(new byte[] { 10 }).ToArray();
            File.WriteAllBytes(Path.Combine(directory, path), bytes);
        }
        FlateSummaryFixture.Refresh(directory, path);
        await Reject(directory);
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("src/OpenNetPdf/RevisionParser.cs")]
    [InlineData("tools/OpenNetPdf.Tools.Measurements/RevisionSummary.cs")]
    public async Task CoherentInventoryOmissionCannotRemoveExecutingRevisionSourceFloor(string source)
    {
        var directory = fixture.Clone(); var archive = "sources/" + source;
        const string inventoryPath = "compile-inputs.json";
        var inventory = JsonNode.Parse(File.ReadAllBytes(Path.Combine(directory, inventoryPath)))!;
        var project = source.StartsWith("src/", StringComparison.Ordinal) ? "src/OpenNetPdf/OpenNetPdf.csproj" : "tools/OpenNetPdf.Tools.Measurements/OpenNetPdf.Tools.Measurements.csproj";
        var inputs = inventory["projects"]!.AsArray().Single(row => row!["project"]!.GetValue<string>() == project)!["inputs"]!.AsArray();
        inputs.Remove(inputs.Single(row => row!["path"]!.GetValue<string>() == source));
        File.WriteAllBytes(Path.Combine(directory, inventoryPath), JsonSerializer.SerializeToUtf8Bytes(inventory));
        var manifestPath = Path.Combine(directory, "manifest.json"); var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        var files = manifest["files"]!.AsArray(); files.Remove(files.Single(row => row!["path"]!.GetValue<string>() == archive));
        File.WriteAllBytes(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest)); File.Delete(Path.Combine(directory, archive));
        FlateSummaryFixture.Refresh(directory, inventoryPath);
        await Reject(directory);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task WorkedStatisticsExcludeWarmupsAndPreserveZeroCpuAndPhaseResolution()
    {
        var directory = fixture.Clone();
        for (var child = 0; child < 10; child++)
        {
            var path = $"child-{child:D2}.stdout.jsonl";
            var rows = File.ReadAllLines(Path.Combine(directory, path)).Select(line => JsonNode.Parse(line)!).ToArray();
            for (var index = 0; index < rows.Length; index++)
            {
                var value = child < 5 ? child + 1 : index < 5 ? 1000 : (child - 5) * 30 + index - 5 + 1;
                rows[index]["wholeWorkflow"]!["elapsedTicks"] = value; rows[index]["wholeWorkflow"]!["cpuTicks"] = 0;
                foreach (var window in rows[index]["operationTimings"]!.AsArray()) window!["elapsedTicks"] = 0;
            }
            File.WriteAllText(Path.Combine(directory, path), string.Join('\n', rows.Select(row => row.ToJsonString())) + "\n");
            FlateSummaryFixture.Refresh(directory, path);
        }
        var manifestPath = Path.Combine(directory, "manifest.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        manifest["provenanceKind"] = "synthetic-worked-statistics-not-performance";
        File.WriteAllBytes(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest));
        var result = await FlateMeasurementTests.Invoke("--revision-summarize", directory); Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "summary.json")));
        var groups = json.RootElement.GetProperty("groups");
        var cold = groups.GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks");
        Assert.Equal(3m, cold.GetProperty("median").GetDecimal()); Assert.Equal(5, cold.GetProperty("p95").GetInt64());
        var warm = groups.GetProperty("warm").GetProperty("wholeWorkflow");
        Assert.Equal(150, warm.GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(75.5m, warm.GetProperty("elapsedTicks").GetProperty("median").GetDecimal()); Assert.Equal(143, warm.GetProperty("elapsedTicks").GetProperty("p95").GetInt64());
        Assert.Equal(150, warm.GetProperty("unresolvedZeroCpuDeltas").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ReachedHeapUnavailabilityAndNonoverwriteRemainHonest()
    {
        foreach (var reason in new[] { "ManagedEstimateUnavailable", "OwnerNotCreated" })
        {
            var directory = fixture.Clone(); const string path = "child-10.stdout.jsonl";
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, path)))!; var probe = row["heapSamples"]![1]!;
            probe["status"] = "unavailable"; probe["bytes"] = null; probe["reason"] = reason;
            File.WriteAllText(Path.Combine(directory, path), row.ToJsonString() + "\n"); FlateSummaryFixture.Refresh(directory, path);
            var result = await FlateMeasurementTests.Invoke("--revision-summarize", directory);
            Assert.Equal(reason == "ManagedEstimateUnavailable" ? 0 : 1, result.ExitCode);
        }
        var existing = fixture.Clone(); var literal = new byte[] { 10, 20, 30 }; var target = Path.Combine(existing, "summary.json"); File.WriteAllBytes(target, literal);
        var rejected = await FlateMeasurementTests.Invoke("--revision-summarize", existing);
        Assert.Equal(1, rejected.ExitCode); Assert.Equal(literal, File.ReadAllBytes(target));
    }

    private static async Task Reject(string directory)
    {
        var result = await FlateMeasurementTests.Invoke("--revision-summarize", directory);
        Assert.Equal(1, result.ExitCode); Assert.Contains("InvalidEvidence", result.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CompleteRevisionCaptureSummarizesItsLatestBlankResultAndAllOwnedObservations()
    {
        var directory = fixture.Clone();
        var result = await FlateMeasurementTests.Invoke("--revision-summarize", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        var row = document.RootElement;
        Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("revision-summary", row.GetProperty("recordKind").GetString());
        Assert.Equal("hybrid-deep", row.GetProperty("workload").GetString());
        Assert.Equal(5, row.GetProperty("groups").GetProperty("cold").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(150, row.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
    }
}
