using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OpenNetPdf;

internal static class FlatePreflight
{
    internal static void Write(string workload, string directory, List<MultipageExperiment.FileIdentity> files, CancellationToken token)
    {
        var readerOnly = FlateEvidence.ReaderOnly(workload);
        byte[] pdf;
        if (readerOnly) pdf = FlateReaderCollector.Load(workload);
        else
        {
            var profile = workload.EndsWith("dense", StringComparison.Ordinal) ? "dense" : "simple";
            using var output = new MemoryStream(262144);
            using var builder = PdfDocumentBuilder.Create();
            builder.SetDocumentInfo(MultipageCollector.FixedInfo(), token);
            VectorCollector.Draw(builder.AddPage(new PdfPageSize(100, 100)), profile, token);
            var compression = workload.StartsWith("flate-", StringComparison.Ordinal) ? PdfContentCompression.Flate : PdfContentCompression.None;
            builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 262144, LeaveOpen = true, ContentCompression = compression }, token);
            if (compression == PdfContentCompression.None) VectorCollector.ValidatePayload(output, profile);
            else FlatePayload.EncodedLength(output, profile);
            pdf = output.GetBuffer().AsSpan(0, checked((int)output.Length)).ToArray();
        }
        string expectedHash;
        int expectedBytes;
        if (!readerOnly)
        {
            var profile = workload.EndsWith("dense", StringComparison.Ordinal) ? "dense" : "simple";
            expectedHash = VectorCollector.ContentHash(profile); expectedBytes = VectorCollector.ContentBytes(profile);
        }
        else (expectedBytes, expectedHash) = workload switch
        {
            "tiff-dense" => (59997, "37008DC0DA975057AE3D076CCECFEAB3326B202CC2D4BFF156C1624B5E910E10"),
            "png-mixed-dense" => (79996, "1EBE7BF5B378C53941FBFD425AD48493423ECD5E10B92DFF66002931C56E47D9"),
            "incompressible-read" => (60038, "AA3C84831E3970EA4504B486BF17B2A708916B4C7740BFE1D5090AD376C50B49"),
            _ => (60038, "25F2DC55770D3A7D293819AD715FB17AC3FF93E71C1120E541E0281B73B7A90F")
        };
        var compressed = readerOnly || workload.StartsWith("flate-", StringComparison.Ordinal);
        string? decodedHash = null;
        int? memberBytes = null;
        if (compressed)
        {
            var member = FlatePayload.Member(pdf).ToArray(); memberBytes = member.Length;
            using var encoded = new MemoryStream(member, writable: false);
            using var codec = new ZLibStream(encoded, CompressionMode.Decompress, leaveOpen: true);
            var decoded = new byte[expectedBytes];
            for (var offset = 0; offset < decoded.Length;)
            {
                token.ThrowIfCancellationRequested();
                var count = codec.Read(decoded.AsSpan(offset, Math.Min(1024, decoded.Length - offset)));
                if (count == 0) throw new InvalidDataException();
                offset += count;
            }
            Span<byte> quarantined = stackalloc byte[1];
            if (codec.Read(quarantined) != 0 || encoded.Position != encoded.Length) throw new InvalidDataException();
            decodedHash = Convert.ToHexString(SHA256.HashData(decoded));
            MultipageEvidence.Require(decodedHash == expectedHash);
        }
        using (var source = new MemoryStream(pdf, writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 262144, LeaveOpen = true }, token))
            MultipageEvidence.Require(document.PageCount == 1 && document.GetPageInfo(0, token).MediaBox == new PdfPageBox(0, 0, 100, 100));
        MultipageExperiment.WriteNew(directory, "preflight.pdf", pdf);
        files.Add(MultipageExperiment.Identity(directory, "preflight.pdf"));
        MultipageExperiment.WriteNew(directory, "preflight-validation.json", JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 2, workload,
            expectedBytes, expectedHash, decodedHash, memberBytes,
            scope = "Outside measured children: bounded public zlib terminal/checksum and literal decoded hash validation. For predictors the decoded hash is P; independent archived author recipe/provenance and review establish R. Public Core geometry validates admitted document; it does not expose decoded-content counters. Trusted authored members, not a general zlib conformance certificate." }));
        files.Add(MultipageExperiment.Identity(directory, "preflight-validation.json"));
        var root = FlateSources.Repository();
        foreach (var name in new[] { "author-flate-measurement-fixtures.py", "measurement-tiff-dense.pdf", "measurement-tiff-dense-provenance.json", "measurement-png-mixed-dense.pdf", "measurement-png-mixed-dense-provenance.json", "measurement-incompressible-read.pdf", "measurement-incompressible-read-provenance.json", "measurement-expansion-read.pdf", "measurement-expansion-read-provenance.json" })
        {
            var path = Path.Combine(root, "tests", "fixtures", "I06", name);
            MultipageExperiment.RejectReparse(Path.GetDirectoryName(path)!);
            MultipageEvidence.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && new FileInfo(path).Length <= 262144);
            var archive = "sources/tests/fixtures/I06/" + name;
            MultipageExperiment.WriteNew(directory, archive, File.ReadAllBytes(path));
            files.Add(MultipageExperiment.Identity(directory, archive));
        }
    }
}
