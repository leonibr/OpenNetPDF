using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

// Dormant, in-memory preparation validator. No file loading, collector, row schema or readiness dispatch.
internal static class JpegPreparationManifest
{
    internal enum Stage { PreparationOnly, EvidenceComplete }
    internal sealed record Artifact(string Id, ReadOnlyMemory<byte> Bytes, string Sha256);
    internal sealed record Reference(string? ArtifactId, string? UnavailableReason);
    internal sealed record Fixture(string DomainId, string Origin, string RowOrder, string ChannelOrder,
        Reference RawSource, Reference EncodedJpeg, Reference License, Reference Generator,
        Reference MarkerProof, Reference PositiveAdmission, Reference FinalDecodedOracle, Reference PlacementRoiTolerance,
        int? Width, int? Height, int? Components, int? Precision, string? JfifVersion,
        string? Sampling, int? Scans, bool? HasApp1, bool? HasIcc);
    internal sealed record Recipe(string ProfileId, Reference OutputPdf, Reference OutputResourceReaderProof,
        Reference CapacityAdmission, long? OutputBytes, string? OutputSha256, string? OutputReason,
        long? CallerEncodedBytes, string? CallerEncodedReason, int? OutputCapacity,
        JsonElement BuildOptions, JsonElement JpegOptions, JsonElement OpenOptions, JsonElement SaveOptions);
    internal sealed record Manifest(Stage Stage, IReadOnlyList<Fixture> Fixtures, IReadOnlyList<Recipe> Recipes,
        IReadOnlyList<Artifact> Artifacts, Reference ExecutingSourcesAndConfig, Reference EntryAndRuntime,
        Reference HostFacts, string? HostInformationReason);
    internal sealed record Result(Stage Stage, bool EvidenceFieldsComplete, bool IndependentReviewRequired,
        bool CaptureAuthorized);

