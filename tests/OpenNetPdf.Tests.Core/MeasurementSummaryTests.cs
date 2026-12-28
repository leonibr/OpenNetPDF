using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class MeasurementSummaryTests(ITestOutputHelper output)
{
    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ReviewedEnvironmentMustMatchItsHistoricalCaptureSnapshot()
    {
        var original = Path.Combine(Repository(), "docs/implementation/evidence/I03-03e-reviewed-bundle");
        var directory = Path.Combine(Path.GetTempPath(), "pdf-summary-environment-" + Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.GetFiles(original, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "summary.json") continue;
            var target = Path.Combine(directory, Path.GetRelativePath(original, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target);
        }
        var environmentPath = Path.Combine(directory, "latency/environment.json");
        var environment = JsonNode.Parse(File.ReadAllText(environmentPath))!;
        Assert.Equal(55, environment["cpuLoadPercent"]!.GetValue<int>());
        environment["cpuLoadPercent"] = 0; File.WriteAllText(environmentPath, environment.ToJsonString());
        var inputPath = Path.Combine(directory, "summary-input.json");
        var input = JsonNode.Parse(File.ReadAllText(inputPath))!;
        var declaration = input["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == "latency/environment.json")!;
        var bytes = File.ReadAllBytes(environmentPath);
        declaration["bytes"] = bytes.Length; declaration["sha256"] = Convert.ToHexString(SHA256.HashData(bytes));
        File.WriteAllText(inputPath, input.ToJsonString());
        var before = RawHashes(directory);
        var result = await Invoke(directory);
        Assert.Equal(1, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        Assert.Equal(before.OrderBy(p => p.Key), RawHashes(directory).OrderBy(p => p.Key));
        AssertSafeFailure(result.Stdout, result.Stderr);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task ExistingSummarySentinelIsNeverOverwritten()
    {
        var directory = CreateBundle();
        var sentinel = new byte[] { 0, 1, 127, 255, 10 };
        var path = Path.Combine(directory, "summary.json"); File.WriteAllBytes(path, sentinel);
        var before = RawHashes(directory);
        var result = await Invoke(directory);
        Assert.Equal(1, result.ExitCode);
        Assert.Equal(sentinel, File.ReadAllBytes(path));
        Assert.Equal(before.OrderBy(p => p.Key), RawHashes(directory).OrderBy(p => p.Key));
        AssertSafeFailure(result.Stdout, result.Stderr);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task InconsistentSourceDeclarationIsRefusedWithoutRepair()
    {
        var directory = CreateBundle();
        var path = Path.Combine(directory, "summary-input.json");
        var input = JsonNode.Parse(File.ReadAllText(path))!;
        input["latency"]!["sourceFiles"]![0]!["sha256"] = new string('0', 64);
        File.WriteAllText(path, input.ToJsonString());
        var before = RawHashes(directory);
        var result = await Invoke(directory);
        Assert.Equal(1, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        Assert.Equal(before.OrderBy(p => p.Key), RawHashes(directory).OrderBy(p => p.Key));
        AssertSafeFailure(result.Stdout, result.Stderr);
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task IncompleteOperationDatasetIsRefusedWithoutChangingEvidence()
    {
        var directory = CreateBundle();
        var relative = "latency/child-05.stdout.jsonl";
        var path = Path.Combine(directory, relative);
        File.WriteAllLines(path, File.ReadAllLines(path).Skip(1));
        var inputPath = Path.Combine(directory, "summary-input.json");
        var input = JsonNode.Parse(File.ReadAllText(inputPath))!;
        var declaration = input["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == relative)!;
        var bytes = File.ReadAllBytes(path);
        declaration["bytes"] = bytes.Length; declaration["sha256"] = Convert.ToHexString(SHA256.HashData(bytes));
        File.WriteAllText(inputPath, input.ToJsonString());
        var before = RawHashes(directory);
        var result = await Invoke(directory);
        Assert.Equal(1, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(directory, "summary.json")));
        Assert.Equal(before.OrderBy(p => p.Key), RawHashes(directory).OrderBy(p => p.Key));
        AssertSafeFailure(result.Stdout, result.Stderr);
    }

    private static void AssertSafeFailure(string stdout, string stderr)
    {
        Assert.Equal("", stdout);
        using var json = JsonDocument.Parse(stderr);
        Assert.Equal("InvalidEvidence", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(new[] { "code", "completedOperations", "failedSampleIndex", "recordKind", "schemaVersion" }, json.RootElement.EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact(Skip = R1MeasurementQuarantine.Reason, Timeout = 130000)]
    public async Task CompleteSyntheticBundleReportsIndependentWorkedStatistics()
    {
        var directory = CreateBundle();
        var before = RawHashes(directory);
        var result = await Invoke(directory);
        Assert.Equal(0, result.ExitCode);
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "summary.json")));
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("experiment-summary", root.GetProperty("recordKind").GetString());
        Assert.Equal("synthetic", root.GetProperty("provenanceKind").GetString());
        var groups = root.GetProperty("groups");
        var cold = groups.GetProperty("cold").GetProperty("elapsedTicks");
        Assert.Equal(5, cold.GetProperty("n").GetInt32());
        Assert.Equal(1, cold.GetProperty("min").GetInt64()); Assert.Equal(100, cold.GetProperty("max").GetInt64());
        Assert.Equal(3m, cold.GetProperty("median").GetDecimal()); Assert.Equal(100, cold.GetProperty("p95").GetInt64());
        var warm = groups.GetProperty("warm");
        Assert.Equal(150, warm.GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        Assert.Equal(75.5m, warm.GetProperty("elapsedTicks").GetProperty("median").GetDecimal());
        Assert.Equal(143, warm.GetProperty("elapsedTicks").GetProperty("p95").GetInt64());
        Assert.Equal(151m, warm.GetProperty("cpuTicks").GetProperty("median").GetDecimal());
        Assert.Equal(286, warm.GetProperty("cpuTicks").GetProperty("p95").GetInt64());
        Assert.Equal(1000, warm.GetProperty("allocatedBytes").GetProperty("median").GetDecimal());
        Assert.Equal(25, groups.GetProperty("warmup").GetProperty("elapsedTicks").GetProperty("n").GetInt32());
        var processes = groups.GetProperty("warmProcesses").EnumerateArray().ToArray();
        Assert.Equal(new[] { 15.5m, 45.5m, 75.5m, 105.5m, 135.5m }, processes.Select(p => p.GetProperty("counters").GetProperty("elapsedTicks").GetProperty("median").GetDecimal()));
        Assert.Equal(new long[] { 29, 59, 89, 119, 149 }, processes.Select(p => p.GetProperty("counters").GetProperty("elapsedTicks").GetProperty("p95").GetInt64()));
        Assert.Equal(5, root.GetProperty("heap").GetProperty("sampleMaxBytes").GetProperty("n").GetInt32());
        Assert.Equal(50m, root.GetProperty("heap").GetProperty("sampleMaxBytes").GetProperty("median").GetDecimal());
        Assert.Equal(5, root.GetProperty("heap").GetProperty("stages").GetArrayLength());
        Assert.Equal("cpuSeconds = cpuTicks / 10000000", root.GetProperty("methods").GetProperty("cpuConversion").GetString());
        Assert.Empty(root.GetProperty("exclusions").EnumerateArray());
        Assert.NotEmpty(root.GetProperty("limitations").EnumerateArray());
        var reportingTool = root.GetProperty("reportingTool");
        Assert.Equal("embedded-build-inputs", reportingTool.GetProperty("sourceProof").GetString());
        var assembly = reportingTool.GetProperty("assemblyFile");
        Assert.Equal("measured", assembly.GetProperty("status").GetString());
        Assert.Equal("PdfLibrary.Measurements.dll", assembly.GetProperty("basename").GetString());
        var binary = File.ReadAllBytes(Path.Combine(Repository(), "tools/OpenNetPdf.Tools.Measurements/bin/Release/net10.0/PdfLibrary.Measurements.dll"));
        Assert.Equal(binary.Length, assembly.GetProperty("bytes").GetInt64());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(binary)), assembly.GetProperty("sha256").GetString());
        var reportingSources = reportingTool.GetProperty("sourceIdentities").EnumerateArray().ToArray();
        Assert.Equal(Directory.GetFiles(Path.Combine(Repository(), "tools/OpenNetPdf.Tools.Measurements"), "*.cs").Length, reportingSources.Length);
        foreach (var reportingSource in reportingSources)
        {
            var actual = File.ReadAllBytes(Path.Combine(Repository(), "tools/OpenNetPdf.Tools.Measurements", reportingSource.GetProperty("name").GetString()!));
            Assert.Equal(actual.Length, reportingSource.GetProperty("bytes").GetInt32());
            Assert.Equal(Convert.ToHexString(SHA256.HashData(actual)), reportingSource.GetProperty("sha256").GetString());
        }
        Assert.Equal(before.OrderBy(p => p.Key), RawHashes(directory).OrderBy(p => p.Key));
        Assert.Equal("", result.Stderr);
    }

    // Synthetic counters are literal inputs, not measured observations. Existing accepted
    // schemas supply shape only; expected statistics above are independent worked values.
    private static string CreateBundle()
    {
        var repository = Repository();
        var directory = Path.Combine(Path.GetTempPath(), "pdf-summary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var files = new JsonArray();
        void Add(string path, string role)
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory, path));
            files.Add(new JsonObject { ["path"] = path, ["originalPath"] = null, ["role"] = role,
                ["sha256"] = Convert.ToHexString(SHA256.HashData(bytes)), ["bytes"] = bytes.Length });
        }
        void Write(string path, JsonNode value, string role)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(directory, path))!);
            File.WriteAllText(Path.Combine(directory, path), value.ToJsonString()); Add(path, role);
        }
        Directory.CreateDirectory(Path.Combine(directory, "source"));
        var sourceFiles = new JsonArray(); var snapshotFiles = new JsonArray();
        var sourceNames = new[] { "global.json", "Directory.Build.props", "Directory.Packages.props", "src/OpenNetPdf/packages.lock.json", "tests/OpenNetPdf.Tests.Core/packages.lock.json", "tests/OpenNetPdf.Tests.Web/packages.lock.json", "tests/fixtures/I00/blank-letter.pdf" }
            .Concat(Directory.GetFiles(Path.Combine(repository, "src/OpenNetPdf"), "*.cs").Concat(Directory.GetFiles(Path.Combine(repository, "tools/OpenNetPdf.Tools.Measurements"), "*.cs")).Select(p => Path.GetRelativePath(repository, p).Replace('\\', '/'))).ToArray();
        for (var i = 0; i < sourceNames.Length; i++)
        {
            var archive = $"source/{i:000}.bin";
            File.Copy(Path.Combine(repository, sourceNames[i]), Path.Combine(directory, archive)); Add(archive, "archived-source");
            var bytes = File.ReadAllBytes(Path.Combine(directory, archive)); var hash = Convert.ToHexString(SHA256.HashData(bytes));
            sourceFiles.Add(new JsonObject { ["originalPath"] = sourceNames[i], ["sha256"] = hash, ["bytes"] = bytes.Length, ["archivedPath"] = archive });
            snapshotFiles.Add(new JsonObject { ["path"] = sourceNames[i], ["sha256"] = hash, ["bytes"] = bytes.Length });
        }
        var snapshot = new JsonObject { ["files"] = snapshotFiles };
        Write("source.json", snapshot, "source-snapshot");
        var latencyRoot = Path.Combine(repository, "docs/implementation/evidence/I03-03c-worker-run");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(latencyRoot, "manifest.json")))!;
        manifest["environment"]!["sourceIdentities"] = snapshot["files"]!.DeepClone();
        Write("latency/manifest.json", manifest, "latency-manifest");
        var children = new JsonArray();
        var coldValues = new long[] { 1, 2, 3, 4, 100 };
        for (var child = 0; child < 10; child++)
        {
            var stem = $"child-{child:00}";
            var rows = File.ReadAllLines(Path.Combine(latencyRoot, stem + ".stdout.jsonl")).Select(s => JsonNode.Parse(s)!).ToArray();
            for (var index = 0; index < rows.Length; index++)
            {
                var elapsed = child < 5 ? coldValues[child] : index < 5 ? 9999 : (child - 5) * 30 + index - 4;
                rows[index]["elapsedTicks"] = elapsed; rows[index]["cpuTicks"] = child < 5 ? 10 : 2 * elapsed;
                rows[index]["allocatedBytes"] = 1000; rows[index]["gcCounts"] = new JsonArray(0, 0, 0);
            }
            var prefix = "latency/" + stem;
            File.WriteAllText(Path.Combine(directory, prefix + ".stdout.jsonl"), string.Join('\n', rows.Select(r => r.ToJsonString())) + "\n"); Add(prefix + ".stdout.jsonl", "latency-stdout");
            foreach (var (suffix, role) in new[] { ("stderr.txt", "latency-stderr"), ("status.json", "latency-status"), ("observer.jsonl", "latency-observer") })
            {
                File.Copy(Path.Combine(latencyRoot, stem + "." + suffix), Path.Combine(directory, prefix + "." + suffix)); Add(prefix + "." + suffix, role);
            }
            children.Add(new JsonObject { ["childIndex"] = child, ["stdoutPath"] = prefix + ".stdout.jsonl", ["stderrPath"] = prefix + ".stderr.txt", ["statusPath"] = prefix + ".status.json", ["observerPath"] = prefix + ".observer.jsonl" });
        }
        var heapRoot = Path.Combine(repository, "docs/implementation/evidence/I03-03d-heap-run");
        Write("heap/collection.json", JsonNode.Parse(File.ReadAllText(Path.Combine(heapRoot, "collection.json")))!, "heap-collection");
        Write("heap/environment.json", JsonNode.Parse(File.ReadAllText(Path.Combine(heapRoot, "environment.json")))!, "environment");
        var heapChildren = new JsonArray();
        for (var child = 0; child < 5; child++)
        {
            var stem = $"heap-child-{child:00}"; var prefix = "heap/" + stem;
            var row = JsonNode.Parse(File.ReadAllText(Path.Combine(heapRoot, stem + ".jsonl")))!;
            for (var stage = 0; stage < 5; stage++) row["heapSamples"]![stage]!["bytes"] = (stage + 1) * 10;
            File.WriteAllText(Path.Combine(directory, prefix + ".jsonl"), row.ToJsonString() + "\n"); Add(prefix + ".jsonl", "heap-stdout");
            foreach (var (suffix, role) in new[] { ("stderr.txt", "heap-stderr"), ("status.json", "heap-process") })
            { File.Copy(Path.Combine(heapRoot, stem + "." + suffix), Path.Combine(directory, prefix + "." + suffix)); Add(prefix + "." + suffix, role); }
            heapChildren.Add(new JsonObject { ["childIndex"] = child, ["stdoutPath"] = prefix + ".jsonl", ["stderrPath"] = prefix + ".stderr.txt", ["processPath"] = prefix + ".status.json" });
        }
        JsonObject Group(string manifestPath, string? environment, JsonArray groupChildren) => new()
        { ["manifestPath"] = manifestPath, ["environmentPath"] = environment, ["environmentReason"] = environment is null ? "EmbeddedManifestEnvironment" : null,
            ["sourceSnapshotPath"] = "source.json", ["sourceByteProof"] = "archived", ["reviewReceiptPath"] = null,
            ["children"] = groupChildren, ["sourceFiles"] = sourceFiles.DeepClone() };
        File.WriteAllText(Path.Combine(directory, "summary-input.json"), new JsonObject { ["schemaVersion"] = 1, ["recordKind"] = "summary-input", ["provenanceKind"] = "synthetic",
            ["latency"] = Group("latency/manifest.json", null, children), ["heap"] = Group("heap/collection.json", "heap/environment.json", heapChildren), ["files"] = files }.ToJsonString());
        return directory;
    }

    private static Dictionary<string, string> RawHashes(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
        .Where(p => Path.GetFileName(p) != "summary.json").ToDictionary(p => Path.GetRelativePath(directory, p), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
    private static string Repository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props"))) directory = directory.Parent;
        return directory!.FullName;
    }
    private async Task<(int ExitCode, string Stdout, string Stderr)> Invoke(string directory)
    {
        var binary = Path.Combine(Repository(), "tools/OpenNetPdf.Tools.Measurements/bin/Release/net10.0/PdfLibrary.Measurements.dll");
        Assert.True(File.Exists(binary));
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(binary); start.ArgumentList.Add("--summarize"); start.ArgumentList.Add(directory);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"; start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1"; start.Environment.Remove("PDFLIBRARY_MEASUREMENT_READY");
        using var child = Process.Start(start)!;
        var stdout = child.StandardOutput.ReadToEndAsync(); var stderr = child.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(120));
        try { await child.WaitForExitAsync(timeout.Token); }
        finally { if (!child.HasExited) { child.Kill(true); Assert.True(child.WaitForExit(10000)); } }
        var result = (child.ExitCode, await stdout, await stderr);
        output.WriteLine($"PID={child.Id}; exited={child.HasExited}; exitCode={child.ExitCode}; fixture={directory}; {result.Item2}; {result.Item3}");
        return result;
    }
}
