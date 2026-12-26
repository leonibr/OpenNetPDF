using System.Text.Json;
using System.Diagnostics;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ExtractionMeasurementTests
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionPreflightDispatchRejectsNonemptyDestinationBeforeAnyWork()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-extract-preflight-nonempty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        const string marker = "preserve-existing-output";
        await File.WriteAllTextAsync(Path.Combine(directory, "marker.txt"), marker, TestContext.Current.CancellationToken);

        var result = await FlateMeasurementTests.Invoke("--extract-preflight", directory);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal("", result.Stdout);
        Assert.Equal("", result.Stderr);
        Assert.Equal(marker, await File.ReadAllTextAsync(Path.Combine(directory, "marker.txt"), TestContext.Current.CancellationToken));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason)]
    public async Task ExtractionPreflightBatchWritesSixOrderedIsolatedFileIdentityOutcomes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-extract-preflight-batch-" + Guid.NewGuid().ToString("N"));
        var expectedProfiles = new[] { "simple-short", "identity-short", "simple-long", "identity-long", "form-short", "form-repeated" };
        var visited = new List<string>();
        var result = await ExtractionPreflightBatch.Run(directory, (profile, profileDirectory, files, token) =>
        {
            token.ThrowIfCancellationRequested();
            visited.Add(profile);
            var bytes = System.Text.Encoding.UTF8.GetBytes("accepted:" + profile);
            MultipageExperiment.WriteNew(profileDirectory, "preflight-validation.json", bytes);
            files.Add(MultipageExperiment.Identity(profileDirectory, "preflight-validation.json"));
            return Task.CompletedTask;
        });

        Assert.Equal(0, result);
        Assert.Equal(expectedProfiles, visited);
        using var receipt = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory, "batch-receipt.json"), TestContext.Current.CancellationToken));
        var root = receipt.RootElement;
        Assert.Equal("accepted", root.GetProperty("status").GetString());
        Assert.Equal(0, root.GetProperty("childrenLaunched").GetInt32());
        Assert.Equal(0, root.GetProperty("timingRecords").GetInt32());
        Assert.Equal(expectedProfiles, root.GetProperty("profileOrder").EnumerateArray().Select(value => value.GetString()));
        var outcomes = root.GetProperty("outcomes").EnumerateArray().ToArray();
        Assert.Equal(6, outcomes.Length);
        for (var index = 0; index < outcomes.Length; index++)
        {
            Assert.Equal("accepted", outcomes[index].GetProperty("outcome").GetString());
            Assert.Equal(expectedProfiles[index], outcomes[index].GetProperty("profile").GetString());
            var identity = Assert.Single(outcomes[index].GetProperty("files").EnumerateArray());
            var path = identity.GetProperty("path").GetString()!;
            Assert.StartsWith(expectedProfiles[index] + "/", path, StringComparison.Ordinal);
            var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar)), TestContext.Current.CancellationToken);
            Assert.Equal(bytes.Length, identity.GetProperty("bytes").GetInt64());
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), identity.GetProperty("sha256").GetString());
        }
        Assert.DoesNotContain(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories), path =>
            Path.GetFileName(path).Contains("child", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains("timing", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains("heap", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains("summary", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason)]
    public async Task ExtractionPreflightBatchStopsAndPreservesFirstFailedProfile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-extract-preflight-stop-" + Guid.NewGuid().ToString("N"));
        var visited = new List<string>();
        var result = await ExtractionPreflightBatch.Run(directory, (profile, profileDirectory, files, token) =>
        {
            token.ThrowIfCancellationRequested();
            visited.Add(profile);
            var bytes = System.Text.Encoding.UTF8.GetBytes("retained:" + profile);
            MultipageExperiment.WriteNew(profileDirectory, "preflight-validation.json", bytes);
            files.Add(MultipageExperiment.Identity(profileDirectory, "preflight-validation.json"));
            if (profile == "simple-long") throw new InvalidDataException("preflight failure test boundary");
            return Task.CompletedTask;
        });

        Assert.Equal(1, result);
        Assert.Equal(new[] { "simple-short", "identity-short", "simple-long" }, visited);
        using var receipt = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory, "batch-receipt.json"), TestContext.Current.CancellationToken));
        var outcomes = receipt.RootElement.GetProperty("outcomes").EnumerateArray().ToArray();
        Assert.Equal(new[] { "accepted", "accepted", "failed", "not-run", "not-run", "not-run" },
            outcomes.Select(value => value.GetProperty("outcome").GetString()));
        Assert.True(File.Exists(Path.Combine(directory, "simple-short", "preflight-validation.json")));
        Assert.True(File.Exists(Path.Combine(directory, "identity-short", "preflight-validation.json")));
        Assert.True(File.Exists(Path.Combine(directory, "simple-long", "preflight-validation.json")));
        Assert.False(Directory.Exists(Path.Combine(directory, "identity-long")));
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionRowBindsActualPartitionAndKeepsDecodeAndFormCountersPrivate()
    {
        var result = await FlateMeasurementTests.Invoke("--extract-single", "simple-short");
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal("F774EAAE4914FA2FC640D53EFBB2CC52D44C51C6883C62677FEAEC74A19356C8", row.GetProperty("fixtureProofIndexSha256").GetString());
        Assert.Equal("34F7A96F15530EB447F6DE80997B6EBA15CF1051A4A155CD85908D5C25934EF6", row.GetProperty("fixtureSemanticProofSha256").GetString());
        Assert.Equal("C646990298047C35DEE927D51142C53A0F12950EE9292403D46B4E7BE189A8B4", row.GetProperty("fixtureProofSha256").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("exactDecodedLifetimeBytes").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("exactFormInvocations").ValueKind);
        Assert.Equal("PrivateCounterUnavailable", row.GetProperty("privateCounterReason").GetString());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CorrectnessExtractionExperimentUsesTheFullOwnedProtocol()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-extraction-correctness-" + Guid.NewGuid().ToString("N"));
        var result = await FlateMeasurementTests.Invoke("--extract-experiment", "simple-short", directory);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var manifest = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory, "manifest.json"), TestContext.Current.CancellationToken));
        var row = manifest.RootElement;
        Assert.Equal(8, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("extraction-experiment", row.GetProperty("recordKind").GetString());
        Assert.Equal("complete", row.GetProperty("status").GetString());
        Assert.Equal(15, row.GetProperty("completedChildren").GetInt32());
        Assert.Equal(180, row.GetProperty("timingRecords").GetInt32());
        Assert.Equal(150, row.GetProperty("warmObservations").GetInt32());
        Assert.Equal(5, row.GetProperty("heapWorkflows").GetInt32());
        Assert.Equal(35, row.GetProperty("heapObservations").GetInt32());
        var children = row.GetProperty("children").EnumerateArray().ToArray();
        Assert.Equal(Enumerable.Range(0,15), children.Select(child => child.GetProperty("childIndex").GetInt32()));
        Assert.All(children, child =>
        {
            Assert.True(child.GetProperty("cleanupComplete").GetBoolean());
            Assert.Equal(0, child.GetProperty("exitCode").GetInt32());
            Assert.InRange(child.GetProperty("processId").GetInt32(), 1, int.MaxValue);
        });
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple-short")]
    [InlineData("identity-short")]
    [InlineData("simple-long")]
    [InlineData("identity-long")]
    [InlineData("form-short")]
    [InlineData("form-repeated")]
    public async Task EveryExtractionHeapProfileHasSevenApplicableProbesAndLiteralDomains(string profile)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(FlateMeasurementTests.Repository(),
            "tests", "fixtures", "I12", "extraction-measurement-profiles-v3.json")));
        var expected = manifest.RootElement.GetProperty("profiles").EnumerateArray()
            .Single(row => row.GetProperty("profile").GetString() == profile);
        var result = await FlateMeasurementTests.Invoke("--extract-heap", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(result.Stdout), 1, 1048576);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(expected.GetProperty("expectedGlyphDigest").GetString(), row.GetProperty("glyphDigest").GetString());
        Assert.Equal(expected.GetProperty("expectedMatchDigest").GetString(), row.GetProperty("matchDigest").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("heapReason").ValueKind);
        Assert.Equal("HeapInstrumentedRun", row.GetProperty("timingReason").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("actualAccountedStorageBytes").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("exactPrivateWork").ValueKind);
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(7, samples.Length);
        long previous = 0;
        foreach (var sample in samples)
        {
            Assert.Equal("measured", sample.GetProperty("status").GetString());
            Assert.InRange(sample.GetProperty("timestampTicks").GetInt64(), previous, long.MaxValue);
            previous = sample.GetProperty("timestampTicks").GetInt64();
            Assert.InRange(sample.GetProperty("probeTicks").GetInt64(), 0, long.MaxValue);
            Assert.All(sample.GetProperty("gcCounts").EnumerateArray(), count => Assert.InRange(count.GetInt32(), 0, int.MaxValue));
        }
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionHeapSeparatesOwnerDisposalFromDetachedResultRelease()
    {
        var result = await FlateMeasurementTests.Invoke("--extract-heap", "simple-short");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(8, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("extraction-reader-heap", row.GetProperty("recordKind").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("operationTimings").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("wholeWorkflow").ValueKind);
        Assert.Equal("HeapInstrumentedRun", row.GetProperty("timingReason").GetString());
        Assert.Equal("GC.GetTotalMemory(false)", row.GetProperty("method").GetString());
        var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray();
        Assert.Equal(new[] { "before-open", "after-open", "after-extract-a", "after-extract-b", "after-search",
            "after-owner-dispose", "after-results-release" }, samples.Select(sample => sample.GetProperty("stage").GetString()));
        foreach (var sample in samples)
        {
            Assert.Equal("measured", sample.GetProperty("status").GetString());
            Assert.InRange(sample.GetProperty("bytes").GetInt64(), 0, long.MaxValue);
            Assert.Equal(JsonValueKind.Null, sample.GetProperty("reason").ValueKind);
            Assert.Equal(3, sample.GetProperty("gcCounts").GetArrayLength());
        }
        Assert.Equal(4, row.GetProperty("glyphCount").GetInt32());
        Assert.Equal(1, row.GetProperty("matchCount").GetInt32());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionReadinessBindsPreparedInputToTheActualChildPid()
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(FlateMeasurementTests.Repository(), "tools", "OpenNetPdf.Tools.Measurements",
            "bin", "Release", "net10.0", "PdfLibrary.Measurements.dll"));
        start.ArgumentList.Add("--extract-single"); start.ArgumentList.Add("simple-short");
        start.Environment["PDFLIBRARY_MEASUREMENT_READY"] = "1";
        using var child = Process.Start(start)!;
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(120));
        var stdout = child.StandardOutput.ReadToEndAsync(watchdog.Token);
        var stderr = child.StandardError.ReadToEndAsync(watchdog.Token);
        try
        {
            await child.WaitForExitAsync(watchdog.Token);
            Assert.Equal(0, child.ExitCode);
            using var ready = JsonDocument.Parse(await stderr);
            using var row = JsonDocument.Parse(await stdout);
            Assert.Equal("ready", ready.RootElement.GetProperty("recordKind").GetString());
            Assert.Equal(child.Id, ready.RootElement.GetProperty("processId").GetInt32());
            Assert.Equal(child.Id, row.RootElement.GetProperty("processId").GetInt32());
            Assert.Equal("5634DED45DD28F00B2B25F8F08A9DBA45143AD3F4C199395DCBF63E07E7B2A75", row.RootElement.GetProperty("inputSha256").GetString());
            Assert.Equal(0, row.RootElement.GetProperty("sampleIndex").GetInt32());
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                // Cleanup must finish even when the test token caused the primary cancellation.
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await child.WaitForExitAsync(cleanup.Token);
            }
            try { await Task.WhenAll(stdout, stderr); } catch (OperationCanceledException) { }
        }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("--extract-warm", "arbitrary-profile")]
    [InlineData("--extract-single", "arbitrary-profile")]
    public async Task ExtractionModesRejectNamesOutsideTheClosedProfiles(string mode, string profile)
    {
        var result = await FlateMeasurementTests.Invoke(mode, profile);
        Assert.Equal(2, result.ExitCode); Assert.Equal("", result.Stdout);
        using var error = JsonDocument.Parse(result.Stderr);
        Assert.Equal("InvalidArguments", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, error.RootElement.GetProperty("completedOperations").GetInt32());
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple-short")]
    [InlineData("identity-short")]
    [InlineData("simple-long")]
    [InlineData("identity-long")]
    [InlineData("form-short")]
    [InlineData("form-repeated")]
    public async Task EveryExtractionWarmProfileFitsTheExistingOwnedPipeCap(string profile)
    {
        var result = await FlateMeasurementTests.Invoke("--extract-warm", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(result.Stdout), 1, 1048576);
        Assert.Equal(35, result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionWarmRunsThirtyFiveIndexedWorkflowsInOneProcess()
    {
        var result = await FlateMeasurementTests.Invoke("--extract-warm", "simple-short");
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(result.Stdout), 1, 1048576);
        var rows = result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line)).ToArray();
        try
        {
            Assert.Equal(35, rows.Length);
            Assert.Single(rows.Select(row => row.RootElement.GetProperty("processId").GetInt32()).Distinct());
            for (var index = 0; index < rows.Length; index++)
            {
                var row = rows[index].RootElement;
                Assert.Equal(index, row.GetProperty("sampleIndex").GetInt32());
                Assert.Equal(index < 5 ? "warmup" : "warm", row.GetProperty("phase").GetString());
                Assert.Equal("extraction-reader-timing", row.GetProperty("recordKind").GetString());
                Assert.True(row.GetProperty("twoReparses").GetBoolean());
                Assert.Equal("809CFB4822DE55A108C1BAA41121F637D3A685693302CB705C534EB271E6707C", row.GetProperty("glyphDigest").GetString());
                Assert.Equal(6, row.GetProperty("operationTimings").GetArrayLength());
            }
        }
        finally { foreach (var row in rows) row.Dispose(); }
    }

    [Theory(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    [InlineData("simple-short")]
    [InlineData("identity-short")]
    [InlineData("simple-long")]
    [InlineData("identity-long")]
    [InlineData("form-short")]
    [InlineData("form-repeated")]
    public async Task EveryExtractionSinglePreservesIndependentLiteralDomains(string profile)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(FlateMeasurementTests.Repository(),
            "tests", "fixtures", "I12", "extraction-measurement-profiles-v3.json")));
        var expected = manifest.RootElement.GetProperty("profiles").EnumerateArray()
            .Single(row => row.GetProperty("profile").GetString() == profile);
        var result = await FlateMeasurementTests.Invoke("--extract-single", profile);
        Assert.Equal(0, result.ExitCode); Assert.Equal("", result.Stderr);
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(result.Stdout), 1, 1048576);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        foreach (var field in new[] { "inputBytes", "inputSha256", "callerInputCapacity" })
            Assert.Equal(expected.GetProperty(field).GetRawText(), row.GetProperty(field).GetRawText());
        Assert.Equal(expected.GetProperty("expectedUtf16Units").GetInt32(), row.GetProperty("textCodeUnits").GetInt32());
        Assert.Equal(expected.GetProperty("expectedGlyphs").GetInt32(), row.GetProperty("glyphCount").GetInt32());
        Assert.Equal(expected.GetProperty("expectedMatches").GetInt32(), row.GetProperty("matchCount").GetInt32());
        Assert.Equal(expected.GetProperty("expectedGlyphDigest").GetString(), row.GetProperty("glyphDigest").GetString());
        Assert.Equal(expected.GetProperty("expectedMatchDigest").GetString(), row.GetProperty("matchDigest").GetString());
        Assert.Equal(expected.GetProperty("expectedTextUtf8Sha256").GetString(), row.GetProperty("textDigest").GetString());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExtractionSingleReportsReaderReparseSearchAndCleanupWindows()
    {
        var result = await FlateMeasurementTests.Invoke("--extract-single", "simple-short");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Stderr);
        using var json = JsonDocument.Parse(result.Stdout);
        var row = json.RootElement;
        Assert.Equal(8, row.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("extraction-reader-timing", row.GetProperty("recordKind").GetString());
        Assert.Equal("simple-short", row.GetProperty("profile").GetString());
        Assert.Equal(47926, row.GetProperty("inputBytes").GetInt32());
        Assert.Equal(4, row.GetProperty("textCodeUnits").GetInt32());
        Assert.Equal(4, row.GetProperty("glyphCount").GetInt32());
        Assert.Equal(1, row.GetProperty("matchCount").GetInt32());
        Assert.Equal("809CFB4822DE55A108C1BAA41121F637D3A685693302CB705C534EB271E6707C", row.GetProperty("glyphDigest").GetString());
        Assert.Equal("DA37C6FBB3D698EC93301F7769B6EE359748B75D4205A5B297EE403A3B4061B4", row.GetProperty("matchDigest").GetString());
        Assert.Equal(new[] { "open", "extract-a", "extract-b", "search", "consume-results", "cleanup" },
            row.GetProperty("operationTimings").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("heapSamples").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("timingReason").ValueKind);
        Assert.Equal("TimingRun", row.GetProperty("heapReason").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("actualAccountedStorageBytes").ValueKind);
        Assert.Equal("PrivateCounterUnavailable", row.GetProperty("privateCounterReason").GetString());
    }
}
