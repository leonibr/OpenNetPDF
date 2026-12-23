using System.Text.Json;
using System.Text.Json.Nodes;

internal static class RevisionEvidence
{
    internal static void ValidateRecords(string[] lines, string mode, int pid, string profile, RevisionCollector.PreparedInput? archived = null)
    {
        MultipageEvidence.Require(mode is "--revision-single" or "--revision-warm" or "--revision-heap");
        var warm = mode == "--revision-warm"; var heap = mode == "--revision-heap";
        MultipageEvidence.Require(lines.Length == (warm ? 35 : 1));
        var prepared = archived ?? RevisionCollector.Load(profile);
        foreach (var (line, index) in lines.Select((value, index) => (value, index)))
        {
            using var json = JsonDocument.Parse(line); var row = json.RootElement;
            MultipageEvidence.Require(row.GetProperty("schemaVersion").GetInt32() == 6 &&
                row.GetProperty("recordKind").GetString() == (heap ? "revision-reader-heap" : "revision-reader-timing") &&
                row.GetProperty("profile").GetString() == profile && row.GetProperty("workload").GetString() == profile &&
                row.GetProperty("processId").GetInt32() == pid && row.GetProperty("sampleIndex").GetInt32() == index &&
                row.GetProperty("phase").GetString() == (warm ? index < 5 ? "warmup" : "warm" : "cold") &&
                row.GetProperty("outcome").GetString() == "success" && row.GetProperty("failure").ValueKind == JsonValueKind.Null);
            ValidateProfile(row, prepared);
            // Own declared profile/box first; reuse only existing generic window/probe validators.
            var legacy = JsonNode.Parse(line)!.AsObject();
            legacy["schemaVersion"] = 2; legacy["workload"] = "incompressible-read";
            legacy["recordKind"] = heap ? "flate-reader-heap" : "flate-reader-timing";
            legacy["sampleIndex"] = 0; legacy["phase"] = "cold";
            legacy["mediaBox"] = JsonSerializer.SerializeToNode(new { left = 0, bottom = 0, right = 100, top = 100 });
            FlateEvidence.ValidateRecords([legacy.ToJsonString()], heap ? "--flate-heap" : "--flate-single", pid, "incompressible-read");
        }
    }

