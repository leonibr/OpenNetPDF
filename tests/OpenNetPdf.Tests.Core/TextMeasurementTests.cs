using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TextMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task EmbeddedTextReporterSourcesMatchTheirActualCurrentBytes()
    {
        var result = await FlateMeasurementTests.Invoke("--text-single", "register-only");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var sources = json.RootElement.GetProperty("reportingTool").GetProperty("sourceIdentities").EnumerateArray().ToArray();
        foreach (var name in new[] { "TextCollector.cs", "TextEvidence.cs", "TextPreflight.cs", "TextExperiment.cs", "TextSummary.cs" })
        {
            var source = Assert.Single(sources, row => row.GetProperty("name").GetString() == name);
            var bytes = File.ReadAllBytes(Path.Combine(FlateMeasurementTests.Repository(), "tools", "OpenNetPdf.Tools.Measurements", name));
            Assert.Equal(bytes.Length, source.GetProperty("bytes").GetInt32());
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), source.GetProperty("sha256").GetString());
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("register-only")]
    [InlineData("short-none")]
    [InlineData("short-flate")]
    [InlineData("latin95-none")]
    [InlineData("latin95-flate")]
    [InlineData("long4096-none")]
    [InlineData("long4096-flate")]
    public async Task EveryWarmProfileFitsTheExistingOwnedPipeCap(string profile)
    {
        var result = await FlateMeasurementTests.Invoke("--text-warm", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(result.Stdout), 1, 1048576);
        Assert.Equal(35, result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task OwnedTextExperimentArchivesFifteenChildrenWithItsWriterRecipe()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-text-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--text-experiment", "short-none", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var row = json.RootElement;
        Assert.Equal(7, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("complete", row.GetProperty("status").GetString());
        Assert.Equal(15, row.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, row.GetProperty("timingRecords").GetInt32());
        Assert.Equal(150, row.GetProperty("warmObservations").GetInt32());
        Assert.Equal(25, row.GetProperty("heapObservations").GetInt32());
        Assert.Equal(15, row.GetProperty("children").EnumerateArray().Select(child => child.GetProperty("processId").GetInt32()).Distinct().Count());
        Assert.True(File.Exists(Path.Combine(directory, "sources/src/OpenNetPdf/TrueTypeValidation.cs")));
        Assert.True(File.Exists(Path.Combine(directory, "sources/tools/OpenNetPdf.Tools.Measurements/TextCollector.cs")));
        Assert.True(File.Exists(Path.Combine(directory, "sources/tests/fixtures/I11/text-measurement-profiles.json")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TextRecordBindsTheRecipeDomainsDefaultsAndPreparedCallerBuffers()
    {
        var result = await FlateMeasurementTests.Invoke("--text-single", "short-none");
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0", row.GetProperty("fixtureManifestSha256").GetString());
        Assert.Equal("DBD04177B9E4E992BF6AE695E4FF473C2ACC7C18319DA72E35B1B7E0544E18ED", row.GetProperty("textUtf16BeSha256").GetString());
        Assert.Equal("EBF6A1648026F8404B453F68F2DC58B0D9B0EA66ADD28487C08A79840F4C1740", row.GetProperty("expectedExtractedTextSha256").GetString());
        Assert.Equal(134217728, row.GetProperty("buildOptions").GetProperty("maxAccountedStorageBytes").GetInt64());
        Assert.Equal(262144, row.GetProperty("saveOptions").GetProperty("maxOutputBytes").GetInt64());
        Assert.Equal(262144, row.GetProperty("callerRetention").GetProperty("outputCapacity").GetInt32());
        Assert.True(row.GetProperty("callerRetention").GetProperty("freshWrappersPerOperation").GetBoolean());
        Assert.Equal(row.GetProperty("runtimeVersion").GetString(), row.GetProperty("host").GetProperty("runtimeVersion").GetString());
        Assert.Equal(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(), row.GetProperty("host").GetProperty("architecture").GetString());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("register-only", null)]
    [InlineData("short-none", 49658)]
    [InlineData("short-flate", 49688)]
    [InlineData("latin95-none", 50023)]
    [InlineData("latin95-flate", 50053)]
    [InlineData("long4096-none", 66029)]
    [InlineData("long4096-flate", 49844)]
    public async Task EveryClosedTextProfilePreservesItsIndependentlyAuthoredOutput(string profile, int? bytes)
    {
        var result = await FlateMeasurementTests.Invoke("--text-single", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var output = json.RootElement.GetProperty("outputBytes");
        if (bytes.HasValue) Assert.Equal(bytes, output.GetInt32());
        else Assert.Equal(JsonValueKind.Null, output.ValueKind);
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("register-only", 3)]
    [InlineData("short-none", 5)]
    public async Task TextHeapSeparatesProbesFromTimingsAndMarksUnreachedRegistrationStages(string profile, int reached)
    {
        var result = await FlateMeasurementTests.Invoke("--text-heap", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("text-writer-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-create", "after-register", "after-draw", "after-save", "after-cleanup" },
            samples.Select(sample => sample.GetProperty("stage").GetString()));
        Assert.Equal(reached, samples.Count(sample => sample.GetProperty("status").GetString() == "measured"));
        if (profile == "register-only")
            foreach (var sample in samples.Skip(2).Take(2))
            {
                Assert.Equal("NotApplicable", sample.GetProperty("status").GetString());
                Assert.Equal("RegistrationOnly", sample.GetProperty("reason").GetString());
                Assert.Equal(JsonValueKind.Null, sample.GetProperty("bytes").ValueKind);
            }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TextWarmKeepsOneProcessWithFiveWarmupsAndThirtyRetainedWorkflows()
    {
        var result = await FlateMeasurementTests.Invoke("--text-warm", "register-only");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        var rows = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line)).ToArray();
        try
        {
            Assert.Equal(35, rows.Length);
            Assert.Single(rows.Select(row => row.RootElement.GetProperty("processId").GetInt32()).Distinct());
            for (var index = 0; index < rows.Length; index++)
            {
                var row = rows[index].RootElement;
                Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
                Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
                Assert.Equal(JsonValueKind.Null, row.GetProperty("outputBytes").ValueKind);
                Assert.Equal(JsonValueKind.Null, row.GetProperty("textCodeUnits").ValueKind);
                Assert.Equal(new[] { "create", "register", "cleanup" }, row.GetProperty("operationTimings")
                    .EnumerateArray().Select(item => item.GetProperty("name").GetString()));
                Assert.Equal("RegistrationOnly", row.GetProperty("absentPhases").GetProperty("save").GetString());
            }
        }
        finally { foreach (var row in rows) row.Dispose(); }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task TextSingleReportsFixedShortWriterWorkflowWithItsOwnWindows()
    {
        var result = await FlateMeasurementTests.Invoke("--text-single", "short-none");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(7, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("text-writer-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal("short-none", row.GetProperty("profile").GetString());
        Assert.Equal(46016, row.GetProperty("fontBytes").GetInt32());
        Assert.Equal(49658, row.GetProperty("outputBytes").GetInt32());
        Assert.Equal("5DDCE01F299CC82EDA81FC23C1914F6A0B668DDDD0C0C4EACD90FDF810435D51", row.GetProperty("outputSha256").GetString());
        Assert.Equal(4, row.GetProperty("textCodeUnits").GetInt32());
        Assert.Equal(new[] { "create", "register", "add-page", "draw-text", "save", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("heapSamples").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("actualAccountedStorageBytes").ValueKind);
        Assert.Equal("PrivateCounterUnavailable", row.GetProperty("privateCounterReason").GetString());
    }
}
