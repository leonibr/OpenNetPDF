using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class RevisionMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task EmbeddedRevisionReporterSourcesMatchTheirActualCurrentBytes()
    {
        var result = await FlateMeasurementTests.Invoke("--revision-single", "ordinary-small");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var document = JsonDocument.Parse(result.Stdout);
        var sources = document.RootElement.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray().ToArray();
        foreach (var name in new[] { "RevisionCollector.cs", "RevisionEvidence.cs", "RevisionPreflight.cs", "RevisionSummary.cs" })
        {
            var source = Assert.Single(sources, row => row.GetProperty("name").GetString() == name);
            var bytes = File.ReadAllBytes(Path.Combine(FlateMeasurementTests.Repository(), "tools", "OpenNetPdf.Tools.Measurements", name));
            Assert.Equal(bytes.Length, source.GetProperty("bytes").GetInt32());
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), source.GetProperty("sha256").GetString());
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task OwnedRevisionExperimentArchivesItsExactSourcesAndFifteenChildren()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-revision-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--revision-experiment", "hybrid-deep", directory);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var row = manifest.RootElement;
        Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("revision-experiment", row.GetProperty("recordKind").GetString());
        Assert.Equal("complete", row.GetProperty("status").GetString());
        Assert.Equal(15, row.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, row.GetProperty("timingRecords").GetInt32());
        Assert.Equal(150, row.GetProperty("warmObservations").GetInt32());
        Assert.Equal(25, row.GetProperty("heapObservations").GetInt32());
        Assert.Equal(15, row.GetProperty("children").EnumerateArray().Select(x => x.GetProperty("processId").GetInt32()).Distinct().Count());
        using var preflight = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "preflight-validation.json"), TestContext.Current.CancellationToken));
        Assert.Equal(32, preflight.RootElement.GetProperty("declaredPrimarySectionCount").GetInt32());
        Assert.Equal(31, preflight.RootElement.GetProperty("declaredSupplementalSectionCount").GetInt32());
        Assert.Equal(734, preflight.RootElement.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.True(File.Exists(Path.Combine(directory, "sources/src/OpenNetPdf/RevisionParser.cs")));
        Assert.True(File.Exists(Path.Combine(directory, "sources/tools/OpenNetPdf.Tools.Measurements/RevisionCollector.cs")));
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ordinary-small")]
    [InlineData("hybrid-deep")]
    public async Task RevisionHeapRetainsFiveReachedOwnershipProbesWithoutTimingCounters(string profile)
    {
        var result = await FlateMeasurementTests.Invoke("--revision-heap", profile);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("revision-reader-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        Assert.Equal(new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" },
            row.GetProperty("heapSamples").EnumerateArray().Select(x => x.GetProperty("stage").GetString()));
        foreach (var probe in row.GetProperty("heapSamples").EnumerateArray())
        {
            var status = probe.GetProperty("status").GetString();
            Assert.True(status == "measured" || status == "unavailable");
            if (status == "unavailable") Assert.Equal("ManagedEstimateUnavailable", probe.GetProperty("reason").GetString());
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RevisionWarmRetainsFiveWarmupsAndThirtyMeasuredWorkflowsInOneChild()
    {
        var result = await FlateMeasurementTests.Invoke("--revision-warm", "hybrid-deep");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(734, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
            Assert.Equal(4, row.GetProperty("operationTimings").GetArrayLength());
            Assert.Equal("Latest revision", row.GetProperty("documentInfo").GetProperty("Title").GetString());
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("ordinary-small", 1, 0, 5, 5, 0)]
    [InlineData("revision-small", 2, 0, 7, 5, 0)]
    [InlineData("hybrid-small", 2, 1, 11, 7, 104)]
    [InlineData("ordinary-deep", 1, 0, 5, 5, 0)]
    [InlineData("revision-deep", 32, 0, 67, 5, 0)]
    [InlineData("hybrid-deep", 32, 31, 191, 7, 734)]
    public async Task SixClosedRevisionSelectorsBindTheirDifferentStructuresToTheSameLatestValues(
        string profile, int primary, int supplemental, int examined, int effective, int lifetime)
    {
        var result = await FlateMeasurementTests.Invoke("--revision-single", profile);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(profile, row.GetProperty("profile").GetString());
        Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(primary, row.GetProperty("declaredPrimarySectionCount").GetInt32());
        Assert.Equal(supplemental, row.GetProperty("declaredSupplementalSectionCount").GetInt32());
        Assert.Equal(examined, row.GetProperty("declaredExaminedEntryCount").GetInt32());
        Assert.Equal(effective, row.GetProperty("declaredEffectiveEntryCount").GetInt32());
        Assert.Equal(lifetime, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.Equal(0, row.GetProperty("fixtureContentBytes").GetInt32());
        Assert.Equal("Latest revision", row.GetProperty("documentInfo").GetProperty("Title").GetString());
        Assert.Equal(120, row.GetProperty("mediaBox").GetProperty("right").GetInt32());
        Assert.Equal(140, row.GetProperty("mediaBox").GetProperty("top").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task RevisionSingleReportsItsEquivalentLatestBlankResultAndDeclaredStructure()
    {
        var result = await FlateMeasurementTests.Invoke("--revision-single", "hybrid-small");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(6, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("revision-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal("hybrid-small", row.GetProperty("profile").GetString());
        Assert.Equal(2, row.GetProperty("declaredPrimarySectionCount").GetInt32());
        Assert.Equal(1, row.GetProperty("declaredSupplementalSectionCount").GetInt32());
        Assert.Equal(11, row.GetProperty("declaredExaminedEntryCount").GetInt32());
        Assert.Equal(7, row.GetProperty("declaredEffectiveEntryCount").GetInt32());
        Assert.Equal(104, row.GetProperty("declaredDecodedLifetimeBytes").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("actualVisitedSections").ValueKind);
        Assert.Equal(120, row.GetProperty("mediaBox").GetProperty("right").GetInt32());
        Assert.Equal(140, row.GetProperty("mediaBox").GetProperty("top").GetInt32());
        Assert.Equal("Latest revision", row.GetProperty("documentInfo").GetProperty("Title").GetString());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason)]
    [InlineData("ordinary-small")]
    [InlineData("revision-small")]
    [InlineData("hybrid-small")]
    [InlineData("ordinary-deep")]
    [InlineData("revision-deep")]
    [InlineData("hybrid-deep")]
    public void FixedRevisionProfilesExposeEquivalentIndependentLatestBlankValues(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "revision-measurement-" + profile + ".pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(1, oracle.NumberOfPages);
            Assert.Equal(120, oracle.GetPage(1).Width);
            Assert.Equal(140, oracle.GetPage(1).Height);
            Assert.Empty(oracle.GetPage(1).Paths);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        var info = Assert.IsType<PdfDocumentInfo>(reader.GetDocumentInfo(TestContext.Current.CancellationToken));
        Assert.Equal("Latest revision", info.Title);
        Assert.Null(info.Author);
        Assert.Null(info.Subject);
        Assert.Null(info.Keywords);
        Assert.Null(info.Creator);
        Assert.Null(info.Producer);
    }
}
