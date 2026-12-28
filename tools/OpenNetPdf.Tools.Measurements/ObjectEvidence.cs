using System.Text.Json;
using System.Text.Json.Nodes;

internal static class ObjectEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string workload)
    {
        MultipageEvidence.Require(mode is "--object-single" or "--object-warm" or "--object-heap");
        var profile = ObjectCollector.Profile(workload);
        var warm = mode == "--object-warm"; var heap = mode == "--object-heap";
        MultipageEvidence.Require(lines.Length == (warm ? 35 : 1));
        foreach (var (line, index) in lines.Select((value, index) => (value, index)))
        {
            using var json = JsonDocument.Parse(line); var row = json.RootElement;
            MultipageEvidence.Require(row.GetProperty("schemaVersion").GetInt32() == 5 && row.GetProperty("recordKind").GetString() == (heap ? "object-reader-heap" : "object-reader-timing") &&
                row.GetProperty("workload").GetString() == workload && row.GetProperty("profile").GetString() == workload && row.GetProperty("processId").GetInt32() == pid &&
                row.GetProperty("sampleIndex").GetInt32() == index && row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") &&
                row.GetProperty("outcome").GetString() == "success" && row.GetProperty("failure").ValueKind == JsonValueKind.Null);
            ValidateProfile(row, workload);
            var legacy = JsonNode.Parse(line)!.AsObject();
            legacy["schemaVersion"] = 2; legacy["workload"] = "incompressible-read"; legacy["recordKind"] = heap ? "flate-reader-heap" : "flate-reader-timing";
            legacy["sampleIndex"] = 0; legacy["phase"] = "cold";
            FlateEvidence.ValidateRecords([legacy.ToJsonString()], heap ? "--flate-heap" : "--flate-single", pid, "incompressible-read");
        }
    }

    internal static void ValidateProfile(JsonElement row, string workload)
    {
        var profile = ObjectCollector.Profile(workload);
        var ordinary = profile.Representation == "ordinary"; var compressed = profile.Representation == "object-flate";
        void Integer(string name, int? value) => MultipageEvidence.Require(value.HasValue ? row.GetProperty(name).GetInt32() == value.Value : row.GetProperty(name).ValueKind == JsonValueKind.Null);
        Integer("inputBytes", profile.Length); Integer("correspondingMemberCount", profile.Members); Integer("indexedEntryCount", profile.Entries); Integer("Size", profile.Entries);
        Integer("indexEncodedBytes", profile.Entries * 7); Integer("indexDecodedBytes", profile.Entries * 7);
        Integer("objectStreamN", ordinary ? null : profile.Members); Integer("objectStreamFirst", profile.First); Integer("objectEncodedBytes", profile.C); Integer("objectDecodedBytes", profile.D);
        Integer("declaredRequiredValueCount", 3); Integer("declaredDistinctMemberDecodes", ordinary ? 0 : 3); Integer("declaredRepeatedDecodedBytes", 3 * (profile.D ?? 0));
        Integer("declaredDecodedLifetimeBytes", profile.Entries * 7 + 36 + 3 * (profile.D ?? 0));
        MultipageEvidence.Require(row.GetProperty("inputSha256").GetString() == profile.Hash && row.GetProperty("representation").GetString() == profile.Representation &&
            row.GetProperty("indexPayloadSha256").GetString() == profile.IndexHash && row.GetProperty("objectPayloadSha256").GetString() == profile.PayloadHash &&
            row.GetProperty("Index").ValueKind == JsonValueKind.Null && row.GetProperty("W").EnumerateArray().Select(x => x.GetInt32()).SequenceEqual(new[] { 1, 4, 2 }));
        MultipageEvidence.Require(row.GetProperty("objectOrderedFilters").EnumerateArray().Select(x => x.GetString()).SequenceEqual(compressed ? new[] { "FlateDecode" } : []) &&
            row.GetProperty("objectParameterSlots").GetArrayLength() == (compressed ? 1 : 0) && row.GetProperty("objectParameterSlots").EnumerateArray().All(x => x.ValueKind == JsonValueKind.Null) &&
            row.GetProperty("objectStageOutputs").EnumerateArray().Select(x => x.GetInt32()).SequenceEqual(compressed ? new[] { profile.D!.Value } : []));
        foreach (var name in new[] { "actualMemberDecodes", "actualAcceptedBytes", "exactPrivateWork", "exactPeakLogicalStorage" }) MultipageEvidence.Require(row.GetProperty(name).ValueKind == JsonValueKind.Null);
        MultipageEvidence.Require(row.GetProperty("privateAccountingScope").GetString() == "Fixture/source-derived full distinct-member redecode declarations; private counters and exact logical peak unavailable." &&
            row.GetProperty("projectionPlacement").GetString() == "Schema5 projection after whole-workflow counters; Title validation inside inspect; no subtraction." && row.GetProperty("finiteOptions").GetProperty("MaxFilterChainLength").GetInt32() == 4);
        var info = row.GetProperty("documentInfo"); MultipageEvidence.Require(info.GetProperty("Title").GetString() == "object stream");
        foreach (var name in new[] { "Author", "Subject", "Keywords", "Creator", "Producer" }) MultipageEvidence.Require(info.GetProperty(name).ValueKind == JsonValueKind.Null);
        Integer("fixtureContentBytes", 36); MultipageEvidence.Require(row.GetProperty("fixtureContentSha256").GetString() == VectorCollector.ContentHash("simple"));
        var content = row.GetProperty("contentAccounting");
        MultipageEvidence.Require(content.GetProperty("C").GetInt32() == 36 && content.GetProperty("U").GetInt32() == 36 && content.GetProperty("stageOutputs").GetArrayLength() == 0);
        foreach (var name in new[] { "P", "R", "actualAcceptedBytes", "exactPrivateWork" }) MultipageEvidence.Require(content.GetProperty(name).ValueKind == JsonValueKind.Null);
    }
}
