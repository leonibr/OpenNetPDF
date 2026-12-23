using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PdfLibrary;

internal static class RevisionPreflight
{
    internal static void Write(string profile, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var prepared = RevisionCollector.Load(profile); var validation = Validate(prepared, token);
        using (var source = new MemoryStream(prepared.Bytes, writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144 }, token))
            MultipageEvidence.Require(document.PageCount == 1 && document.GetPageInfo(0, token).MediaBox == new PdfPageBox(0, 0, 120, 140) &&
                document.GetDocumentInfo(token) == new PdfDocumentInfo { Title = "Latest revision" });
        MultipageExperiment.WriteNew(directory, "preflight.pdf", prepared.Bytes); files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(validation)); files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        var profiles = new[] { "ordinary-small", "revision-small", "hybrid-small", "ordinary-deep", "revision-deep", "hybrid-deep" };
        var paths = new[] { "author-revision-measurements.py", "revision-measurement-profiles.json" }
            .Concat(profiles.SelectMany(name => new[] { $"revision-measurement-{name}.pdf", $"revision-measurement-{name}.provenance.json" }))
            .Select(name => "tests/fixtures/I10/" + name).Concat(new[] {
                "docs/implementation/evidence/I10-revision-measurement-fixture-review.md", "docs/implementation/evidence/I10-01-review.md",
                "docs/implementation/evidence/I10-02-review.md", "docs/implementation/evidence/I10-03-review.md",
                "docs/implementation/evidence/I10-04-source-handoff.md", "docs/implementation/evidence/I10-04-handoff-status-review.md",
                "docs/architecture/decisions/I10-bounded-record-projection.md" });
        foreach (var relative in paths)
        {
            var path = Path.Combine(FlateSources.Repository(), relative); MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length is > 0 and <= 4194304);
            MultipageExperiment.WriteNew(directory, "sources/" + relative, File.ReadAllBytes(path)); files.Add(MultipageExperiment.Identity(directory, "sources/" + relative));
        }
        AsciiPreflight.ArchiveHarness(directory, files);
    }

    internal static JsonElement Validate(RevisionCollector.PreparedInput prepared, CancellationToken token)
    {
        var pdf = prepared.Bytes; var metadata = prepared.Metadata;
        MultipageEvidence.Require(pdf.Length == metadata.GetProperty("bytes").GetInt32() && Hash(pdf) == metadata.GetProperty("sha256").GetString());
        var examined = 0; var primary = 0; var supplemental = 0; var decoded = 0;
        foreach (var section in metadata.GetProperty("sectionsOldestFirst").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var origin = section.GetProperty("origin").GetInt32(); examined += section.GetProperty("rows").GetInt32();
            if (section.GetProperty("kind").GetString() == "primary-classic")
            {
                primary++;
                MultipageEvidence.Require(pdf.AsSpan(origin).StartsWith("xref\n"u8));
                var tail = section.GetProperty("startxrefPosition").GetInt32(); var eof = section.GetProperty("eofPosition").GetInt32();
                MultipageEvidence.Require(pdf.AsSpan(tail).StartsWith(Encoding.ASCII.GetBytes($"startxref\n{origin}\n%%EOF\n")) &&
                    pdf.AsSpan(eof).StartsWith("%%EOF\n"u8));
                var rowLines = Encoding.ASCII.GetString(pdf.AsSpan(origin, tail-origin)).Split('\n')
                    .Where(line => line.EndsWith(" n\r", StringComparison.Ordinal) || line.EndsWith(" f\r", StringComparison.Ordinal))
                    .Select(line => line + "\n");
                var rowBytes = Encoding.ASCII.GetBytes(string.Concat(rowLines));
                MultipageEvidence.Require(rowBytes.Length == section.GetProperty("rowBytes").GetInt32() && Hash(rowBytes) == section.GetProperty("rowSha256").GetString());
            }
            else
            {
                supplemental++;
                var begin = section.GetProperty("encodedBegin").GetInt32(); var length = section.GetProperty("encodedBytes").GetInt32();
                MultipageEvidence.Require(pdf.AsSpan(origin).StartsWith("7 0 obj\n<< /Type /XRef"u8) && length == 21 &&
                    Hash(pdf.AsSpan(begin,length)) == section.GetProperty("encodedSha256").GetString() &&
                    Convert.ToHexString(pdf.AsSpan(begin,length)) == section.GetProperty("payloadHex").GetString() &&
                    pdf.AsSpan(begin+length).StartsWith("\nendstream\nendobj\n"u8));
                decoded += length;
            }
        }
        foreach (var member in metadata.GetProperty("objectStreams").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var origin = member.GetProperty("container").GetInt32(); var begin = member.GetProperty("encodedBegin").GetInt32();
            MultipageEvidence.Require(pdf.AsSpan(origin).StartsWith("6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 83 >>\nstream\n"u8) &&
                Hash(pdf.AsSpan(begin,83)) == member.GetProperty("payloadSha256").GetString() && pdf.AsSpan(begin+83).StartsWith("\nendstream\nendobj\n"u8));
        }
        var effective = metadata.GetProperty("effectiveMap").EnumerateObject().Count();
        var lifetime = decoded + (supplemental > 0 ? 83 : 0);
        MultipageEvidence.Require(primary == metadata.GetProperty("primarySections").GetInt32() && supplemental == metadata.GetProperty("supplementalSections").GetInt32() &&
            examined == metadata.GetProperty("examinedEntries").GetInt32() && effective == metadata.GetProperty("effectiveEntries").GetInt32() &&
            lifetime == metadata.GetProperty("declaredDecodedLifetime").GetInt32());
        return JsonSerializer.SerializeToElement(new { schemaVersion = 6, workload = metadata.GetProperty("profile").GetString(), profile = metadata.GetProperty("profile").GetString(),
            declaredPrimarySectionCount = primary, declaredSupplementalSectionCount = supplemental,
            declaredExaminedEntryCount = examined, declaredEffectiveEntryCount = effective,
            declaredDecodedLifetimeBytes = lifetime, fixtureContentBytes = 0, expectedTitle = "Latest revision",
            scope = "Independently reviewed fixed PDF/manifest/header/row/envelope hashes outside children; source declarations, not private counters." });
    }
    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
}
