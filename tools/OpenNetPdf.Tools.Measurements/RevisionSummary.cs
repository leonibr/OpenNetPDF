using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Closed schema6 archived fixture reconstruction; historical producer floors stay fixed.
internal static class RevisionSummary
{
    internal static int Run(string directory) => CapturedSummary.Run(directory, ascii: false, revisions: true);
    private static void Require(bool value) => MultipageEvidence.Require(value);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal static void ValidateAccounting(string workload, JsonElement row)
    {
        AsciiSummary.ValidateAccounting(workload, row);
        var retained = row.GetProperty("callerRetention");
        Require(retained.GetProperty("borrowedPinnedArray").GetBoolean() && retained.GetProperty("arrayBytes").GetInt32() == RevisionCollector.Profile(workload).Length);
    }
    internal static void ValidatePreflight(RevisionCollector.PreparedInput prepared, byte[] pdf, JsonElement validation)
    {
        Require(pdf.AsSpan().SequenceEqual(prepared.Bytes));
        Require(JsonElement.DeepEquals(validation, RevisionPreflight.Validate(prepared, CancellationToken.None)));
    }
    internal static RevisionCollector.PreparedInput ValidateFixtureProvenance(string workload, Func<string, byte[]> input)
    {
        void Pin(string path, string hash) => Require(Hash(input("sources/" + path)) == hash);
        foreach (var (path, hash) in new[] {
            ("docs/implementation/evidence/I10-01-review.md", "015624829B5D4254D7BED43ED38D96795553067196433F93B1A64C0BC6F7636F"),
            ("docs/implementation/evidence/I10-02-review.md", "F229965EEAC1F37D4D6F3A9673C8DF4D86FDB57A800586F746752548F1A2BBDA"),
            ("docs/implementation/evidence/I10-03-review.md", "F3280DF0734A4F006343A50A2C5D6B3CB8B2B8DEB75BC2E1926CCC0DF5F147B7"),
            ("docs/implementation/evidence/I10-04-source-handoff.md", "01245F4143080B9A3CFAA195AA18CE33142221A8D21A74B0C8ABE46032E8FE6A"),
            ("docs/implementation/evidence/I10-04-handoff-status-review.md", "3B5A081CD50FEDD585ED3A882A80D5C470544EFD88733D3EAEC0ABBC2451E5F8"),
            ("docs/implementation/evidence/I10-revision-measurement-fixture-review.md", "C2F6842CFEC4620658F27A6EBF993FEEA4B4D5634493A632548D988849D4A8C2"),
            ("docs/architecture/decisions/I10-bounded-record-projection.md", "A90A8A9ADD02659E016DC9A4B5080B302D3EC0FE7E687DC6C5A11A904EB0A114") }) Pin(path, hash);
        const string prefix = "sources/tests/fixtures/I10/";
        Require(Hash(input(prefix + "author-revision-measurements.py")) == "1E4D01C09FDCB23319C809C90454F045A72F02E76508D316C07CCEC194887B0B");
        var manifestBytes = input(prefix + "revision-measurement-profiles.json");
        Require(Hash(manifestBytes) == "54EEF4B03C5A2F507D549B2FA5D98BE19C41DAE9694F67CD4B1052F922724412");
        using var manifest = JsonDocument.Parse(manifestBytes);
        var profiles = manifest.RootElement.GetProperty("profiles").EnumerateArray().ToArray();
        Require(profiles.Length == 6 && profiles.Select(row => row.GetProperty("profile").GetString()).Distinct().Count() == 6);
        RevisionCollector.PreparedInput? selected = null;
        foreach (var metadata in profiles)
        {
            var profile = metadata.GetProperty("profile").GetString()!; var expected = RevisionCollector.Profile(profile);
            var pdf = input(prefix + "revision-measurement-" + profile + ".pdf");
            Require(pdf.Length == expected.Length && Hash(pdf) == expected.Hash);
            using var receipt = JsonDocument.Parse(input(prefix + "revision-measurement-" + profile + ".provenance.json"));
            Require(JsonElement.DeepEquals(metadata, receipt.RootElement));
            var prepared = new RevisionCollector.PreparedInput(pdf, metadata.Clone());
            Reconstruct(prepared);
            if (profile == workload) selected = prepared;
        }
        return selected ?? throw new InvalidDataException();
    }

