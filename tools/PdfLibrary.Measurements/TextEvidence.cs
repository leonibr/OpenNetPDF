using System.Text.Json;
using System.Text.Json.Nodes;

internal static class TextEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string profile,
        TextCollector.PreparedInput? archived = null)
    {
        void Require(bool condition) => MultipageEvidence.Require(condition);
        Require(pid > 0);
        Require(mode is "--text-single" or "--text-warm" or "--text-heap");
        var warm = mode == "--text-warm"; var heap = mode == "--text-heap";
        Require(lines.Length == (warm ? 35 : 1));
        var prepared = archived ?? TextCollector.Load(profile);
        foreach (var (line, index) in lines.Select((line, index) => (line, index)))
        {
            using var json = JsonDocument.Parse(line); var row = json.RootElement;
            Require(row.GetProperty("schemaVersion").GetInt32() == 7 &&
                row.GetProperty("recordKind").GetString() == (heap ? "text-writer-heap" : "text-writer-timing") &&
                row.GetProperty("profile").GetString() == profile && row.GetProperty("processId").GetInt32() == pid &&
                row.GetProperty("sampleIndex").GetInt32() == index &&
                row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") &&
                row.GetProperty("outcome").GetString() == "success");
            Require(row.GetProperty("fixtureManifestSha256").GetString() == "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0" &&
                row.GetProperty("fixtureProofSha256").GetString() == "D74A7EB4E342D33964CBE06555A770DE686A18F568E0ECC57BB6ACC18613FA53");
            foreach (var field in new[] { "fontBytes", "fontSha256", "textCodeUnits", "textUtf16BeSha256", "cidBytes", "cidSha256",
                "expectedExtractedTextSha256", "compression", "pageBox", "x", "y", "fontSize", "fontFile2Bytes", "cidMapBytes", "toUnicodeBytes",
                "declaredUsedFonts", "declaredCommandCount", "buildOptions", "fontOptions", "saveOptions" })
                Require(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty(field).GetRawText()), JsonNode.Parse(prepared.Recipe.GetProperty(field).GetRawText())));
            foreach (var (actual, expected) in new[] { ("outputBytes", "expectedOutputBytes"), ("outputSha256", "expectedOutputSha256") })
                Require(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty(actual).GetRawText()), JsonNode.Parse(prepared.Recipe.GetProperty(expected).GetRawText())));
            Require(row.GetProperty("actualAccountedStorageBytes").ValueKind == JsonValueKind.Null &&
                row.GetProperty("exactPrivateWork").ValueKind == JsonValueKind.Null &&
                row.GetProperty("privateCounterReason").GetString() == "PrivateCounterUnavailable");
            var caller = row.GetProperty("callerRetention");
            Require(caller.GetProperty("fontCapacity").GetInt32() == 46016 && caller.GetProperty("freshWrappersPerOperation").GetBoolean() &&
                caller.GetProperty("inputPositionBefore").GetInt32() == 0 && !caller.GetProperty("outputMayGrow").GetBoolean());
            foreach (var (field, expected) in new[] { ("outputCapacity", 262144), ("outputLengthBefore", 0), ("outputPositionBefore", 0) })
                Require(prepared.Text is null ? caller.GetProperty(field).ValueKind == JsonValueKind.Null : caller.GetProperty(field).GetInt32() == expected);
            Require(row.GetProperty("stopwatchFrequency").GetInt64() > 0 && !string.IsNullOrWhiteSpace(row.GetProperty("runtimeVersion").GetString()));
            var host = row.GetProperty("host");
            Require(host.GetProperty("runtimeVersion").GetString() == row.GetProperty("runtimeVersion").GetString() &&
                host.GetProperty("gcServer").GetBoolean() == row.GetProperty("gcServer").GetBoolean() &&
                !string.IsNullOrWhiteSpace(host.GetProperty("os").GetString()) &&
                !string.IsNullOrWhiteSpace(host.GetProperty("architecture").GetString()) && host.GetProperty("processorCount").GetInt32() > 0);
            if (prepared.Text is null)
                foreach (var name in new[] { "addPage", "drawText", "save" }) Require(row.GetProperty("absentPhases").GetProperty(name).GetString() == "RegistrationOnly");
            else Require(row.GetProperty("absentPhases").ValueKind == JsonValueKind.Null);
            if (heap)
            {
                Require(row.GetProperty("operationTimings").ValueKind == JsonValueKind.Null && row.GetProperty("wholeWorkflow").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("timingReason").GetString() == "HeapInstrumentedRun" && row.GetProperty("heapReason").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("method").GetString() == "GC.GetTotalMemory(false)");
                var stages = new[] { "before-create", "after-register", "after-draw", "after-save", "after-cleanup" };
                var samples = row.GetProperty("heapSamples").EnumerateArray().ToArray(); Require(samples.Length == 5);
                long previous = 0;
                for (var position = 0; position < 5; position++)
                {
                    var sample = samples[position]; Require(sample.GetProperty("stage").GetString() == stages[position]);
                    var timestamp = sample.GetProperty("timestampTicks").GetInt64(); Require(timestamp >= previous); previous = timestamp;
                    Require(sample.GetProperty("probeTicks").GetInt64() >= 0 && sample.GetProperty("gcCounts").GetArrayLength() == 3);
                    foreach (var count in sample.GetProperty("gcCounts").EnumerateArray()) Require(count.GetInt32() >= 0);
                    var state = sample.GetProperty("status").GetString();
                    if (prepared.Text is null && position is 2 or 3)
                        Require(state == "NotApplicable" && sample.GetProperty("bytes").ValueKind == JsonValueKind.Null && sample.GetProperty("reason").GetString() == "RegistrationOnly");
                    else if (state == "measured") Require(sample.GetProperty("bytes").GetInt64() >= 0 && sample.GetProperty("reason").ValueKind == JsonValueKind.Null);
                    else Require(state == "unavailable" && sample.GetProperty("bytes").ValueKind == JsonValueKind.Null && sample.GetProperty("reason").GetString() == "ManagedEstimateUnavailable");
                }
            }
            else
            {
                Require(row.GetProperty("heapSamples").ValueKind == JsonValueKind.Null && row.GetProperty("heapReason").GetString() == "TimingRun" &&
                    row.GetProperty("timingReason").ValueKind == JsonValueKind.Null);
                var stages = prepared.Text is null ? new[] { "create", "register", "cleanup" } : new[] { "create", "register", "add-page", "draw-text", "save", "cleanup" };
                var windows = row.GetProperty("operationTimings").EnumerateArray().ToArray(); Require(windows.Length == stages.Length);
                long phaseTicks = 0;
                for (var position = 0; position < stages.Length; position++)
                {
                    var elapsed = windows[position].GetProperty("elapsedTicks").GetInt64();
                    Require(windows[position].GetProperty("name").GetString() == stages[position] && elapsed >= 0 && phaseTicks <= long.MaxValue - elapsed);
                    phaseTicks += elapsed;
                }
                var whole = row.GetProperty("wholeWorkflow"); Require(whole.GetProperty("elapsedTicks").GetInt64() >= phaseTicks &&
                    whole.GetProperty("cpuTicks").GetInt64() >= 0 && whole.GetProperty("allocatedBytes").GetInt64() >= 0 &&
                    whole.GetProperty("cpuTickNanoseconds").GetInt32() == 100 && whole.GetProperty("gcCounts").GetArrayLength() == 3);
                foreach (var count in whole.GetProperty("gcCounts").EnumerateArray()) Require(count.GetInt32() >= 0);
            }
        }
    }
}
