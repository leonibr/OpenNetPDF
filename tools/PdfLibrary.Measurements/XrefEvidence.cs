using System.Text.Json;
using System.Text.Json.Nodes;

internal static class XrefEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string workload)
    {
        MultipageEvidence.Require(mode is "--xref-single" or "--xref-warm" or "--xref-heap");
        var profile = XrefCollector.Profile(workload);
        var warm = mode == "--xref-warm";
        var heap = mode == "--xref-heap";
        MultipageEvidence.Require(lines.Length == (warm ? 35 : 1));
        foreach (var (line, index) in lines.Select((value, index) => (value, index)))
        {
            using var json = JsonDocument.Parse(line);
            var row = json.RootElement;
            MultipageEvidence.Require(row.GetProperty("schemaVersion").GetInt32() == 4 &&
                row.GetProperty("recordKind").GetString() == (heap ? "xref-reader-heap" : "xref-reader-timing") &&
                row.GetProperty("workload").GetString() == workload && row.GetProperty("profile").GetString() == workload &&
                row.GetProperty("processId").GetInt32() == pid && row.GetProperty("sampleIndex").GetInt32() == index &&
                row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") &&
                row.GetProperty("outcome").GetString() == "success" && row.GetProperty("failure").ValueKind == JsonValueKind.Null);
            MultipageEvidence.Require(row.GetProperty("inputBytes").GetInt32() == profile.Length && row.GetProperty("inputSha256").GetString() == profile.Hash &&
                row.GetProperty("representation").GetString() == profile.Representation && row.GetProperty("indexedEntryCount").GetInt32() == profile.Entries &&
                row.GetProperty("Size").GetInt32() == profile.Entries && row.GetProperty("fixtureContentBytes").GetInt32() == 36 &&
                row.GetProperty("fixtureContentSha256").GetString() == VectorCollector.ContentHash("simple"));
            var classic = profile.Representation == "classic";
            var compressed = profile.Representation == "flate";
            void OptionalInteger(string name, int? expected) => MultipageEvidence.Require(expected.HasValue
                ? row.GetProperty(name).GetInt32() == expected.Value : row.GetProperty(name).ValueKind == JsonValueKind.Null);
            OptionalInteger("indexEncodedBytes", profile.C); OptionalInteger("finalDecodedBytes", profile.D);
            OptionalInteger("classicTableRowBytes", classic ? 20 * profile.Entries : null);
            MultipageEvidence.Require(row.GetProperty("indexPayloadSha256").GetString() == profile.PayloadHash && row.GetProperty("Index").ValueKind == JsonValueKind.Null);
            MultipageEvidence.Require(classic ? row.GetProperty("W").ValueKind == JsonValueKind.Null :
                row.GetProperty("W").EnumerateArray().Select(x => x.GetInt32()).SequenceEqual(new[] { 1, 4, 2 }));
            MultipageEvidence.Require(row.GetProperty("orderedFilters").EnumerateArray().Select(x => x.GetString()).SequenceEqual(compressed ? new[] { "FlateDecode" } : []) &&
                row.GetProperty("parameterSlots").GetArrayLength() == (compressed ? 1 : 0) && row.GetProperty("parameterSlots").EnumerateArray().All(x => x.ValueKind == JsonValueKind.Null) &&
                row.GetProperty("indexStageOutputs").EnumerateArray().Select(x => x.GetInt32()).SequenceEqual(compressed ? new[] { profile.D!.Value } : []));
            var info = row.GetProperty("documentInfo");
            MultipageEvidence.Require(info.GetProperty("Title").GetString() == "xref index");
            foreach (var name in new[] { "Author", "Subject", "Keywords", "Creator", "Producer" }) MultipageEvidence.Require(info.GetProperty(name).ValueKind == JsonValueKind.Null);
            var content = row.GetProperty("contentAccounting");
            MultipageEvidence.Require(content.GetProperty("C").GetInt32() == 36 && content.GetProperty("U").GetInt32() == 36 && content.GetProperty("stageOutputs").GetArrayLength() == 0);
            foreach (var name in new[] { "P", "R", "actualAcceptedBytes", "exactPrivateWork" }) MultipageEvidence.Require(content.GetProperty(name).ValueKind == JsonValueKind.Null);
            // Bind actual schema4 metadata above, then reuse unchanged reader window/heap invariants.
            var legacy = JsonNode.Parse(line)!.AsObject();
            legacy["schemaVersion"] = 2; legacy["workload"] = "incompressible-read";
            legacy["recordKind"] = heap ? "flate-reader-heap" : "flate-reader-timing";
            legacy["sampleIndex"] = 0; legacy["phase"] = "cold";
            FlateEvidence.ValidateRecords([legacy.ToJsonString()], heap ? "--flate-heap" : "--flate-single", pid, "incompressible-read");
        }
    }
}
