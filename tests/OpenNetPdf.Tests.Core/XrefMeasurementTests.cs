using System.Text.Json;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class XrefMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task OwnedIndexExperimentArchivesPreflightExecutingSourcesAndAllFifteenChildren()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-xref-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--xref-experiment", "flate-small", directory);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var manifest = json.RootElement;
        Assert.Equal(4, manifest.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("xref-experiment", manifest.GetProperty("recordKind").GetString());
        Assert.Equal("complete", manifest.GetProperty("status").GetString());
        Assert.Equal(15, manifest.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, manifest.GetProperty("timingRecords").GetInt32());
        Assert.Equal(25, manifest.GetProperty("heapObservations").GetInt32());
        Assert.Equal(150, manifest.GetProperty("warmObservations").GetInt32());
        using var preflight = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "preflight-validation.json"), TestContext.Current.CancellationToken));
        Assert.Equal(35, preflight.RootElement.GetProperty("indexEncodedBytes").GetInt32());
        Assert.Equal(49, preflight.RootElement.GetProperty("finalDecodedBytes").GetInt32());
        using var inventory = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "compile-inputs.json"), TestContext.Current.CancellationToken));
        var inputs = inventory.RootElement.GetProperty("projects").EnumerateArray().SelectMany(x => x.GetProperty("inputs").EnumerateArray()).Select(x => x.GetProperty("path").GetString());
        Assert.Contains("src/OpenNetPdf/XrefStreamParser.cs", inputs);
        Assert.Contains("tools/OpenNetPdf.Tools.Measurements/XrefCollector.cs", inputs);
        Assert.True(File.Exists(Path.Combine(directory, "sources/docs/implementation/evidence/I08-measurement-fixture-review.md")));
        var summarized = await FlateMeasurementTests.Invoke("--xref-summarize", directory);
        Assert.Equal(0, summarized.ExitCode);
        Assert.Equal("", summarized.Stderr);
        using var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "summary.json"), TestContext.Current.CancellationToken));
        Assert.Equal(4, summary.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("xref-summary", summary.RootElement.GetProperty("recordKind").GetString());
        Assert.Equal(150, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("wholeWorkflow").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(4, summary.RootElement.GetProperty("groups").GetProperty("warm").GetProperty("operationTimings").GetArrayLength());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("classic-1000")]
    [InlineData("flate-small")]
    public async Task IndexHeapWorkflowReportsFiveActualOwnerPositionsWithoutTimingCounters(string profile)
    {
        var result = await FlateMeasurementTests.Invoke("--xref-heap", profile);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(4, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("xref-reader-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
        var probes = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-wrap", "after-open", "after-inspect", "after-owner-dispose", "after-cleanup" },
            probes.Select(x => x.GetProperty("stage").GetString()));
        foreach (var probe in probes)
        {
            if (probe.GetProperty("status").GetString() == "measured")
            {
                Assert.True(probe.GetProperty("bytes").GetInt64() >= 0);
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("reason").ValueKind);
            }
            else
            {
                Assert.Equal("unavailable", probe.GetProperty("status").GetString());
                Assert.Equal("ManagedEstimateUnavailable", probe.GetProperty("reason").GetString());
                Assert.Equal(JsonValueKind.Null, probe.GetProperty("bytes").ValueKind);
            }
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task WarmIndexWorkflowRetainsFiveWarmupsAndThirtyMeasuredOwnersInOneChild()
    {
        var result = await FlateMeasurementTests.Invoke("--xref-warm", "flate-1000");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        var lines = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(35, lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            using var json = JsonDocument.Parse(lines[index]);
            var row = json.RootElement;
            Assert.Equal(4, row.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(result.Pid, row.GetProperty("processId").GetInt32());
            Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
            Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
            Assert.Equal(7000, row.GetProperty("finalDecodedBytes").GetInt32());
            Assert.Equal(4, row.GetProperty("operationTimings").GetArrayLength());
            Assert.Equal("xref index", row.GetProperty("documentInfo").GetProperty("Title").GetString());
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("classic-1000", "classic", 43204, 0)]
    [InlineData("xref-1000", "xref", 30232, 7000)]
    [InlineData("flate-1000", "flate", 25580, 2327)]
    public async Task ThousandEntryProfilesReportActualDeclaredEntriesAndCallerArray(string profile, string representation, int inputBytes, int encoded)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"measurement-{profile}.pdf"));
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal("xref index", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
        }
        var result = await FlateMeasurementTests.Invoke("--xref-single", profile);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(1000, row.GetProperty("indexedEntryCount").GetInt32());
        Assert.Equal(representation, row.GetProperty("representation").GetString());
        Assert.Equal(inputBytes, row.GetProperty("callerRetention").GetProperty("arrayBytes").GetInt32());
        if (representation == "classic")
        {
            Assert.Equal(20000, row.GetProperty("classicTableRowBytes").GetInt32());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("finalDecodedBytes").ValueKind);
        }
        else
        {
            Assert.Equal(encoded, row.GetProperty("indexEncodedBytes").GetInt32());
            Assert.Equal(7000, row.GetProperty("finalDecodedBytes").GetInt32());
        }
        Assert.Equal(36, row.GetProperty("fixtureContentBytes").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task FlateSmallIndexReportsCompressedInputAndItsExactDecodedStage()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "measurement-flate-small.pdf"));
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal("xref index", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
        }
        var result = await FlateMeasurementTests.Invoke("--xref-single", "flate-small");
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("flate", row.GetProperty("representation").GetString());
        Assert.Equal(35, row.GetProperty("indexEncodedBytes").GetInt32());
        Assert.Equal(49, row.GetProperty("finalDecodedBytes").GetInt32());
        Assert.Equal(new[] { "FlateDecode" }, row.GetProperty("orderedFilters").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(new[] { 49 }, row.GetProperty("indexStageOutputs").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("parameterSlots")[0].ValueKind);
        Assert.Equal(36, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task UnfilteredSmallIndexReportsBinaryBytesSeparatelyFromItsPageContent()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "measurement-xref-small.pdf"));
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal("xref index", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
        }
        var result = await FlateMeasurementTests.Invoke("--xref-single", "xref-small");
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("xref", row.GetProperty("representation").GetString());
        Assert.Equal(49, row.GetProperty("indexEncodedBytes").GetInt32());
        Assert.Equal(49, row.GetProperty("finalDecodedBytes").GetInt32());
        Assert.Equal("F209FBB80D3173674A883EF3D43385259D95054E43CAE527EC733E382ECB7F95", row.GetProperty("indexPayloadSha256").GetString());
        Assert.Equal(new[] { 1, 4, 2 }, row.GetProperty("W").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("classicTableRowBytes").ValueKind);
        Assert.Equal(36, row.GetProperty("contentAccounting").GetProperty("U").GetInt32());
        Assert.Equal("xref index", row.GetProperty("documentInfo").GetProperty("Title").GetString());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ClassicSmallCollectorReportsItsIndependentIndexAndContentProfile()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "measurement-classic-small.pdf"));
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal("xref index", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
            Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Width);
        }
        using (var source = new MemoryStream(bytes))
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            Assert.Equal("xref index", reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Title);
        var result = await FlateMeasurementTests.Invoke("--xref-single", "classic-small");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(4, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("xref-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal("classic-small", row.GetProperty("profile").GetString());
        Assert.Equal("classic", row.GetProperty("representation").GetString());
        Assert.Equal(7, row.GetProperty("indexedEntryCount").GetInt32());
        Assert.Equal(140, row.GetProperty("classicTableRowBytes").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("indexEncodedBytes").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("finalDecodedBytes").ValueKind);
        Assert.Equal(36, row.GetProperty("fixtureContentBytes").GetInt32());
        Assert.Equal("xref index", row.GetProperty("documentInfo").GetProperty("Title").GetString());
        Assert.Equal(new[] { "input-wrap", "open", "inspect", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        var sources = row.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray().ToArray();
        foreach (var name in new[] { "AsciiCollector.cs", "AsciiEvidence.cs", "AsciiPreflight.cs", "AsciiSummary.cs", "CapturedSummary.cs",
            "XrefCollector.cs", "XrefEvidence.cs", "XrefPreflight.cs", "XrefSummary.cs" })
        {
            var identity = Assert.Single(sources, item => item.GetProperty("name").GetString() == name);
            var sourceBytes = File.ReadAllBytes(Path.Combine(FlateMeasurementTests.Repository(), identity.GetProperty("path").GetString()!));
            Assert.Equal(sourceBytes.Length, identity.GetProperty("bytes").GetInt64());
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(sourceBytes)), identity.GetProperty("sha256").GetString());
        }
    }
}
