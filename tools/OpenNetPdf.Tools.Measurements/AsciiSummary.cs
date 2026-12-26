using System.Text.Json;
using System.Security.Cryptography;

// Closed schema3 entrypoint; historical schema2 is never interpreted as ASCII evidence.
internal static class AsciiSummary
{
    internal static int Run(string destination) => CapturedSummary.Run(destination, ascii: true);

    internal static void ValidateHarnessProvenance(Func<string, byte[]> input, string runtimeVersion)
    {
        const string evidence = "docs/implementation/evidence/";
        const string proof = evidence + "I07-chain-runtime-proof/";
        string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        JsonElement Json(string path) { using var document = JsonDocument.Parse(input("sources/" + path)); return document.RootElement.Clone(); }
        void Require(bool value) => MultipageEvidence.Require(value);
        Require(Hash(input("sources/" + evidence + "I07-03-runtime-proof-review.md")) == "09E7A88F4755F06C290112F41280B7CEDD1EE5907CA76818F58546B5C0C2388E");
        Require(Hash(input("sources/" + evidence + "I07-03-runtime-proof-identity.json")) == "B1E6BBDA49CC92D114B7E3D1A7D3F07B91C5777A84D685D68E22E20D711F5B54");
        var identity = Json(evidence + "I07-03-runtime-proof-identity.json");
        Require(identity.GetProperty("kind").GetString() == "I07-03-test-only-runtime-proof" &&
            identity.GetProperty("runtime").GetString() == runtimeVersion && !identity.GetProperty("productionApproval").GetBoolean());
        // Match only selected archived historic files. Old Core/config rows are not
        // assertions about today's producer, nor a source-to-native build attestation.
        var selected = new[] { evidence + "I07-03-runtime-proof-worker.md" }
            .Concat(new[] { "Program.cs", "ChainRuntimeProof.csproj", "run-proof.py", "author-nested-fixture.py", "nested-fixed.zlib",
                "nested-fixed-provenance.json", "default-final.json", "strict-final.json", "process-receipts.json", "bin/Release/net10.0/ChainRuntimeProof.dll" }.Select(name => proof + name))
            .Concat(new[] { "empty", "stored", "fixed", "dynamic" }.SelectMany(name => new[] { $"tests/fixtures/I06/{name}.zlib", $"tests/fixtures/I06/{name}.decoded" }));
        foreach (var path in selected)
        {
            var matches = identity.GetProperty("identities").EnumerateArray().Where(row =>
                row.GetProperty("path").GetString()!.Replace('\\', '/').EndsWith("/" + path, StringComparison.Ordinal)).ToArray();
            Require(matches.Length == 1);
            var bytes = input("sources/" + path);
            Require(bytes.LongLength == matches[0].GetProperty("length").GetInt64() && Hash(bytes) == matches[0].GetProperty("sha256").GetString());
        }
        var receipts = Json(proof + "process-receipts.json"); Require(receipts.GetArrayLength() == 2);
        var dllHash = Hash(input("sources/" + proof + "bin/Release/net10.0/ChainRuntimeProof.dll"));
        foreach (var mode in new[] { "default", "strict" })
        {
            var matches = receipts.EnumerateArray().Where(row => row.GetProperty("mode").GetString() == mode).ToArray(); Require(matches.Length == 1);
            var receipt = matches[0]; var bytes = input("sources/" + proof + mode + "-final.json"); var output = Json(proof + mode + "-final.json");
            Require(receipt.GetProperty("exitCode").GetInt32() == 0 && receipt.GetProperty("stderrBytes").GetInt64() == 0 &&
                receipt.GetProperty("drainsQuiescent").GetBoolean() && receipt.GetProperty("timeoutSeconds").GetInt32() == 120 &&
                receipt.GetProperty("perStreamByteCap").GetInt32() == 1048576 && receipt.GetProperty("observations").GetInt32() == 33 &&
                receipt.GetProperty("stdoutBytes").GetInt64() == bytes.LongLength &&
                string.Equals(receipt.GetProperty("stdoutSha256").GetString(), Hash(bytes), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(receipt.GetProperty("dllSha256").GetString(), dllHash, StringComparison.OrdinalIgnoreCase));
            var strict = mode == "strict";
            Require(output.GetProperty("runtime").GetString() == runtimeVersion && output.GetProperty("pid").GetInt32() == receipt.GetProperty("pid").GetInt32() &&
                output.GetProperty("observations").GetArrayLength() == 33 && !output.GetProperty("productionApproval").GetBoolean() &&
                output.GetProperty("strictRequested").GetBoolean() == strict && output.GetProperty("switchPresent").GetBoolean() == strict &&
                output.GetProperty("switchValue").GetBoolean() == strict);
        }
    }

    internal static void ValidatePreflight(string workload, byte[] pdf, JsonElement validation)
    {
        var actual = AsciiPreflight.Validate(workload, pdf, CancellationToken.None);
        foreach (var name in new[] { "schemaVersion", "workload", "C", "U", "Filters", "stageOutputs", "stageHashes", "decodedHash" })
            MultipageEvidence.Require(JsonElement.DeepEquals(validation.GetProperty(name), actual.GetProperty(name)));
    }

    internal static void ValidateAccounting(string workload, JsonElement row)
    {
        // Actual schema/profile/stage/heap-window metadata was already independently
        // bound by AsciiEvidence. Here validate the declared finite policy snapshot.
        var options = row.GetProperty("finiteOptions");
        foreach (var (name, value) in new[]
        {
            ("MaxAccountedStorageBytes", 134217728L), ("MaxWorkPerOperation", 10000000L), ("MaxLifetimeWork", 100000000L),
            ("MaxLifetimeContentBytes", 536870912L), ("MaxPredictorRowBytes", 1048576L), ("MaxPages", 10000L),
            ("MaxIndirectObjects", 250000L), ("MaxDirectNesting", 64L), ("MaxReferenceTraversalDepth", 128L),
            ("MaxTokenBytes", 1048576L), ("MaxCollectionEntries", 100000L), ("MaxDocumentInfoBytes", 65536L),
            ("MaxContentOperatorsPerPage", 100000L), ("MaxGraphicsStateDepth", 64L), ("MaxFilterChainLength", 4L)
        }) MultipageEvidence.Require(options.GetProperty(name).GetInt64() == value);
        MultipageEvidence.Require(row.GetProperty("maxInputBytes").GetInt32() == 262144 && options.GetProperty("deadlineSeconds").GetDouble() == 30 &&
            options.GetProperty("MaxContentBytesPerStream").GetInt64() == (workload == "intermediate-limit" ? 65536 : 67108864));
    }
}
