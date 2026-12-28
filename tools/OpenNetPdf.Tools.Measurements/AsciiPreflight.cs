using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenNetPdf;

internal static class AsciiPreflight
{
    internal static void Write(string workload, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var pdf = AsciiCollector.Load(workload);
        var profile = AsciiCollector.Profile(workload);
        var validation = Validate(workload, pdf, token);
        // Drawing sensitivity uses the unchanged public parser; byte proof above is
        // independent fixed-grammar arithmetic/BCL, never the product decoder alone.
        using (var source = new MemoryStream(pdf, writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144, MaxContentOperatorsPerPage = 10000 }, token))
            MultipageEvidence.Require(document.PageCount == 1 && document.GetPageInfo(0, token).MediaBox == new PdfPageBox(0, 0, 100, 100));
        MultipageExperiment.WriteNew(directory, "preflight.pdf", pdf);
        files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(validation));
        files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        foreach (var name in new[] { "author-ascii-measurement-fixtures.py", $"measurement-{workload}.pdf", $"measurement-{workload}-provenance.json", "measurement-chain-members-provenance.json" })
        {
            var path = Path.Combine(FlateSources.Repository(), "tests", "fixtures", "I07", name);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length <= 262144);
            var archive = "sources/tests/fixtures/I07/" + name;
            MultipageExperiment.WriteNew(directory, archive, File.ReadAllBytes(path));
            files.Add(MultipageExperiment.Identity(directory, archive));
        }
        ArchiveHarness(directory, files);
    }

    internal static void ArchiveHarness(string directory, List<MultipageExperiment.FileIdentity> files)
    {
        var proofRoot = "docs/implementation/evidence/I07-chain-runtime-proof/";
        var proofPaths = new[] { "I07-03-runtime-proof-review.md", "I07-03-runtime-proof-worker.md", "I07-03-runtime-proof-identity.json" }
            .Select(name => "docs/implementation/evidence/" + name)
            .Concat(new[] { "Program.cs", "ChainRuntimeProof.csproj", "run-proof.py", "author-nested-fixture.py", "nested-fixed.zlib",
                "nested-fixed-provenance.json", "default-final.json", "strict-final.json", "process-receipts.json",
                "bin/Release/net10.0/ChainRuntimeProof.dll" }.Select(name => proofRoot + name))
            .Concat(new[] { "empty", "stored", "fixed", "dynamic" }.SelectMany(name => new[] { $"tests/fixtures/I06/{name}.zlib", $"tests/fixtures/I06/{name}.decoded" }));
        foreach (var relative in proofPaths)
        {
            var path = Path.Combine(FlateSources.Repository(), relative);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length is >= 0 and <= 4194304);
            var archive = "sources/" + relative;
            MultipageExperiment.WriteNew(directory, archive, File.ReadAllBytes(path));
            files.Add(MultipageExperiment.Identity(directory, archive));
        }
    }

    internal static JsonElement Validate(string workload, byte[] pdf, CancellationToken token)
    {
        var profile = AsciiCollector.Profile(workload);
        MultipageEvidence.Require(pdf.Length == profile.Length && Convert.ToHexString(SHA256.HashData(pdf)) == profile.Hash);
        var begin = pdf.AsSpan().IndexOf("stream\n"u8) + 7;
        MultipageEvidence.Require(begin >= 7 && begin <= pdf.Length - profile.C);
        var bytes = pdf.AsSpan(begin, profile.C).ToArray();
        var stageHashes = new List<string>();
        foreach (var filter in profile.Filters)
        {
            token.ThrowIfCancellationRequested();
            bytes = filter switch
            {
                "ASCIIHexDecode" => Hex(bytes),
                "ASCII85Decode" => Base85(bytes),
                "FlateDecode" => Inflate(bytes, profile.Stages[stageHashes.Count], token),
                _ => throw new InvalidDataException()
            };
            MultipageEvidence.Require(bytes.Length == profile.Stages[stageHashes.Count]);
            stageHashes.Add(Convert.ToHexString(SHA256.HashData(bytes)));
        }
        var decodedHash = Convert.ToHexString(SHA256.HashData(bytes));
        MultipageEvidence.Require(bytes.Length == 59997 && decodedHash == VectorCollector.ContentHash("dense"));
        return JsonSerializer.SerializeToElement(new
        {
            schemaVersion = 3, workload, profile.C, U = 59997, profile.Filters, stageOutputs = profile.Stages, stageHashes, decodedHash,
            scope = "Trusted fixed literal/ASCII arithmetic and bounded public BCL single-member terminal checks outside children; declared extents, not private counters. Public Core admitted geometry/operator limit is additional evidence."
        });
    }

    private static byte[] Hex(byte[] input)
    {
        MultipageEvidence.Require(input.Length > 0 && input[^1] == (byte)'>' && (input.Length - 1) % 2 == 0);
        return Convert.FromHexString(Encoding.ASCII.GetString(input, 0, input.Length - 1));
    }

    // This oracle handles only the pinned no-whitespace/no-z canonical fixture;
    // it is not a general PDF ASCII85 decoder or a production input boundary.
    private static byte[] Base85(byte[] input)
    {
        MultipageEvidence.Require(input.Length >= 2 && input[^2] == '~' && input[^1] == '>');
        var output = new byte[59997]; var offset = 0;
        for (var start = 0; start < input.Length - 2; start += 5)
        {
            var digits = Math.Min(5, input.Length - 2 - start);
            MultipageEvidence.Require(digits is >= 2 and <= 5);
            ulong tuple = 0;
            for (var digit = 0; digit < 5; digit++)
            {
                var value = digit < digits ? input[start + digit] : (byte)'u';
                MultipageEvidence.Require(value is >= (byte)'!' and <= (byte)'u');
                tuple = tuple * 85 + (uint)(value - '!');
            }
            MultipageEvidence.Require(tuple <= uint.MaxValue && offset <= output.Length - (digits - 1));
            for (var digit = 0; digit < digits - 1; digit++) output[offset++] = (byte)(tuple >> (24 - digit * 8));
        }
        MultipageEvidence.Require(offset == output.Length);
        return output;
    }

    private static byte[] Inflate(byte[] input, int length, CancellationToken token)
    {
        using var source = new MemoryStream(input, writable: false);
        using var codec = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        var output = new byte[length];
        for (var offset = 0; offset < length;)
        {
            token.ThrowIfCancellationRequested();
            var count = codec.Read(output.AsSpan(offset, Math.Min(1024, length - offset)));
            MultipageEvidence.Require(count > 0); offset += count;
        }
        Span<byte> quarantine = stackalloc byte[1];
        MultipageEvidence.Require(codec.Read(quarantine) == 0 && source.Position == source.Length);
        return output;
    }
}