    internal static Result Validate(Manifest manifest)
    {
        void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition) { if (!condition) throw new InvalidDataException("Inconsistent JPEG preparation manifest."); }
        Require(manifest.Stage is Stage.PreparationOnly or Stage.EvidenceComplete);
        Require(manifest.Fixtures.Count == 4 && manifest.Recipes.Count == 12 && manifest.Artifacts.Count <= 256);
        var artifacts = new Dictionary<string, Artifact>(StringComparer.Ordinal);
        long aggregate = 0;
        foreach (var artifact in manifest.Artifacts)
        {
            Require(!string.IsNullOrWhiteSpace(artifact.Id) && artifact.Id.Length <= 128 && artifacts.TryAdd(artifact.Id, artifact));
            Require(artifact.Bytes.Length > 0 && artifact.Bytes.Length <= 4194304);
            aggregate = checked(aggregate + artifact.Bytes.Length); Require(aggregate <= 67108864);
            Require(IsHash(artifact.Sha256) && Convert.ToHexString(SHA256.HashData(artifact.Bytes.Span)) == artifact.Sha256);
        }
        bool complete = true;
        Artifact? Resolve(Reference reference, params string[] absentReasons)
        {
            if (reference.ArtifactId is null)
            {
                Require(absentReasons.Contains(reference.UnavailableReason, StringComparer.Ordinal));
                complete = false;
                return null;
            }
            Require(reference.UnavailableReason is null && artifacts.ContainsKey(reference.ArtifactId));
            return artifacts[reference.ArtifactId];
        }
        void FixtureReference(Reference reference) => Resolve(reference, "FixtureNotProduced");
        var fixtures = new Dictionary<string, Fixture>(StringComparer.Ordinal);
        foreach (var fixture in manifest.Fixtures)
        {
            var domain = JpegProfileDefinitions.Domains.SingleOrDefault(value => value.Id == fixture.DomainId);
            Require(domain is not null && fixtures.TryAdd(fixture.DomainId, fixture));
            Require(fixture.Origin == "SelfAuthoredSyntheticCc0" && fixture.RowOrder == "TopRowFirst" &&
                fixture.ChannelOrder == (domain!.Components == 1 ? "Gray8" : "RGB8"));
            var raw = Resolve(fixture.RawSource, "FixtureNotProduced");
            if (raw is not null)
            {
                Require(raw.Bytes.Length == domain.SourceSamples);
                var samples = raw.Bytes.Span;
                var offset = 0;
                for (var y = 0; y < domain.Height; y++)
                    for (var x = 0; x < domain.Width; x++)
                        for (var channel = 0; channel < domain.Components; channel++)
                            Require(samples[offset++] == domain.ExpectedSample(x, y, channel));
            }
            var encoded = Resolve(fixture.EncodedJpeg, "FixtureNotProduced");
            if (encoded is null)
                Require(fixture.Width is null && fixture.Height is null && fixture.Components is null &&
                    fixture.Precision is null && fixture.JfifVersion is null && fixture.Sampling is null &&
                    fixture.Scans is null && fixture.HasApp1 is null && fixture.HasIcc is null);
            else
                Require(fixture.Width == domain.Width && fixture.Height == domain.Height && fixture.Components == domain.Components &&
                    fixture.Precision == 8 && fixture.JfifVersion == "1.02" && fixture.Scans == 1 &&
                    fixture.Sampling == (domain.Components == 1 ? "Gray1x1" : "YCbCr444") && fixture.HasApp1 == false && fixture.HasIcc == false);
            FixtureReference(fixture.License); FixtureReference(fixture.Generator); FixtureReference(fixture.MarkerProof);
            FixtureReference(fixture.PositiveAdmission); FixtureReference(fixture.FinalDecodedOracle); FixtureReference(fixture.PlacementRoiTolerance);
            // Encoded metadata is a consistent declaration backed by identified proof, not a decoder or proof-content oracle.
            if (encoded is not null) Require(fixture.MarkerProof.ArtifactId is not null);
        }
        var profiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in manifest.Recipes)
        {
            var profile = JpegProfileDefinitions.Get(recipe.ProfileId);
            Require(profiles.Add(profile.Id) && recipe.OutputCapacity == profile.OutputCapacity);
            Require(OptionsEqual(recipe.BuildOptions, profile.BuildOptions()) && OptionsEqual(recipe.JpegOptions, profile.JpegOptions()) &&
                OptionsEqual(recipe.OpenOptions, profile.OpenOptions()) && OptionsEqual(recipe.SaveOptions, profile.SaveOptions()));
            var fixture = fixtures[profile.Source.Id];
            var encoded = fixture.EncodedJpeg.ArtifactId is null ? null : artifacts[fixture.EncodedJpeg.ArtifactId];
            if (encoded is null) Require(recipe.CallerEncodedBytes is null && recipe.CallerEncodedReason == "FixtureNotProduced");
            else Require(recipe.CallerEncodedBytes == encoded.Bytes.Length && recipe.CallerEncodedReason is null);
            if (profile.RegistrationOnly)
            {
                Require(recipe.OutputPdf.ArtifactId is null && recipe.OutputPdf.UnavailableReason == "RegistrationOnly" &&
                    recipe.OutputResourceReaderProof.ArtifactId is null && recipe.OutputResourceReaderProof.UnavailableReason == "RegistrationOnly" &&
                    recipe.CapacityAdmission.ArtifactId is null && recipe.CapacityAdmission.UnavailableReason == "RegistrationOnly" &&
                    recipe.OutputBytes is null && recipe.OutputSha256 is null && recipe.OutputReason == "RegistrationOnly");
            }
            else
            {
                var output = Resolve(recipe.OutputPdf, "FixtureNotProduced");
                Resolve(recipe.OutputResourceReaderProof, "FixtureNotProduced");
                Resolve(recipe.CapacityAdmission, "FixtureAdmissionUnproved");
                if (output is null)
                    Require(recipe.OutputBytes is null && recipe.OutputSha256 is null && recipe.OutputReason == "FixtureNotProduced");
                else
                {
                    Require(encoded is not null && recipe.OutputBytes == output.Bytes.Length && recipe.OutputBytes <= 262144 &&
                        recipe.OutputSha256 == output.Sha256 && recipe.OutputReason is null &&
                        recipe.OutputResourceReaderProof.ArtifactId is not null && recipe.CapacityAdmission.ArtifactId is not null);
                }
            }
        }
        Resolve(manifest.ExecutingSourcesAndConfig, "SourceIdentityUnproved");
        Resolve(manifest.EntryAndRuntime, "RuntimeIdentityUnproved");
        if (manifest.HostFacts.ArtifactId is null)
            Require(manifest.HostInformationReason == "HostInformationUnavailable");
        else Require(manifest.HostInformationReason is null);
        Resolve(manifest.HostFacts, "HostInformationUnavailable");
        if (manifest.Stage == Stage.EvidenceComplete) Require(complete);
        // A structurally complete manifest is never an independent semantic verdict or official-run eligibility.
        return new Result(manifest.Stage, complete, IndependentReviewRequired: true, CaptureAuthorized: false);
    }

    private static bool IsHash(string value) => value.Length == 64 && value != new string('0', 64) &&
        value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static bool OptionsEqual<T>(JsonElement actual, T expected) => actual.ValueKind != JsonValueKind.Undefined &&
        JsonNode.DeepEquals(JsonNode.Parse(actual.GetRawText()), JsonNode.Parse(JsonSerializer.Serialize(expected)));
}
