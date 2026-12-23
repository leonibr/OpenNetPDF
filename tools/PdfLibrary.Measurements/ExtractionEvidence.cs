using System.Text.Json;

internal static class ExtractionEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string profile,
        ExtractionCollector.PreparedInput? archived = null)
    {
        void Require(bool condition) => MultipageEvidence.Require(condition);
        Require(pid > 0 && ExtractionCollector.IsProfile(profile) && mode is "--extract-single" or "--extract-warm" or "--extract-heap");
        var warm = mode == "--extract-warm"; var heap = mode == "--extract-heap";
        Require(lines.Length == (warm ? 35 : 1));
        var prepared = archived ?? ExtractionCollector.Load(profile, CancellationToken.None); var recipe = prepared.Recipe;
        foreach (var (line, index) in lines.Select((line, index) => (line, index)))
        {
            using var json = JsonDocument.Parse(line); var row = json.RootElement;
            Require(row.GetProperty("schemaVersion").GetInt32() == 8 && row.GetProperty("recordKind").GetString() == (heap ? "extraction-reader-heap" : "extraction-reader-timing") &&
                row.GetProperty("profile").GetString() == profile && row.GetProperty("processId").GetInt32() == pid && row.GetProperty("sampleIndex").GetInt32() == index &&
                row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") && row.GetProperty("outcome").GetString() == "success");
            Require(row.GetProperty("fixtureManifestSha256").GetString() == prepared.FixtureManifestSha256 &&
                row.GetProperty("fixtureProofSha256").GetString() == recipe.GetProperty("proofSha256").GetString() &&
                row.GetProperty("fixtureProofIndexSha256").GetString() == prepared.ProofIndexSha256 && row.GetProperty("fixtureSemanticProofSha256").GetString() == prepared.SemanticProofSha256);
            foreach (var field in new[] { "inputBytes", "inputSha256", "callerInputCapacity", "openOptions", "extractionOptions", "searchOptions" })
                Require(JsonElement.DeepEquals(row.GetProperty(field), recipe.GetProperty(field)));
            foreach (var (actual, expected) in new[] { ("textCodeUnits", "expectedUtf16Units"), ("glyphCount", "expectedGlyphs"), ("matchCount", "expectedMatches"),
                ("textDigest", "expectedTextUtf8Sha256"), ("glyphDigest", "expectedGlyphDigest"), ("matchDigest", "expectedMatchDigest") })
                Require(JsonElement.DeepEquals(row.GetProperty(actual), recipe.GetProperty(expected)));
            Require(row.GetProperty("twoReparses").GetBoolean() && row.GetProperty("privateCounterReason").GetString() == "PrivateCounterUnavailable");
            foreach (var name in new[] { "actualAccountedStorageBytes", "exactPrivateWork", "exactDecodedLifetimeBytes", "exactFormInvocations" })
                Require(row.GetProperty(name).ValueKind == JsonValueKind.Null);
            Require(row.GetProperty("stopwatchFrequency").GetInt64() > 0 && !string.IsNullOrWhiteSpace(row.GetProperty("runtimeVersion").GetString()));
            var host = row.GetProperty("host");
            Require(host.GetProperty("runtimeVersion").GetString() == row.GetProperty("runtimeVersion").GetString() && host.GetProperty("gcServer").GetBoolean() == row.GetProperty("gcServer").GetBoolean() &&
                !string.IsNullOrWhiteSpace(host.GetProperty("os").GetString()) && !string.IsNullOrWhiteSpace(host.GetProperty("architecture").GetString()) && host.GetProperty("processorCount").GetInt32() > 0);
            if (heap)
            {
                Require(row.GetProperty("operationTimings").ValueKind == JsonValueKind.Null && row.GetProperty("wholeWorkflow").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("timingReason").GetString() == "HeapInstrumentedRun" && row.GetProperty("heapReason").ValueKind == JsonValueKind.Null && row.GetProperty("method").GetString() == "GC.GetTotalMemory(false)");
                var stages = new[] { "before-open", "after-open", "after-extract-a", "after-extract-b", "after-search", "after-owner-dispose", "after-results-release" };
                var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray(); Require(samples.Length == 7); long previous = 0;
                for (var position = 0; position < 7; position++)
                {
                    var sample = samples[position]; var at = sample.GetProperty("timestampTicks").GetInt64();
                    Require(sample.GetProperty("stage").GetString() == stages[position] && at >= previous && sample.GetProperty("probeTicks").GetInt64() >= 0); previous = at;
                    Require(sample.GetProperty("gcCounts").GetArrayLength() == 3);
                    foreach (var count in sample.GetProperty("gcCounts").EnumerateArray()) Require(count.GetInt32() >= 0);
                    if (sample.GetProperty("status").GetString() == "measured") Require(sample.GetProperty("bytes").GetInt64() >= 0 && sample.GetProperty("reason").ValueKind == JsonValueKind.Null);
                    else Require(sample.GetProperty("status").GetString() == "unavailable" && sample.GetProperty("bytes").ValueKind == JsonValueKind.Null && sample.GetProperty("reason").GetString() == "ManagedEstimateUnavailable");
                }
            }
            else
            {
                Require(row.GetProperty("heapSamples").ValueKind == JsonValueKind.Null && row.GetProperty("heapReason").GetString() == "TimingRun" && row.GetProperty("timingReason").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("method").ValueKind == JsonValueKind.Null && row.GetProperty("heapQualification").ValueKind == JsonValueKind.Null);
                var stages = new[] { "open", "extract-a", "extract-b", "search", "consume-results", "cleanup" };
                var windows = row.GetProperty("operationTimings").EnumerateArray().ToArray(); Require(windows.Length == 6); long sum = 0;
                for (var position = 0; position < 6; position++)
                {
                    var elapsed = windows[position].GetProperty("elapsedTicks").GetInt64();
                    Require(windows[position].GetProperty("name").GetString() == stages[position] && elapsed >= 0 && sum <= long.MaxValue - elapsed); sum += elapsed;
                }
                var whole = row.GetProperty("wholeWorkflow"); Require(whole.GetProperty("elapsedTicks").GetInt64() >= sum && whole.GetProperty("cpuTicks").GetInt64() >= 0 &&
                    whole.GetProperty("allocatedBytes").GetInt64() >= 0 && whole.GetProperty("cpuTickNanoseconds").GetInt32() == 100 && whole.GetProperty("gcCounts").GetArrayLength() == 3);
                foreach (var count in whole.GetProperty("gcCounts").EnumerateArray()) Require(count.GetInt32() >= 0);
            }
        }
    }
}
