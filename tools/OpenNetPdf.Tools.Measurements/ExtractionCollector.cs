using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using System.Text.Json;
using OpenNetPdf;

internal static class ExtractionCollector
{
    internal const string ManifestHash = "9DF8E68ECA40EDA0D9546B0EF26385960BA61CF7579EE76C9FC19EE3FA8A67A0";
    internal sealed record PreparedInput(byte[] Input, JsonElement Recipe, string Query, object Host,
        string FixtureManifestSha256, string ProofIndexSha256, string SemanticProofSha256);
    internal static bool IsProfile(string profile) => profile is "simple-short" or "identity-short" or
        "simple-long" or "identity-long" or "form-short" or "form-repeated";

    internal static PreparedInput Load(string profile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        byte[] Read(string path, int maximum, string expected)
        {
            var full = Path.Combine(root.FullName, path);
            for (FileSystemInfo? item = new FileInfo(full); item is not null;
                 item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            using var stream = File.OpenRead(full);
            if (stream.Length <= 0 || stream.Length > maximum) throw new InvalidDataException();
            var bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidDataException();
            return bytes;
        }
        using var manifest = JsonDocument.Parse(Read("tests/fixtures/I12/extraction-measurement-profiles-v3.json", 1048576, ManifestHash));
        var recipe = manifest.RootElement.GetProperty("profiles").EnumerateArray()
            .Single(row => row.GetProperty("profile").GetString() == profile).Clone();
        var input = Read(recipe.GetProperty("input").GetString()!, 262144, recipe.GetProperty("inputSha256").GetString()!);
        if (input.Length != recipe.GetProperty("inputBytes").GetInt32()) throw new InvalidDataException();
        var query = recipe.GetProperty("query").GetString()!;
        const string proofIndexHash = "F774EAAE4914FA2FC640D53EFBB2CC52D44C51C6883C62677FEAEC74A19356C8";
        using var proofIndex = JsonDocument.Parse(Read("tests/fixtures/I12/extraction-proof-partition-index.json", 4194304, proofIndexHash));
        var index = proofIndex.RootElement;
        var semanticHash = index.GetProperty("canonicalCombinedSemanticSha256").GetString()!;
        if (semanticHash != "34F7A96F15530EB447F6DE80997B6EBA15CF1051A4A155CD85908D5C25934EF6"
            || index.GetProperty("originalProof").GetProperty("sha256").GetString() != recipe.GetProperty("proofSha256").GetString())
            throw new InvalidDataException();
        long partBytes = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in index.GetProperty("parts").EnumerateArray())
        {
            var path = part.GetProperty("path").GetString()!;
            if (!path.StartsWith("extraction-proof-parts/", StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal)
                || path.Contains('\\') || !names.Add(path)) throw new InvalidDataException();
            var bytes = Read("tests/fixtures/I12/" + path, 4194304, part.GetProperty("sha256").GetString()!);
            if (bytes.Length != part.GetProperty("bytes").GetInt32()) throw new InvalidDataException();
            partBytes = checked(partBytes + bytes.Length);
        }
        if (names.Count != 7 || partBytes != index.GetProperty("partBytesTotal").GetInt64() || partBytes > 67108864)
            throw new InvalidDataException();
        _ = ExtractionProofPartition.Validate(name =>
        {
            token.ThrowIfCancellationRequested();
            if (name == "extraction-proof-partition-index.json")
                return Read("tests/fixtures/I12/" + name, 4194304, proofIndexHash);
            var part = index.GetProperty("parts").EnumerateArray().Single(row => row.GetProperty("path").GetString() == name);
            return Read("tests/fixtures/I12/" + name, 4194304, part.GetProperty("sha256").GetString()!);
        });
        return new(input, recipe, query, MultipageExperiment.Host(), ManifestHash, proofIndexHash, semanticHash);
    }

