using System.Security.Cryptography;
using System.Text.Json;

internal static class TextSummary
{
    internal static int Run(string directory) => CapturedSummary.Run(directory, ascii: false, texts: true);
    internal static TextCollector.PreparedInput ValidateFixtureProvenance(string profile, Func<string, byte[]> input,
        HashSet<string> sourcePaths)
    {
        void Require(bool value) => MultipageEvidence.Require(value);
        string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        void Pin(string path, string hash) => Require(Hash(input("sources/" + path)) == hash);
        foreach (var (path, hash) in new[]
        {
            ("docs/implementation/steps/I11-04.md", "EF34211FEF9FF13EFB74A15F95601C422100305ACC63C02D2B01E411B4CBE774"),
            ("docs/architecture/decisions/I11-measurement-and-web-contract.md", "39B8B509CC56540B77170BE6244FCDAF09AB77C5B7800EFA45B303C284C74732"),
            ("docs/architecture/decisions/I11-measurement-and-web-proposal.md", "94E31E104699798428C238AF677778AA2A2D089E16153DBCDA490DB26EAC31DE"),
            ("docs/architecture/decisions/I11-04-preparation-binding-and-dispatch.md", "322412A711C32D68C15EB61939ADA0F652ADC923F955608ABDFFA8ADF3E12DDB"),
            ("docs/implementation/evidence/I11-02-review.md", "EC0AB505DDADC84121C704F381F113F6F56C7FFFABEA847F4585F2893F0C4095"),
            ("docs/implementation/evidence/I11-03-review.md", "6D2508F391625483140FE762DBCE1DA4F75D299DCCE877E8A43A9FCCF975347A"),
            ("docs/implementation/evidence/I11-02-03-current-identity.json", "F86D46246FD0454C0DB4B58331047F961B25BF3AE463528E42C7594FFEA70E35"),
            ("docs/implementation/evidence/I11-04-preparation-identity.json", "62B0268BDBD5C26AD75F92553681601328C471D711F6DB95313DCF82B7D665E2"),
            ("docs/implementation/evidence/I11-04-preparation-binding-review.md", "60C3DDEA082D14FFD9ECD9FD963B12F401FAE3BA727F0F49196D4B28AB17D33F"),
            ("docs/implementation/evidence/I11-04-preparation-content-review.md", "5477FD99DF2845086F678EEB438B0A4DCBD06D356FA051860CF75096DEF0C387"),
            ("docs/implementation/evidence/I11-text-measurement-initial-data-review.md", "8EC2431135F81B2C8EFCA77A0C06C3A235029AB7895BE1F35A67CDD3FCB4DC07"),
            ("docs/implementation/evidence/I11-text-measurement-extraction-review.md", "409DA685BD8BA979EA1132D1338D4307CFF52B904CEE6AE6174A093CE0C78E80"),
            ("docs/implementation/evidence/I11-text-measurement-manifest-review.md", "E89FA69CDF3ACBE6FDABBBB135A9370E80E20C7184EA8FC5EF7CD694E45CF00D")
        }) Pin(path, hash);
        const string prefix = "sources/tests/fixtures/I11/";
        foreach (var (name, hash) in new[]
        {
            ("ABeeZee-Regular.ttf", "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9"),
            ("OFL.txt", "F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE"),
            ("font-literals.json", "1895D2233CDF861CCDA7E4DD7A9854428AF334213DDFF4399DB441F833296DFA"),
            ("text-measurement-profiles.json", "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0"),
            ("text-measurement-proof.json", "D74A7EB4E342D33964CBE06555A770DE686A18F568E0ECC57BB6ACC18613FA53"),
            ("text-measurement-author.py", "3B217103C7390A4431B4EBF49B19CB3E0A3A8E746DE301F2B8AEC7FB9A8821DC"),
            ("text-measurement-runtime-and-defaults.json", "0EC72F0917CD45B34E35BEDAA311D490DE9F5EE8DDA1FCFDFD944671E38CBD6C"),
            ("text-measurement-public-observations.json", "3A855F0BD5846E22A84278AECB5F4B946C9DE04D8AD62213EA39A9A972950C44"),
            ("text-measurement-produce-before-display-fix.ps1", "867190476FA21F634E749938C16AE8E84C522A959A8AEF7CF0F546B851C30873"),
            ("text-measurement-produce.ps1", "6ABA9DD4BE36971421604F1ECFE184B9BF1A251A33FD3E75BF92D539428A8C65"),
            ("text-measurement-extraction-proof.json", "81DBF2D75C1D85688F29E2BAD6197016DE7B0A025D5AB91BD4A1A11AD46C8858"),
            ("text-measurement-extract.ps1", "5C4C3B199DE593DDFB612CA592C6D4AFB6C6787FE3D13FA04DC1989516BF0967")
        }) Require(Hash(input(prefix + name)) == hash);
        using var proof = JsonDocument.Parse(input(prefix + "text-measurement-proof.json"));
        var requiredCore = proof.RootElement.GetProperty("bindings").EnumerateArray().Select(row => row.GetProperty("path").GetString()!)
            .Where(path => path.StartsWith("src/PdfLibrary.Core/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Require(requiredCore.Count == 30 && requiredCore.IsSubsetOf(sourcePaths.Where(path => path.StartsWith("src/PdfLibrary.Core/", StringComparison.Ordinal))));
        using var manifest = JsonDocument.Parse(input(prefix + "text-measurement-profiles.json"));
        var recipes = manifest.RootElement.GetProperty("profiles").EnumerateArray().ToArray();
        Require(recipes.Length == 7 && recipes.Select(row => row.GetProperty("profile").GetString()).Distinct().Count() == 7);
        foreach (var recipe in recipes.Where(row => row.GetProperty("profile").GetString() != "register-only"))
        {
            var pdf = input(prefix + "text-measurement-" + recipe.GetProperty("profile").GetString() + ".pdf");
            Require(pdf.Length == recipe.GetProperty("expectedOutputBytes").GetInt32() && Hash(pdf) == recipe.GetProperty("expectedOutputSha256").GetString());
        }
        var selected = recipes.Single(row => row.GetProperty("profile").GetString() == profile).Clone();
        var text = profile == "register-only" ? null : profile.StartsWith("short-", StringComparison.Ordinal) ? "H A!" :
            profile.StartsWith("latin95-", StringComparison.Ordinal) ? new string(Enumerable.Range(32, 95).Select(value => (char)value).ToArray()) : new string('H', 4096);
        return new(input(prefix + "ABeeZee-Regular.ttf"), text is null ? null : new byte[262144], text, selected);
    }

    internal static void ValidatePreflight(string profile, TextCollector.PreparedInput prepared, JsonElement validation)
    {
        MultipageEvidence.Require(validation.EnumerateObject().Count() == 9 && validation.GetProperty("schemaVersion").GetInt32() == 7 &&
            validation.GetProperty("profile").GetString() == profile && validation.GetProperty("outcome").GetString() == "accepted-prepared-recipe" &&
            validation.GetProperty("fontBytes").GetInt32() == 46016 && validation.GetProperty("fontSha256").GetString() == prepared.Recipe.GetProperty("fontSha256").GetString() &&
            JsonElement.DeepEquals(validation.GetProperty("recipe"), prepared.Recipe) &&
            validation.GetProperty("fixtureManifestSha256").GetString() == "29E610DEC4CD16E64560B4EDAE89EFC17BF9938947230CABD055F89B897D81F0" &&
            validation.GetProperty("fixtureProofSha256").GetString() == "D74A7EB4E342D33964CBE06555A770DE686A18F568E0ECC57BB6ACC18613FA53");
    }
}
