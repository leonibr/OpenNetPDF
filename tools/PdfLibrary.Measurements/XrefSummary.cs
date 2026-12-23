using System.Security.Cryptography;
using System.Text.Json;

// Closed schema4 facade; captured producer inventories do not equal today's consumer tree.
internal static class XrefSummary
{
    internal static int Run(string directory) => CapturedSummary.Run(directory, ascii: false, xref: true);

    internal static void ValidatePreflight(string workload, byte[] pdf, JsonElement validation)
        => MultipageEvidence.Require(JsonElement.DeepEquals(validation, XrefPreflight.Validate(workload, pdf, CancellationToken.None)));

    internal static void ValidateAccounting(string workload, JsonElement row)
    {
        AsciiSummary.ValidateAccounting(workload, row);
        var retained = row.GetProperty("callerRetention");
        MultipageEvidence.Require(retained.GetProperty("borrowedPinnedArray").GetBoolean() &&
            retained.GetProperty("arrayBytes").GetInt32() == XrefCollector.Profile(workload).Length);
    }

    internal static void ValidateFixtureProvenance(string workload, Func<string, byte[]> input)
    {
        const string prefix = "sources/tests/fixtures/I08/";
        var review = input("sources/docs/implementation/evidence/I08-measurement-fixture-review.md");
        MultipageEvidence.Require(Convert.ToHexString(SHA256.HashData(review)) == "61F088E7EAEECB0A7A0D0D8E69FED5BB20FB330B828B2DA447DE5E33901BA769");
        MultipageEvidence.Require(input(prefix + "author-measurement.py").Length > 0);
        var profile = XrefCollector.Profile(workload);
        var pdf = input(prefix + $"measurement-{workload}.pdf");
        MultipageEvidence.Require(pdf.Length == profile.Length && Convert.ToHexString(SHA256.HashData(pdf)) == profile.Hash);
        using var provenance = JsonDocument.Parse(input(prefix + $"measurement-{workload}.provenance.json"));
        using var profiles = JsonDocument.Parse(input(prefix + "measurement-profiles.json"));
        var entries = profiles.RootElement.EnumerateArray().ToArray();
        MultipageEvidence.Require(entries.Length == 6 && entries.Select(x => x.GetProperty("profile").GetString()).Distinct().Count() == 6);
        foreach (var row in entries)
        {
            var name = row.GetProperty("profile").GetString()!;
            var expected = XrefCollector.Profile(name);
            MultipageEvidence.Require(row.GetProperty("bytes").GetInt32() == expected.Length && row.GetProperty("sha256").GetString() == expected.Hash &&
                row.GetProperty("representation").GetString() == expected.Representation && row.GetProperty("indexedEntryCount").GetInt32() == expected.Entries &&
                row.GetProperty("Size").GetInt32() == expected.Entries && row.GetProperty("contentBytes").GetInt32() == 36 &&
                row.GetProperty("contentSha256").GetString() == VectorCollector.ContentHash("simple") && row.GetProperty("expectedTitle").GetString() == "xref index");
            MultipageEvidence.Require(expected.C.HasValue ? row.GetProperty("indexEncodedBytes").GetInt32() == expected.C : row.GetProperty("indexEncodedBytes").ValueKind == JsonValueKind.Null);
            MultipageEvidence.Require(expected.D.HasValue ? row.GetProperty("finalDecodedBytes").GetInt32() == expected.D : row.GetProperty("finalDecodedBytes").ValueKind == JsonValueKind.Null);
            MultipageEvidence.Require(row.GetProperty("indexPayloadSha256").GetString() == expected.PayloadHash);
        }
        MultipageEvidence.Require(JsonElement.DeepEquals(provenance.RootElement, entries.Single(x => x.GetProperty("profile").GetString() == workload)));
    }
}
