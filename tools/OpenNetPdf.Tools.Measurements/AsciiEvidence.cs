using System.Text.Json;
using System.Text.Json.Nodes;

internal static class AsciiEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string workload)
    {
        MultipageEvidence.Require(mode is "--ascii-single" or "--ascii-warm" or "--ascii-heap");
        var warm = mode == "--ascii-warm";
        var heap = mode == "--ascii-heap";
        var refusal = workload == "intermediate-limit";
        var profile = AsciiCollector.Profile(workload);
        MultipageEvidence.Require(lines.Length == (warm ? 35 : 1));
        foreach (var (line, index) in lines.Select((value, index) => (value, index)))
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            var kind = heap ? refusal ? "ascii-reader-refusal-heap" : "ascii-reader-heap" : refusal ? "ascii-reader-refusal" : "ascii-reader-timing";
            MultipageEvidence.Require(row.GetProperty("schemaVersion").GetInt32() == 3 && row.GetProperty("recordKind").GetString() == kind &&
                row.GetProperty("workload").GetString() == workload && row.GetProperty("processId").GetInt32() == pid &&
                row.GetProperty("sampleIndex").GetInt32() == index && row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") &&
                row.GetProperty("outcome").GetString() == (refusal ? "expected-refusal" : "success"));
            MultipageEvidence.Require(row.GetProperty("inputBytes").GetInt32() == profile.Length && row.GetProperty("inputSha256").GetString() == profile.Hash &&
                row.GetProperty("fixtureContentBytes").GetInt32() == 59997 && row.GetProperty("fixtureContentSha256").GetString() == VectorCollector.ContentHash("dense"));
            MultipageEvidence.Require(row.GetProperty("orderedFilters").EnumerateArray().Select(x => x.GetString()).SequenceEqual(profile.Filters) &&
                row.GetProperty("parameterSlots").GetArrayLength() == profile.Filters.Length && row.GetProperty("parameterSlots").EnumerateArray().All(x => x.ValueKind == JsonValueKind.Null));
            var accounting = row.GetProperty("contentAccounting");
            MultipageEvidence.Require(accounting.GetProperty("C").GetInt32() == profile.C && accounting.GetProperty("U").GetInt32() == 59997 &&
                accounting.GetProperty("stageOutputs").EnumerateArray().Select(x => x.GetInt32()).SequenceEqual(profile.Stages));
            foreach (var name in new[] { "P", "R", "actualAcceptedBytes", "exactPrivateWork" })
                MultipageEvidence.Require(accounting.GetProperty(name).ValueKind == JsonValueKind.Null);
            MultipageEvidence.Require(row.GetProperty("finiteOptions").GetProperty("MaxContentBytesPerStream").GetInt64() == (refusal ? 65536 : 64 * 1024 * 1024));
            // Reuse the accepted closed reader window/heap availability contracts, after
            // independently binding actual schema3 metadata above. No historical reinterpretation.
            var legacy = JsonNode.Parse(line)!.AsObject();
            legacy["schemaVersion"] = 2;
            legacy["workload"] = refusal ? "expansion-limit" : "incompressible-read";
            legacy["recordKind"] = heap ? refusal ? "flate-reader-refusal-heap" : "flate-reader-heap" : refusal ? "flate-reader-refusal" : "flate-reader-timing";
            legacy["sampleIndex"] = 0; legacy["phase"] = "cold";
            FlateEvidence.ValidateRecords([legacy.ToJsonString()], heap ? "--flate-heap" : "--flate-single", pid,
                refusal ? "expansion-limit" : "incompressible-read");
        }
    }
}