    internal static void ValidateProfile(JsonElement row, RevisionCollector.PreparedInput prepared)
    {
        var metadata = prepared.Metadata;
        void Integer(string field, string key) => MultipageEvidence.Require(row.GetProperty(field).GetInt32() == metadata.GetProperty(key).GetInt32());
        Integer("inputBytes", "bytes"); Integer("declaredPrimarySectionCount", "primarySections");
        Integer("declaredSupplementalSectionCount", "supplementalSections"); Integer("declaredExaminedEntryCount", "examinedEntries");
        Integer("declaredEffectiveEntryCount", "effectiveEntries"); Integer("declaredDecodedLifetimeBytes", "declaredDecodedLifetime");
        Integer("latestSize", "latestSize"); Integer("latestSectionOffset", "latestSection");
        foreach (var field in new[] { "representation", "selectionOrder" })
            MultipageEvidence.Require(row.GetProperty(field).GetString() == metadata.GetProperty(field).GetString());
        MultipageEvidence.Require(row.GetProperty("inputSha256").GetString() == metadata.GetProperty("sha256").GetString() &&
            row.GetProperty("fixtureManifestSha256").GetString() == "54EEF4B03C5A2F507D549B2FA5D98BE19C41DAE9694F67CD4B1052F922724412");
        foreach (var field in new[] { "effectiveMap", "latestRoot", "latestInfo", "selectedObjectNumbers" })
            MultipageEvidence.Require(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty(field).GetRawText()), JsonNode.Parse(metadata.GetProperty(field).GetRawText())));
        var actualSections = row.GetProperty("sectionsOldestFirst").EnumerateArray().ToArray();
        var fullSections = metadata.GetProperty("sectionsOldestFirst").EnumerateArray().ToArray();
        MultipageEvidence.Require(actualSections.Length == fullSections.Length && row.GetProperty("profileProjection").GetString() == "compact-sections-selected-members-v1");
        var fields = new[] { "kind", "origin", "rows", "size", "previous", "supplement", "containingPrimary", "startxrefPosition", "eofPosition",
            "containingStartxrefPosition", "containingEofPosition", "encodedBegin", "encodedBytes", "decodedBytes", "stageOutputs" };
        for (var index = 0; index < fullSections.Length; index++)
        {
            var full = fullSections[index]; var actual = actualSections[index];
            MultipageEvidence.Require(actual.EnumerateObject().Count() == full.EnumerateObject().Count(property => fields.Contains(property.Name)));
            foreach (var field in fields)
            {
                var present = full.TryGetProperty(field, out var expected);
                MultipageEvidence.Require(actual.TryGetProperty(field, out var value) == present);
                if (present) MultipageEvidence.Require(JsonElement.DeepEquals(value, expected));
            }
        }
        var members = row.GetProperty("objectStreams").EnumerateArray().ToArray();
        var descriptor = metadata.GetProperty("effectiveMap").GetProperty("4");
        if (descriptor.GetProperty("kind").GetString() == "compressed")
        {
            var containerNumber = descriptor.GetProperty("container").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var offset = metadata.GetProperty("effectiveMap").GetProperty(containerNumber).GetProperty("offset").GetInt32();
            var expected = metadata.GetProperty("objectStreams").EnumerateArray().Single(member => member.GetProperty("container").GetInt32() == offset &&
                member.GetProperty("objectNumber").GetInt32() == 4 && member.GetProperty("memberIndex").GetInt32() == descriptor.GetProperty("memberIndex").GetInt32());
            MultipageEvidence.Require(members.Length == 1 && JsonElement.DeepEquals(members[0], expected));
        }
        else MultipageEvidence.Require(members.Length == 0);
        var box = row.GetProperty("mediaBox");
        MultipageEvidence.Require(row.GetProperty("pageCount").GetInt32() == 1 && box.GetProperty("left").GetDouble() == 0 &&
            box.GetProperty("bottom").GetDouble() == 0 && box.GetProperty("right").GetDouble() == 120 && box.GetProperty("top").GetDouble() == 140);
        var info = row.GetProperty("documentInfo"); MultipageEvidence.Require(info.GetProperty("Title").GetString() == "Latest revision");
        foreach (var field in new[] { "Author", "Subject", "Keywords", "Creator", "Producer" }) MultipageEvidence.Require(info.GetProperty(field).ValueKind == JsonValueKind.Null);
        foreach (var field in new[] { "actualVisitedSections", "actualMergeWork", "actualAcceptedBytes", "actualMemberDecodes", "exactPeakLogicalStorage" })
            MultipageEvidence.Require(row.GetProperty(field).ValueKind == JsonValueKind.Null);
        MultipageEvidence.Require(row.GetProperty("privateAccountingScope").GetString() == "Independent fixture/source declarations; private counters and physical peak unavailable." &&
            row.GetProperty("projectionPlacement").GetString() == "Schema6 projection after whole-workflow counters; expected box and Info inside inspect." &&
            row.GetProperty("finiteOptions").GetProperty("MaxFilterChainLength").GetInt32() == 4 &&
            row.GetProperty("fixtureContentBytes").GetInt32() == 0 && row.GetProperty("fixtureContentOperators").GetInt32() == 0 &&
            row.GetProperty("fixtureContentSha256").ValueKind == JsonValueKind.Null);
        var content = row.GetProperty("contentAccounting");
        MultipageEvidence.Require(content.GetProperty("C").GetInt32() == 0 && content.GetProperty("U").GetInt32() == 0 &&
            content.GetProperty("stageOutputs").GetArrayLength() == 0 && content.GetProperty("actualAcceptedBytes").ValueKind == JsonValueKind.Null &&
            content.GetProperty("exactPrivateWork").ValueKind == JsonValueKind.Null);
    }
}
