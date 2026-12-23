using System.Security.Cryptography;
using System.Text.Json;

internal static class ExtractionSummary
{
    internal static int Run(string directory) => CapturedSummary.Run(directory, ascii: false, extractions: true);

    internal static ExtractionCollector.PreparedInput ValidateFixtureProvenance(string profile, Func<string, byte[]> input,
        HashSet<string> sourcePaths, IEnumerable<string> retainedPaths)
    {
        void Require(bool condition) => MultipageEvidence.Require(condition);
        string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        const string prefix = "sources/tests/fixtures/I12/";
        var retained = retainedPaths.ToHashSet(StringComparer.Ordinal);
        var manifestPath = new[] { "extraction-measurement-profiles-v2.json", "extraction-measurement-profiles-v3.json" }
            .SingleOrDefault(name => retained.Contains(prefix + name));
        Require(manifestPath is not null);
        var manifestHash = manifestPath == "extraction-measurement-profiles-v2.json"
            ? "B374558DFEF00035F5F63DF4BDE94C387F7E4D91BCA549875F47BCAFC3DB8951"
            : ExtractionCollector.ManifestHash;
        var manifestBytes = input(prefix + manifestPath!);
        Require(Hash(manifestBytes) == manifestHash);
        using var manifest = JsonDocument.Parse(manifestBytes);
        var recipes = manifest.RootElement.GetProperty("profiles").EnumerateArray().ToArray();
        Require(recipes.Length == 6 && recipes.Select(row => row.GetProperty("profile").GetString()).Distinct().Count() == 6);
        foreach (var row in recipes)
        {
            var bytes = input("sources/" + row.GetProperty("input").GetString());
            Require(bytes.Length == row.GetProperty("inputBytes").GetInt32() && Hash(bytes) == row.GetProperty("inputSha256").GetString());
        }
        Require(Hash(input("sources/tests/fixtures/I11/ABeeZee-Regular.ttf")) == "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9" &&
            Hash(input("sources/tests/fixtures/I11/OFL.txt")) == "F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE");
        foreach (var (path, hash) in new[]
        {
            ("I12-measurement-and-accounting-contract.md", "19080413861B17C96E6874CF1FE712E089D886D03F075D20BBCAC6B6E78528AF"),
            ("I12-lossless-proof-partition.md", "E8549390B13819A5D8136DB358018CF76F3FEF3B28E3A33AD8FC5E64FEF6C4F6"),
            ("I12-correctness-owned-experiment-clarification.md", "0EE86CE0EDC3BD03D2675831625FE5F583464ABD74398F4D787817924D298929")
        }) Require(Hash(input("sources/docs/architecture/decisions/" + path)) == hash);
        var core = manifest.RootElement.GetProperty("bindings").EnumerateArray()
            .Where(row => row.GetProperty("path").GetString()!.StartsWith("src/PdfLibrary.Core/", StringComparison.Ordinal) && row.GetProperty("path").GetString()!.EndsWith(".cs", StringComparison.Ordinal)).ToArray();
        Require(core.Length == 37 && core.Select(row => row.GetProperty("path").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase)
            .IsSubsetOf(sourcePaths.Where(path => path.StartsWith("src/PdfLibrary.Core/", StringComparison.Ordinal))));
        foreach (var binding in core)
        {
            var bytes = input("sources/" + binding.GetProperty("path").GetString());
            Require(bytes.Length == binding.GetProperty("bytes").GetInt32() && Hash(bytes) == binding.GetProperty("sha256").GetString());
        }
        var index = ExtractionProofPartition.Validate(name => input(prefix + name));
        var expectedParts = index.GetProperty("parts").EnumerateArray().Select(part => prefix + part.GetProperty("path").GetString()).ToHashSet(StringComparer.Ordinal);
        Require(expectedParts.SetEquals(retained.Where(path => path.StartsWith(prefix + "extraction-proof-parts/", StringComparison.Ordinal))));
        var selected = recipes.Single(row => row.GetProperty("profile").GetString() == profile).Clone();
        var bytesInput = input("sources/" + selected.GetProperty("input").GetString());
        return new(bytesInput, selected, selected.GetProperty("query").GetString()!, new { }, manifestHash,
            Hash(input(prefix + "extraction-proof-partition-index.json")), index.GetProperty("canonicalCombinedSemanticSha256").GetString()!);
    }

    internal static void ValidatePreflight(ExtractionCollector.PreparedInput prepared, string profile, byte[] preflight, JsonElement validation)
    {
        MultipageEvidence.Require(validation.GetProperty("schemaVersion").GetInt32() == 8 && validation.GetProperty("profile").GetString() == profile &&
            validation.GetProperty("outcome").GetString() == "accepted-prepared-recipe" && JsonElement.DeepEquals(validation.GetProperty("recipe"), prepared.Recipe) &&
            validation.GetProperty("fixtureManifestSha256").GetString() == prepared.FixtureManifestSha256 &&
            validation.GetProperty("fixtureProofSha256").GetString() == prepared.Recipe.GetProperty("proofSha256").GetString() &&
            validation.GetProperty("fixtureProofIndexSha256").GetString() == prepared.ProofIndexSha256 &&
            validation.GetProperty("fixtureSemanticProofSha256").GetString() == prepared.SemanticProofSha256 &&
            preflight.AsSpan().SequenceEqual(prepared.Input));
    }
}
