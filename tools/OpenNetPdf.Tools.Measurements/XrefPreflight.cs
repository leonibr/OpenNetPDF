using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OpenNetPdf;

internal static class XrefPreflight
{
    internal static void Write(string workload, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var pdf = XrefCollector.Load(workload);
        var validation = Validate(workload, pdf, token);
        using (var source = new MemoryStream(pdf, writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144, MaxContentOperatorsPerPage = 6 }, token))
            MultipageEvidence.Require(document.PageCount == 1 && document.GetPageInfo(0, token).MediaBox == new PdfPageBox(0, 0, 100, 100) &&
                document.GetDocumentInfo(token) == new PdfDocumentInfo { Title = "xref index" });
        MultipageExperiment.WriteNew(directory, "preflight.pdf", pdf);
        files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(validation));
        files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        var paths = new[] { "author-measurement.py", "measurement-profiles.json", $"measurement-{workload}.pdf", $"measurement-{workload}.provenance.json" }
            .Select(name => "tests/fixtures/I08/" + name)
            .Append("docs/implementation/evidence/I08-measurement-fixture-review.md");
        foreach (var relative in paths)
        {
            var path = Path.Combine(FlateSources.Repository(), relative);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length is > 0 and <= 262144);
            MultipageExperiment.WriteNew(directory, "sources/" + relative, File.ReadAllBytes(path));
            files.Add(MultipageExperiment.Identity(directory, "sources/" + relative));
        }
        AsciiPreflight.ArchiveHarness(directory, files);
    }

    internal static JsonElement Validate(string workload, byte[] pdf, CancellationToken token)
    {
        var profile = XrefCollector.Profile(workload);
        MultipageEvidence.Require(pdf.Length == profile.Length && Convert.ToHexString(SHA256.HashData(pdf)) == profile.Hash);
        var literal = "10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8;
        MultipageEvidence.Require(pdf.AsSpan().IndexOf(literal) >= 0 && Convert.ToHexString(SHA256.HashData(literal)) == VectorCollector.ContentHash("simple"));
        if (profile.Representation != "classic")
        {
            var marker = "6 0 obj\n<< /Type /XRef"u8;
            var objectStart = pdf.AsSpan().IndexOf(marker);
            MultipageEvidence.Require(objectStart >= 0);
            var relative = pdf.AsSpan(objectStart).IndexOf("stream\n"u8);
            MultipageEvidence.Require(relative >= 0);
            var begin = objectStart + relative + 7;
            MultipageEvidence.Require(profile.C!.Value <= pdf.Length - begin && pdf.AsSpan(begin + profile.C.Value).StartsWith("\nendstream\nendobj\n"u8));
            var encoded = pdf.AsSpan(begin, profile.C.Value).ToArray();
            byte[] decoded;
            if (profile.Representation == "flate")
            {
                using var input = new MemoryStream(encoded, writable: false);
                using var inflater = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
                decoded = new byte[profile.D!.Value];
                for (var offset = 0; offset < decoded.Length;)
                {
                    token.ThrowIfCancellationRequested();
                    var count = inflater.Read(decoded.AsSpan(offset, Math.Min(1024, decoded.Length - offset)));
                    MultipageEvidence.Require(count > 0); offset += count;
                }
                Span<byte> quarantine = stackalloc byte[1];
                MultipageEvidence.Require(inflater.Read(quarantine) == 0 && input.Position == input.Length);
            }
            else decoded = encoded;
            MultipageEvidence.Require(decoded.Length == profile.D && Convert.ToHexString(SHA256.HashData(decoded)) == profile.PayloadHash);
        }
        return JsonSerializer.SerializeToElement(new
        {
            schemaVersion = 4, workload, representation = profile.Representation, indexedEntryCount = profile.Entries,
            indexEncodedBytes = profile.C, finalDecodedBytes = profile.D, indexPayloadSha256 = profile.PayloadHash,
            contentBytes = 36, contentSha256 = VectorCollector.ContentHash("simple"), expectedTitle = "xref index",
            scope = "Independently reviewed exact fixed fixture and bounded BCL index/member check outside children; not general malformed-member conformance or private counters."
        });
    }
}