    internal static object Collect(string profile, PreparedInput prepared, string phase, int index, CancellationToken token, bool heap = false)
    {
        token.ThrowIfCancellationRequested();
        var input = prepared.Input; var recipe = prepared.Recipe; var query = prepared.Query;
        using var source = new MemoryStream(input, writable: false);
        var open = new PdfOpenOptions { MaxInputBytes = 262144, LeaveOpen = true };
        var extraction = new PdfTextExtractionOptions(); var search = new PdfTextSearchOptions();
        var host = prepared.Host;
        using var process = Process.GetCurrentProcess();
        var timings = new List<object>(6);
        var samples = heap ? new List<object>(7) : null;
        PdfDocument? document = null; PdfPageText? first = null; PdfPageText? second = null;
        IReadOnlyList<PdfTextMatch>? matches = null;
        string? textDigest = null; string? glyphDigest = null; string? matchDigest = null;
        var units = 0; var glyphCount = 0; var matchCount = 0;
        var capturedUtc = DateTimeOffset.UtcNow;
        var gcBefore = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var cpuBefore = process.TotalProcessorTime.Ticks;
        var allocationBefore = GC.GetTotalAllocatedBytes(precise: true);
        var started = Stopwatch.GetTimestamp();
        void Probe(string stage)
        {
            if (!heap) return;
            token.ThrowIfCancellationRequested();
            var at = Stopwatch.GetTimestamp(); long? bytes = null; string? reason = null;
            try { bytes = GC.GetTotalMemory(forceFullCollection: false); }
            catch (Exception) { reason = "ManagedEstimateUnavailable"; }
            samples!.Add(new { stage, status = bytes.HasValue ? "measured" : "unavailable", bytes, reason,
                timestampTicks = at - started, probeTicks = Stopwatch.GetTimestamp() - at,
                gcCounts = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) } });
        }
        void Window(string name, Action action)
        {
            token.ThrowIfCancellationRequested(); var at = Stopwatch.GetTimestamp(); action();
            if (!heap) timings.Add(new { name, elapsedTicks = Stopwatch.GetTimestamp() - at });
        }
        try
        {
            Probe("before-open");
            Window("open", () => document = PdfDocument.Open(source, open, token));
            Probe("after-open");
            Window("extract-a", () => first = document!.GetPageText(0, extraction, token));
            Probe("after-extract-a");
            Window("extract-b", () => second = document!.GetPageText(0, extraction, token));
            Probe("after-extract-b");
            Window("search", () => matches = second!.FindText(query, search, token));
            Probe("after-search");
            Window("consume-results", () =>
            {
                textDigest = ExtractionResultDigest.Text(second!.Text);
                glyphDigest = ExtractionResultDigest.Glyphs(second);
                matchDigest = ExtractionResultDigest.Matches(matches!);
                if (ExtractionResultDigest.Text(first!.Text) != textDigest || ExtractionResultDigest.Glyphs(first) != glyphDigest)
                    throw new InvalidDataException();
                units = second.Text.Length; glyphCount = second.Glyphs.Count; matchCount = matches!.Count;
            });
            Window("cleanup", () =>
            {
                document!.Dispose(); document = null; source.Dispose();
                Probe("after-owner-dispose");
                GC.KeepAlive(first); GC.KeepAlive(second); GC.KeepAlive(matches);
                first = null; second = null; matches = null;
                Probe("after-results-release");
            });
        }
        finally { document?.Dispose(); }
        GC.KeepAlive(input); GC.KeepAlive(recipe); GC.KeepAlive(query);
        var elapsedTicks = Stopwatch.GetTimestamp() - started;
        var cpuTicks = process.TotalProcessorTime.Ticks - cpuBefore;
        var allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocationBefore;
        var gcCounts = new[] { GC.CollectionCount(0) - gcBefore[0], GC.CollectionCount(1) - gcBefore[1], GC.CollectionCount(2) - gcBefore[2] };
        token.ThrowIfCancellationRequested();
        if (textDigest != recipe.GetProperty("expectedTextUtf8Sha256").GetString() || glyphDigest != recipe.GetProperty("expectedGlyphDigest").GetString()
            || matchDigest != recipe.GetProperty("expectedMatchDigest").GetString() || units != recipe.GetProperty("expectedUtf16Units").GetInt32()
            || glyphCount != recipe.GetProperty("expectedGlyphs").GetInt32() || matchCount != recipe.GetProperty("expectedMatches").GetInt32()) throw new InvalidDataException();
        return new
        {
            schemaVersion = 8, recordKind = heap ? "extraction-reader-heap" : "extraction-reader-timing", profile, phase, sampleIndex = index,
            processId = Environment.ProcessId, capturedUtc, runtimeVersion = Environment.Version.ToString(), host,
            gcServer = GCSettings.IsServerGC, stopwatchFrequency = Stopwatch.Frequency, outcome = "success",
            inputBytes = input.Length, inputSha256 = recipe.GetProperty("inputSha256"),
            fixtureManifestSha256 = ManifestHash, fixtureProofSha256 = recipe.GetProperty("proofSha256"),
            fixtureProofIndexSha256 = prepared.ProofIndexSha256, fixtureSemanticProofSha256 = prepared.SemanticProofSha256,
            textCodeUnits = units, glyphCount, matchCount, textDigest, glyphDigest, matchDigest,
            openOptions = recipe.GetProperty("openOptions"), extractionOptions = recipe.GetProperty("extractionOptions"), searchOptions = recipe.GetProperty("searchOptions"),
            callerInputCapacity = input.Length, twoReparses = true, operationTimings = heap ? null : timings,
            wholeWorkflow = heap ? null : (object)new { elapsedTicks, cpuTicks, cpuTickNanoseconds = 100, allocatedBytes, gcCounts },
            heapSamples = samples, heapReason = heap ? null : "TimingRun", timingReason = heap ? "HeapInstrumentedRun" : null,
            method = heap ? "GC.GetTotalMemory(false)" : null,
            heapQualification = heap ? "Process-wide managed estimates, not object ownership or physical peak. Both detached results/matches remain live through owner disposal; their references are dropped before final probe. Caller input/recipe/query retained; no forced GC." : null,
            actualAccountedStorageBytes = (long?)null,
            exactPrivateWork = (long?)null, privateCounterReason = "PrivateCounterUnavailable",
            exactDecodedLifetimeBytes = (long?)null, exactFormInvocations = (long?)null,
            counterPlacement = "Prepared borrowed input/options/wrapper/host outside whole; instrumented reader plus caller digest consumption, elapsed delegates and records, token checks and KeepAlive. Projection after counters. Process-wide allocation/CPU, no phase attribution or overhead subtraction.",
            reportingTool = new { assemblyFile = MeasurementSummary.ReportingAssembly(), sourceIdentities = MeasurementSummary.ReportingSources(), sourceProof = "embedded-build-inputs" }
        };
    }
}
