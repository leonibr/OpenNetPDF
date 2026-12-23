using System.Security.Cryptography;
using System.Text.Json;

internal static class TextPreflight
{
    internal static void Write(string profile, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var prepared = TextCollector.Load(profile);
        var root = FlateSources.Repository();
        foreach (var path in new[]
        {
            "tests/fixtures/I11/ABeeZee-Regular.ttf", "tests/fixtures/I11/OFL.txt", "tests/fixtures/I11/font-literals.json",
            "tests/fixtures/I11/text-measurement-profiles.json", "tests/fixtures/I11/text-measurement-proof.json",
            "tests/fixtures/I11/text-measurement-author.py", "tests/fixtures/I11/text-measurement-public-observations.json",
            "tests/fixtures/I11/text-measurement-produce-before-display-fix.ps1", "tests/fixtures/I11/text-measurement-produce.ps1",
            "tests/fixtures/I11/text-measurement-extraction-proof.json", "tests/fixtures/I11/text-measurement-extract.ps1",
            "tests/fixtures/I11/text-measurement-runtime-and-defaults.json", "tests/fixtures/I11/text-measurement-core-compile.json",
            "docs/architecture/decisions/I11-measurement-and-web-contract.md", "docs/architecture/decisions/I11-measurement-and-web-proposal.md",
            "docs/architecture/decisions/I11-04-preparation-binding-and-dispatch.md", "docs/implementation/steps/I11-04.md",
            "docs/implementation/evidence/I11-02-03-current-identity.json", "docs/implementation/evidence/I11-02-review.md",
            "docs/implementation/evidence/I11-03-review.md", "docs/implementation/evidence/I11-04-preparation-identity.json",
            "docs/implementation/evidence/I11-04-preparation-binding-review.md"
            , "docs/implementation/evidence/I11-04-preparation-content-review.md",
            "docs/implementation/evidence/I11-text-measurement-initial-data-review.md",
            "docs/implementation/evidence/I11-text-measurement-extraction-review.md",
            "docs/implementation/evidence/I11-text-measurement-manifest-review.md"
        }.Concat(new[] { "short-none", "short-flate", "latin95-none", "latin95-flate", "long4096-none", "long4096-flate" }
            .Select(name => "tests/fixtures/I11/text-measurement-" + name + ".pdf")))
        {
            token.ThrowIfCancellationRequested();
            var source = Path.Combine(root, path);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(source)!);
            MultipageEvidence.Require((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0 && new FileInfo(source).Length <= 4194304);
            MultipageExperiment.WriteNew(directory, "sources/" + path, File.ReadAllBytes(source));
            files.Add(MultipageExperiment.Identity(directory, "sources/" + path));
        }
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 7, profile, outcome = "accepted-prepared-recipe", fontBytes = prepared.Font.Length,
            fontSha256 = Convert.ToHexString(SHA256.HashData(prepared.Font)), recipe = prepared.Recipe,
            fixtureManifestSha256 = "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0",
            fixtureProofSha256 = "D74A7EB4E342D33964CBE06555A770DE686A18F568E0ECC57BB6ACC18613FA53",
            scope = "Archived independently accepted fixed public recipe and oracle evidence; no measured counters or preparation-host claim about child runtime."
        }));
        files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
    }
}