    private static void Reconstruct(RevisionCollector.PreparedInput prepared)
    {
        // Parse the closed literal grammar independently of the production revision parser.
        RevisionPreflight.Validate(prepared, CancellationToken.None);
        var pdf = prepared.Bytes; var metadata = prepared.Metadata; var text = Encoding.ASCII.GetString(pdf);
        var sections = metadata.GetProperty("sectionsOldestFirst").EnumerateArray().ToArray();
        var physical = new Dictionary<int, JsonObject>();
        var primaries = new List<JsonElement>(); int examined = 0;
        foreach (var section in sections)
        {
            var origin = section.GetProperty("origin").GetInt32(); var rows = new JsonObject();
            Require(physical.TryAdd(origin, rows));
            if (section.GetProperty("kind").GetString() == "primary-classic")
            {
                primaries.Add(section);
                var position = origin + 5;
                while (!text.AsSpan(position).StartsWith("trailer\n"))
                {
                    var end = text.IndexOf('\n', position); Require(end > position);
                    var range = text[position..end].Split(' '); Require(range.Length == 2);
                    var first = int.Parse(range[0], System.Globalization.CultureInfo.InvariantCulture);
                    var count = int.Parse(range[1], System.Globalization.CultureInfo.InvariantCulture); Require(count > 0);
                    position = end + 1;
                    for (var index = 0; index < count; index++)
                    {
                        var entry = text.AsSpan(position, 20); Require(entry[18] == '\r' && entry[19] == '\n' && entry[10] == ' ' && entry[16] == ' ');
                        var offset = long.Parse(entry[..10], System.Globalization.CultureInfo.InvariantCulture);
                        var generation = int.Parse(entry.Slice(11, 5), System.Globalization.CultureInfo.InvariantCulture);
                        Require(entry[17] is 'n' or 'f');
                        Require(rows.TryAdd((first + index).ToString(System.Globalization.CultureInfo.InvariantCulture), JsonSerializer.SerializeToNode(new { kind = entry[17] == 'n' ? "ordinary" : "free", offset, generation })));
                        position += 20;
                    }
                }
                var tail = section.GetProperty("startxrefPosition").GetInt32();
                var trailer = text[position..tail];
                int Number(string key) { var match = Regex.Match(trailer, @"/" + key + @"\s+(\d+)\b"); Require(match.Success); return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture); }
                Require(Number("Size") == section.GetProperty("size").GetInt32() && Number("Root") == 1 && Number("Info") == 4);
                var hasPrev = section.GetProperty("previous").ValueKind != JsonValueKind.Null;
                Require(hasPrev ? Number("Prev") == section.GetProperty("previous").GetInt32() : !trailer.Contains("/Prev", StringComparison.Ordinal));
                Require(section.TryGetProperty("supplement", out var supplement) ? Number("XRefStm") == supplement.GetInt32() : !trailer.Contains("/XRefStm", StringComparison.Ordinal));
            }
            else
            {
                var begin = section.GetProperty("encodedBegin").GetInt32();
                var header = text[origin..begin];
                Require(header.Contains("/W [1 4 2] /Index [4 1 6 2]", StringComparison.Ordinal) && header.Contains("/Size 8 ", StringComparison.Ordinal) && header.Contains("/Length 21 >>\nstream\n", StringComparison.Ordinal));
                Require(JsonElement.DeepEquals(section.GetProperty("widths"), JsonSerializer.SerializeToElement(new[] { 1, 4, 2 })) &&
                    JsonElement.DeepEquals(section.GetProperty("ranges"), JsonSerializer.SerializeToElement(new[] { 4, 1, 6, 2 })) &&
                    section.GetProperty("filters").GetArrayLength() == 0 && section.GetProperty("parameterSlots").GetArrayLength() == 0 && section.GetProperty("stageOutputs").GetArrayLength() == 0);
                for (var index = 0; index < 3; index++)
                {
                    var bytes = pdf.AsSpan(begin + index * 7, 7); var second = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(1, 4)); var third = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(5, 2));
                    var number = index == 0 ? 4 : index + 5;
                    Require(bytes[0] == (index == 0 ? 2 : 1));
                    rows[number.ToString(System.Globalization.CultureInfo.InvariantCulture)] = index == 0
                        ? JsonSerializer.SerializeToNode(new { kind = "compressed", container = second, memberIndex = third, generation = 0 })
                        : JsonSerializer.SerializeToNode(new { kind = "ordinary", offset = second, generation = third });
                }
                Require(rows["7"]!["offset"]!.GetValue<uint>() == origin && section.GetProperty("payloadSha256").GetString() == Hash(pdf.AsSpan(begin,21)));
            }
            Require(rows.Count == section.GetProperty("rows").GetInt32()); examined += rows.Count;
        }
        Require(primaries.Count == metadata.GetProperty("primarySections").GetInt32());
        var effective = new JsonObject(); var latestSize = metadata.GetProperty("latestSize").GetInt32();
        for (var index = primaries.Count - 1; index >= 0; index--)
        {
            var section = primaries[index]; var origin = section.GetProperty("origin").GetInt32();
            Require(index == 0 ? section.GetProperty("previous").ValueKind == JsonValueKind.Null : section.GetProperty("previous").GetInt32() == primaries[index-1].GetProperty("origin").GetInt32());
            void Merge(JsonObject rows) { foreach (var row in rows) if (int.Parse(row.Key, System.Globalization.CultureInfo.InvariantCulture) < latestSize && !effective.ContainsKey(row.Key)) effective[row.Key] = row.Value!.DeepClone(); }
            Merge(physical[origin]);
            if (section.TryGetProperty("supplement", out var supplement))
            {
                var candidate = sections.Single(row => row.GetProperty("origin").GetInt32() == supplement.GetInt32());
                Require(candidate.GetProperty("containingPrimary").GetInt32() == origin && candidate.GetProperty("containingStartxrefPosition").GetInt32() == section.GetProperty("startxrefPosition").GetInt32() && candidate.GetProperty("containingEofPosition").GetInt32() == section.GetProperty("eofPosition").GetInt32());
                Merge(physical[supplement.GetInt32()]);
            }
        }
        Require(JsonNode.DeepEquals(effective, JsonNode.Parse(metadata.GetProperty("effectiveMap").GetRawText())) && examined == metadata.GetProperty("examinedEntries").GetInt32());
        var latest = primaries[^1];
        Require(latest.GetProperty("origin").GetInt32() == metadata.GetProperty("latestSection").GetInt32() && latest.GetProperty("size").GetInt32() == latestSize &&
            metadata.GetProperty("latestRoot")[0].GetInt32() == 1 && metadata.GetProperty("latestRoot")[1].GetInt32() == 0 &&
            metadata.GetProperty("latestInfo")[0].GetInt32() == 4 && metadata.GetProperty("latestInfo")[1].GetInt32() == 0);
        Require(JsonElement.DeepEquals(metadata.GetProperty("selectedObjectNumbers"), JsonSerializer.SerializeToElement(new[] { 1,2,3,4 })));
        var pageOffset = effective["3"]!["offset"]!.GetValue<long>();
        Require(text.AsSpan((int)pageOffset).StartsWith("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 140] /Resources << >> >>\nendobj\n"));
        foreach (var member in metadata.GetProperty("objectStreams").EnumerateArray())
        {
            Require(member.GetProperty("first").GetInt32() == 4 && member.GetProperty("count").GetInt32() == 1 && member.GetProperty("objectNumber").GetInt32() == 4 && member.GetProperty("memberIndex").GetInt32() == 0 && member.GetProperty("encodedBytes").GetInt32() == 83 && member.GetProperty("decodedBytes").GetInt32() == 83);
            Require(pdf.AsSpan(member.GetProperty("encodedBegin").GetInt32()).StartsWith("4 0 "u8));
        }
    }
}
