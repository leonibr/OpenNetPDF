using System.Security.Cryptography;
using System.Text.Json;

internal static class ExtractionPreflight
{
    internal static void Write(string profile, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var prepared = ExtractionCollector.Load(profile, token);
        var root = FlateSources.Repository();
        byte[] ReadProof(string name)
        {
            var path = Path.Combine(root, "tests", "fixtures", "I12", name);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length is > 0 and <= 4194304);
            return File.ReadAllBytes(path);
        }
        var index = ExtractionProofPartition.Validate(ReadProof);
        var paths = new HashSet<string>(StringComparer.Ordinal)
        {
            "tests/fixtures/I12/extraction-proof-partition-index.json", "tests/fixtures/I12/extraction-measurement-profiles-v3.json",
            "tests/fixtures/I12/partition-extraction-proof.py", "tests/fixtures/I12/extraction-measurement-readiness.json",
            "tests/fixtures/I12/extraction-measurement-admission.json", "tests/fixtures/I12/extraction-measurement-runtime-defaults.json",
            "tests/fixtures/I12/extraction-measurement-digest-verification-v2.json", "tests/fixtures/I12/extraction-source-appearance-witness.json",
            "tests/fixtures/I12/extraction-phase-source-witness.json", "tests/fixtures/I12/combined-package-identity.json",
            "tests/fixtures/I12/literal-pdfs.json", "tests/fixtures/I12/additional-literal-pdfs.json", "tests/fixtures/I12/OFL.txt",
            "tests/fixtures/I12/author-literal-pdfs.py", "tests/fixtures/I12/author-additional-pdfs.py",
            "tests/fixtures/I12/author-extraction-measurement-inputs.py", "tests/fixtures/I12/author-extraction-measurement-domains-v2.py",
            "tests/fixtures/I12/prove-extraction-measurement-admission.ps1", "tests/fixtures/I12/verify-extraction-measurement-digests-v2.ps1",
            "tests/fixtures/I11/ABeeZee-Regular.ttf", "tests/fixtures/I11/OFL.txt", "tests/fixtures/I11/font-literals.json",
            "docs/architecture/decisions/I12-operative-binding-and-dispatch.md", "docs/architecture/decisions/I12-operative-candidate.md",
            "docs/architecture/decisions/I12-grammar-and-layout-closure.md", "docs/architecture/decisions/I12-measurement-and-accounting-contract.md",
            "docs/architecture/decisions/I12-lossless-proof-partition.md", "docs/architecture/decisions/I12-correctness-owned-experiment-clarification.md",
            "docs/implementation/steps/I12-04.md", "docs/implementation/evidence/I12-measurement-readiness-reconciliation.md",
            "docs/implementation/evidence/I12-extraction-phase-accounting.md"
        };
        foreach (var part in index.GetProperty("parts").EnumerateArray()) paths.Add("tests/fixtures/I12/" + part.GetProperty("path").GetString());
        using var manifest = JsonDocument.Parse(ReadProof("extraction-measurement-profiles-v3.json"));
        foreach (var row in manifest.RootElement.GetProperty("profiles").EnumerateArray()) paths.Add(row.GetProperty("input").GetString()!);
        foreach (var path in paths.Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var source = Path.Combine(root, path); MultipageExperiment.RejectReparse(Path.GetDirectoryName(source)!);
            var length = new FileInfo(source).Length;
            MultipageEvidence.Require((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0 && length is > 0 and <= 4194304 &&
                files.Sum(identity => identity.bytes) <= 67108864 - length);
            MultipageExperiment.WriteNew(directory, "sources/" + path, File.ReadAllBytes(source));
            files.Add(MultipageExperiment.Identity(directory, "sources/" + path));
        }
        MultipageExperiment.WriteNew(directory, "preflight.pdf", prepared.Input);
        files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 8, profile, outcome = "accepted-prepared-recipe", recipe = prepared.Recipe,
            fixtureManifestSha256 = "9DF8E68ECA40EDA0D9546B0EF26385960BA61CF7579EE76C9FC19EE3FA8A67A0",
            fixtureProofSha256 = prepared.Recipe.GetProperty("proofSha256"), fixtureProofIndexSha256 = prepared.ProofIndexSha256,
            fixtureSemanticProofSha256 = prepared.SemanticProofSha256,
            originalProofArchive = "Original oversize proof retained as provenance; full semantic data archived only through lossless indexed parts.",
            scope = "Correctness/preparation only; actual executing source/runtime inventory separate from historical preparation host and Tool pins."
        }));
        files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        MultipageEvidence.Require(files.Sum(identity => identity.bytes) <= 67108864);
    }
}
