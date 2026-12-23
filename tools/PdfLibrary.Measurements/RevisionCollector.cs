using System.Security.Cryptography;
using System.Text.Json;
using PdfLibrary;

// Closed fixed input facade; declarations are projected after workflow counters.
internal static class RevisionCollector
{
    internal sealed record PreparedInput(byte[] Bytes, JsonElement Metadata);
    internal static bool IsWorkload(string profile) => profile is "ordinary-small" or "revision-small" or "hybrid-small" or "ordinary-deep" or "revision-deep" or "hybrid-deep";
    internal static (int Length, string Hash) Profile(string profile) => profile switch {
        "ordinary-small" or "ordinary-deep" => (473, "68C60FB2BF2EF56E1FB7955124FC095B277E20C8F56E68FDD55CB785BAC60DDF"),
        "revision-small" => (789, "9561E14172ED77AE8975975F8C62FE9A5058BD0579A99FF71B881EF145AFB9DE"),
        "hybrid-small" => (1011, "207CB67E41906AF7D0F8B4093566E9E330F9D393F959768736247849795E3C9E"),
        "revision-deep" => (10086, "F943D9F4C289CB39B3590D71127B3C7A78C5AB8EB62256A4CE1DD98BC7C8C363"),
        "hybrid-deep" => (17038, "02833B5A024FE282AA8489728B0FB84955EE86CED73541D81B22EB9A4B8FEF2D"),
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };
    internal static PreparedInput Load(string profile)
    {
        if (!IsWorkload(profile)) throw new ArgumentOutOfRangeException(nameof(profile));
        var path = Path.Combine(FlateSources.Repository(), "tests", "fixtures", "I10", "revision-measurement-" + profile + ".pdf");
        MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var expected = Profile(profile);
        if (source.Length != expected.Length) throw new InvalidDataException();
        var input = new byte[expected.Length];
        source.ReadExactly(input);
        if (source.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(input)) != expected.Hash)
            throw new InvalidDataException();
        var metadataPath = Path.Combine(Path.GetDirectoryName(path)!, "revision-measurement-profiles.json");
        if ((File.GetAttributes(metadataPath) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        using var metadataSource = new FileStream(metadataPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (metadataSource.Length <= 0 || metadataSource.Length > 4 * 1024 * 1024) throw new InvalidDataException();
        var metadataBytes = new byte[checked((int)metadataSource.Length)];
        metadataSource.ReadExactly(metadataBytes);
        if (metadataSource.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(metadataBytes)) != "54EEF4B03C5A2F507D549B2FA5D98BE19C41DAE9694F67CD4B1052F922724412")
            throw new InvalidDataException();
        using var metadata = JsonDocument.Parse(metadataBytes);
        var selected = metadata.RootElement.GetProperty("profiles").EnumerateArray().Single(x => x.GetProperty("profile").GetString() == profile);
        if (selected.GetProperty("bytes").GetInt32() != expected.Length || selected.GetProperty("sha256").GetString() != expected.Hash)
            throw new InvalidDataException();
        return new(input, selected.Clone());
    }

    internal static object Collect(string profile, PreparedInput input, string phase, int index, CancellationToken token, bool heap = false)
    {
        if (!IsWorkload(profile)) throw new ArgumentOutOfRangeException(nameof(profile));
        var result = FlateReaderCollector.Collect(profile, input.Bytes, phase, index, token, heap,
            expectedTitle: "Latest revision", expectedBox: new PdfPageBox(0, 0, 120, 140));
        var row = JsonSerializer.SerializeToNode(result)!.AsObject();
        row["schemaVersion"] = 6;
        row["recordKind"] = heap ? "revision-reader-heap" : "revision-reader-timing";
        row["profile"] = profile;
        var metadata = input.Metadata;
        row["representation"] = metadata.GetProperty("representation").GetString();
        row["declaredPrimarySectionCount"] = metadata.GetProperty("primarySections").GetInt32();
        row["declaredSupplementalSectionCount"] = metadata.GetProperty("supplementalSections").GetInt32();
        row["declaredExaminedEntryCount"] = metadata.GetProperty("examinedEntries").GetInt32();
        row["declaredEffectiveEntryCount"] = metadata.GetProperty("effectiveEntries").GetInt32();
        row["declaredDecodedLifetimeBytes"] = metadata.GetProperty("declaredDecodedLifetime").GetInt32();
        row["latestSize"] = metadata.GetProperty("latestSize").GetInt32();
        row["latestSectionOffset"] = metadata.GetProperty("latestSection").GetInt32();
        row["selectionOrder"] = metadata.GetProperty("selectionOrder").GetString();
        foreach (var name in new[] { "effectiveMap", "latestRoot", "latestInfo", "selectedObjectNumbers" })
            row[name] = JsonSerializer.SerializeToNode(metadata.GetProperty(name));
        var sections = new System.Text.Json.Nodes.JsonArray();
        var sectionFields = new[] { "kind", "origin", "rows", "size", "previous", "supplement", "containingPrimary", "startxrefPosition", "eofPosition",
            "containingStartxrefPosition", "containingEofPosition", "encodedBegin", "encodedBytes", "decodedBytes", "stageOutputs" };
        foreach (var section in metadata.GetProperty("sectionsOldestFirst").EnumerateArray())
        {
            var compact = new System.Text.Json.Nodes.JsonObject();
            foreach (var property in section.EnumerateObject())
                if (sectionFields.Contains(property.Name)) compact[property.Name] = JsonSerializer.SerializeToNode(property.Value);
            sections.Add(compact);
        }
        row["sectionsOldestFirst"] = sections;
        var members = new System.Text.Json.Nodes.JsonArray();
        var infoDescriptor = metadata.GetProperty("effectiveMap").GetProperty("4");
        if (infoDescriptor.GetProperty("kind").GetString() == "compressed")
        {
            var containerNumber = infoDescriptor.GetProperty("container").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var containerOffset = metadata.GetProperty("effectiveMap").GetProperty(containerNumber).GetProperty("offset").GetInt32();
            var selected = metadata.GetProperty("objectStreams").EnumerateArray().Single(member =>
                member.GetProperty("container").GetInt32() == containerOffset && member.GetProperty("objectNumber").GetInt32() == 4 &&
                member.GetProperty("memberIndex").GetInt32() == infoDescriptor.GetProperty("memberIndex").GetInt32());
            members.Add(JsonSerializer.SerializeToNode(selected));
        }
        row["objectStreams"] = members;
        row["profileProjection"] = "compact-sections-selected-members-v1";
        row["fixtureManifestSha256"] = "54EEF4B03C5A2F507D549B2FA5D98BE19C41DAE9694F67CD4B1052F922724412";
        row["fixtureContentBytes"] = 0;
        row["fixtureContentOperators"] = 0;
        row["fixtureContentSha256"] = null;
        row["contentAccounting"] = JsonSerializer.SerializeToNode(new { C = 0, U = 0, stageOutputs = Array.Empty<int>(),
            actualAcceptedBytes = (long?)null, exactPrivateWork = (long?)null,
            scope = "Independently fixed no-Contents blank page; index/member decoded bytes declared separately." });
        row["finiteOptions"]!["MaxFilterChainLength"] = 4;
        foreach (var name in new[] { "actualVisitedSections", "actualMergeWork", "actualAcceptedBytes", "actualMemberDecodes", "exactPeakLogicalStorage" })
            row[name] = null;
        row["privateAccountingScope"] = "Independent fixture/source declarations; private counters and physical peak unavailable.";
        row["projectionPlacement"] = "Schema6 projection after whole-workflow counters; expected box and Info inside inspect.";
        return row;
    }
}
