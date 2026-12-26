using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OpenNetPdf;

internal static class ObjectPreflight
{
    internal static void Write(string workload, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var pdf = ObjectCollector.Load(workload); var validation = Validate(workload, pdf, token);
        using (var source = new MemoryStream(pdf, writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144, MaxContentOperatorsPerPage = 6 }, token))
            MultipageEvidence.Require(document.PageCount == 1 && document.GetPageInfo(0, token).MediaBox == new PdfPageBox(0, 0, 100, 100) && document.GetDocumentInfo(token) == new PdfDocumentInfo { Title = "object stream" });
        MultipageExperiment.WriteNew(directory, "preflight.pdf", pdf); files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(validation)); files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        var profiles = new[] { "ordinary-small", "object-small", "flate-small", "ordinary-1000", "object-1000", "flate-1000" };
        var paths = new[] { "author-measurement.py", "measurement-profiles.json" }.Concat(profiles.SelectMany(name => new[] { $"object-measurement-{name}.pdf", $"object-measurement-{name}.provenance.json" }))
            .Select(name => "tests/fixtures/I09/" + name).Concat(new[] { "docs/implementation/evidence/I09-measurement-fixture-review.md", "docs/implementation/evidence/I09-reader-review.md", "docs/implementation/steps/I09-03-source-handoff.md" });
        foreach (var relative in paths)
        {
            var path = Path.Combine(FlateSources.Repository(), relative); MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            // The trusted six-profile arithmetic manifest is270823 bytes; this archive cap is separate from PDF input limits.
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length is > 0 and <= 4194304);
            MultipageExperiment.WriteNew(directory, "sources/" + relative, File.ReadAllBytes(path)); files.Add(MultipageExperiment.Identity(directory, "sources/" + relative));
        }
        AsciiPreflight.ArchiveHarness(directory, files);
    }

    internal static JsonElement Validate(string workload, byte[] pdf, CancellationToken token)
    {
        var profile = ObjectCollector.Profile(workload);
        MultipageEvidence.Require(pdf.Length == profile.Length && Hash(pdf) == profile.Hash && pdf.AsSpan().IndexOf("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8) >= 0);
        var xref = pdf.AsSpan().IndexOf("7 0 obj\n<< /Type /XRef"u8); MultipageEvidence.Require(xref >= 0);
        var indexBegin = xref + pdf.AsSpan(xref).IndexOf("stream\n"u8) + 7; var indexLength = profile.Entries * 7;
        MultipageEvidence.Require(indexBegin >= xref + 7 && indexLength <= pdf.Length - indexBegin && Hash(pdf.AsSpan(indexBegin, indexLength)) == profile.IndexHash && pdf.AsSpan(indexBegin + indexLength).StartsWith("\nendstream\nendobj\n"u8));
        string? encodedHash = null;
        if (profile.Representation != "ordinary")
        {
            var start = pdf.AsSpan().IndexOf("6 0 obj\n<< /Type /ObjStm"u8); MultipageEvidence.Require(start >= 0);
            var begin = start + pdf.AsSpan(start).IndexOf("stream\n"u8) + 7;
            MultipageEvidence.Require(begin >= start + 7 && profile.C!.Value <= pdf.Length - begin && pdf.AsSpan(begin + profile.C.Value).StartsWith("\nendstream\nendobj\n"u8));
            var encoded = pdf.AsSpan(begin, profile.C!.Value).ToArray(); encodedHash = Hash(encoded); byte[] decoded;
            if (profile.Representation == "object-flate")
            {
                using var source = new MemoryStream(encoded, writable: false); using var inflater = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
                decoded = new byte[profile.D!.Value];
                for (var offset = 0; offset < decoded.Length;)
                {
                    token.ThrowIfCancellationRequested(); var count = inflater.Read(decoded.AsSpan(offset, Math.Min(1024, decoded.Length - offset)));
                    MultipageEvidence.Require(count > 0); offset += count;
                }
                Span<byte> quarantine = stackalloc byte[1]; MultipageEvidence.Require(inflater.Read(quarantine) == 0 && source.Position == source.Length);
            }
            else decoded = encoded;
            MultipageEvidence.Require(decoded.Length == profile.D && Hash(decoded) == profile.PayloadHash);
        }
        return JsonSerializer.SerializeToElement(new { schemaVersion = 5, workload, representation = profile.Representation, correspondingMemberCount = profile.Members,
            indexedEntryCount = profile.Entries, indexEncodedBytes = indexLength, indexDecodedBytes = indexLength, indexPayloadSha256 = profile.IndexHash,
            objectStreamN = profile.First.HasValue ? (int?)profile.Members : null, objectStreamFirst = profile.First, objectEncodedBytes = profile.C, objectDecodedBytes = profile.D,
            objectPayloadSha256 = profile.PayloadHash, objectEncodedSha256 = encodedHash, declaredDistinctMemberDecodes = profile.First.HasValue ? 3 : 0,
            declaredDecodedLifetimeBytes = indexLength + 36 + 3 * (profile.D ?? 0), expectedTitle = "object stream", contentBytes = 36, contentSha256 = VectorCollector.ContentHash("simple"),
            scope = "Independent reviewed fixed literal/header/index proof and bounded BCL member inverse outside children; not general malformed conformance or observed private counters." });
    }
    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
}
