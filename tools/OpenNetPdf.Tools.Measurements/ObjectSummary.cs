using System.Security.Cryptography;
using System.Text.Json;

// Schema5 facade validates retained producer evidence, never today's historic source set.
internal static class ObjectSummary
{
    internal static int Run(string directory) => CapturedSummary.Run(directory, ascii: false, objects: true);
    internal static void ValidatePreflight(string workload, byte[] pdf, JsonElement validation)
        => MultipageEvidence.Require(JsonElement.DeepEquals(validation, ObjectPreflight.Validate(workload, pdf, CancellationToken.None)));

    internal static void ValidateAccounting(string workload, JsonElement row)
    {
        AsciiSummary.ValidateAccounting(workload, row);
        var retained = row.GetProperty("callerRetention");
        MultipageEvidence.Require(retained.GetProperty("borrowedPinnedArray").GetBoolean() && retained.GetProperty("arrayBytes").GetInt32() == ObjectCollector.Profile(workload).Length);
    }

    internal static void ValidateFixtureProvenance(string workload, Func<string, byte[]> input)
    {
        void Pin(string path, string hash) => MultipageEvidence.Require(Convert.ToHexString(SHA256.HashData(input("sources/" + path))) == hash);
        Pin("docs/implementation/evidence/I09-measurement-fixture-review.md", "CAE6D49C87C5D095ED86D78FA3607D61426659AA9BEC637AF6CBBFEA7DBFBC1E");
        Pin("docs/implementation/evidence/I09-reader-review.md", "5834E94E6044BC5DCC7B7D8A2803B5AF4A0E92E6FF5EED937EE01F453F6E2D01");
        Pin("docs/implementation/steps/I09-03-source-handoff.md", "E73B85AA8E2A181279E114AB64485997222FA843B33D081B11FF770C4E67C33B");
        const string prefix = "sources/tests/fixtures/I09/";
        MultipageEvidence.Require(Convert.ToHexString(SHA256.HashData(input(prefix + "author-measurement.py"))) == "8FF4F639E0735B60B3711A72DC66E7EFF1374DAD8345DE9608351F8FE86FC18F" &&
            Convert.ToHexString(SHA256.HashData(input(prefix + "measurement-profiles.json"))) == "8A8DC336E0BDC9A72C44DC4A20A2F0B213CE0B79570217A69EEE3442C5E1CB85");
        using var manifest = JsonDocument.Parse(input(prefix + "measurement-profiles.json"));
        var rows = manifest.RootElement.EnumerateArray().ToArray();
        MultipageEvidence.Require(rows.Length == 6 && rows.Select(x => x.GetProperty("profile").GetString()).Distinct().Count() == 6);
        foreach (var row in rows)
        {
            var name = row.GetProperty("profile").GetString()!; var expected = ObjectCollector.Profile(name);
            var pdf = input(prefix + "object-measurement-" + name + ".pdf");
            MultipageEvidence.Require(pdf.Length == expected.Length && Convert.ToHexString(SHA256.HashData(pdf)) == expected.Hash);
            using var receipt = JsonDocument.Parse(input(prefix + "object-measurement-" + name + ".provenance.json"));
            MultipageEvidence.Require(JsonElement.DeepEquals(row, receipt.RootElement));
        }
        MultipageEvidence.Require(rows.Any(row => row.GetProperty("profile").GetString() == workload));
    }
}
