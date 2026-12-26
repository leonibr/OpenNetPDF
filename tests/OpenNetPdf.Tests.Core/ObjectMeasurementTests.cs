using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ObjectMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task StrictObjectSummaryAcceptsItsClosedProducerGroupAndRetainsWarmStatistics()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-object-summary-" + Guid.NewGuid().ToString("N"));
        var captured = await FlateMeasurementTests.Invoke("--object-experiment", "flate-small", directory);
        Assert.Equal(0, captured.ExitCode);
        var result = await FlateMeasurementTests.Invoke("--object-summarize", directory);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        var row = summary.RootElement;
        Assert.Equal(5, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("object-summary", row.GetProperty("recordKind").GetString());
        Assert.Equal(150, row.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(4, row.GetProperty("groups").GetProperty("warm").GetProperty("operationTimings").GetArrayLength());
        var sources = row.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray().ToArray();
        foreach (var name in new[] { "ObjectCollector.cs", "ObjectEvidence.cs", "ObjectPreflight.cs", "ObjectSummary.cs" })
        {
            var source = Assert.Single(sources, x => x.GetProperty("name").GetString() == name);
            var path = Path.Combine(FlateMeasurementTests.Repository(), "tools", "OpenNetPdf.Tools.Measurements", name);
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))), source.GetProperty("sha256").GetString());
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task OwnedObjectExperimentArchivesPreflightSourcesAndFifteenCompleteChildren()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-object-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--object-experiment", "flate-small", directory);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var row = manifest.RootElement;
        Assert.Equal(5, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("object-experiment", row.GetProperty("recordKind").GetString());
        Assert.Equal("complete", row.GetProperty("status").GetString());
        Assert.Equal(15, row.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, row.GetProperty("timingRecords").GetInt32());
        Assert.Equal(150, row.GetProperty("warmObservations").GetInt32());
        Assert.Equal(25, row.GetProperty("heapObservations").GetInt32());
        using var preflight = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "preflight-validation.json"), TestContext.Current.CancellationToken));
        Assert.Equal(149, preflight.RootElement.GetProperty("objectEncodedBytes").GetInt32());
        Assert.Equal(189, preflight.RootElement.GetProperty("objectDecodedBytes").GetInt32());
        Assert.Equal(659, preflight.RootElement.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        using var inventory = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "compile-inputs.json"), TestContext.Current.CancellationToken));
        var paths = inventory.RootElement.GetProperty("projects").EnumerateArray().SelectMany(x => x.GetProperty("inputs").EnumerateArray()).Select(x => x.GetProperty("path").GetString());
        Assert.Contains("src/OpenNetPdf/ObjectStreamParser.cs", paths);
        Assert.Contains("tools/OpenNetPdf.Tools.Measurements/ObjectCollector.cs", paths);
        Assert.True(File.Exists(Path.Combine(directory, "sources/docs/implementation/evidence/I09-measurement-fixture-review.md")));
        Assert.True(File.Exists(Path.Combine(directory, "sources/docs/implementation/evidence/I09-reader-review.md")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ordinary-1000")]
    [InlineData("flate-small")]
    public async Task ObjectHeapWorkflowReportsFiveReachedOwnersAndUnavailableTiming(string profile)
    {
        var result = await FlateMeasurementTests.Invoke("--object-heap", profile);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(5, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("object-reader-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        var probes = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" }, probes.Select(x => x.GetProperty("stage").GetString()));
        foreach (var probe in probes)
        {
            if (probe.GetProperty("status").GetString() == "measured")
            {
                Assert.True(probe.GetProperty("bytes").GetInt64() >= 0);
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("reason").ValueKind);
            }
            else
            {
                Assert.Equal("ManagedEstimateUnavailable", probe.GetProperty("reason").GetString());
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("bytes").ValueKind);
            }
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task WarmObjectWorkflowPreloadsOnceAndReportsFiveWarmupsAndThirtyOwnedSamples()
    {
        var result = await FlateMeasurementTests.Invoke("--object-warm", "flate-1000");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal(5, row.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(4, row.GetProperty("operationTimings").GetArrayLength());
            Assert.Equal("object stream", row.GetProperty("documentInfo").GetProperty("Title").GetString());
            Assert.Equal(48750, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ordinary-small", "ordinary", 3, 544, 0, 92)]
    [InlineData("object-small", "object-unfiltered", 3, 593, 189, 659)]
    [InlineData("ordinary-1000", "ordinary", 1000, 29375, 0, 7071)]
    [InlineData("object-1000", "object-unfiltered", 1000, 21290, 13893, 48750)]
    [InlineData("flate-1000", "object-flate", 1000, 11442, 4026, 48750)]
    public async Task ClosedObjectProfilesKeepOrdinaryAndCompleteObjectPayloadAccountingSeparate(string profile, string representation, int members, int input, int encoded, int lifetime)
    {
        var result = await FlateMeasurementTests.Invoke("--object-single", profile);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(representation, row.GetProperty("representation").GetString());
        Assert.Equal(members, row.GetProperty("correspondingMemberCount").GetInt32());
        Assert.Equal(input, row.GetProperty("callerRetention").GetProperty("arrayBytes").GetInt32());
        Assert.Equal(lifetime, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.Equal(members == 3 ? 56 : 7035, row.GetProperty("indexDecodedBytes").GetInt32());
        if (representation == "ordinary")
        {
            foreach (var name in new[] { "objectStreamN", "objectStreamFirst", "objectEncodedBytes", "objectDecodedBytes", "objectPayloadSha256" })
                Assert.Equal(JsonValueKind.Null, row.GetProperty(name).ValueKind);
            Assert.Equal(0, row.GetProperty("declaredDistinctMemberDecodes").GetInt32());
        }
        else
        {
            Assert.Equal(encoded, row.GetProperty("objectEncodedBytes").GetInt32());
            Assert.Equal(members, row.GetProperty("objectStreamN").GetInt32());
            Assert.Equal(3, row.GetProperty("declaredDistinctMemberDecodes").GetInt32());
        }
        Assert.Equal("object stream", row.GetProperty("documentInfo").GetProperty("Title").GetString());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason)]
    [InlineData("ordinary-small")]
    [InlineData("object-small")]
    [InlineData("flate-small")]
    [InlineData("ordinary-1000")]
    [InlineData("object-1000")]
    [InlineData("flate-1000")]
    public void FixedObjectProfilesHaveEquivalentIndependentPublicPageAndInfo(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-measurement-" + profile + ".pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task FlateObjectProfileReportsItsCompletePayloadAndInsideWorkflowTitle()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-measurement-flate-small.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("object stream", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
        }
        var result = await FlateMeasurementTests.Invoke("--object-single", "flate-small");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(5, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("object-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal("object-flate", row.GetProperty("representation").GetString());
        Assert.Equal(149, row.GetProperty("objectEncodedBytes").GetInt32());
        Assert.Equal(189, row.GetProperty("objectDecodedBytes").GetInt32());
        Assert.Equal(659, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.Equal(3, row.GetProperty("declaredDistinctMemberDecodes").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("actualMemberDecodes").ValueKind);
        Assert.Equal("object stream", row.GetProperty("documentInfo").GetProperty("Title").GetString());
        Assert.Equal(4, row.GetProperty("operationTimings").GetArrayLength());
    }
}
