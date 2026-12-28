namespace OpenNetPdf;

internal sealed partial class SignatureDocumentTimestampSession
{
    private SignatureTrustSettings? capturedTrust;
    private long policyCertificateBytes;
    private readonly List<byte[]> policyBuffers = new();

    internal void CapturePolicy()
    {
        if (settings.Trust is not { } policy) return;
        policy.Revocation?.RequireMode(context.Asynchronous);
        var anchors = CopyCertificates(policy.Anchors, policy.MaxAnchors, "MaxTrustAnchors", policy.CertificateBytes);
        var intermediates = CopyCertificates(policy.Intermediates, policy.MaxIntermediates,
            "MaxIntermediateCertificates", policy.CertificateBytes);
        SignatureRevocationSettings? revocation = policy.Revocation;
        if (revocation is { } r)
        {
            int count = r.Evidence.Count;
            if (count > r.Artifacts) throw budget.Limit("MaxRevocationArtifacts");
            budget.Reserve(64L + 8L * count); var evidence = new PdfSignatureRevocationEvidence[count];
            long bytes = 0;
            for (int i = 0; i < count; i++)
            {
                budget.Work(1); var item = r.Evidence[i];
                if (item is null || item.Kind is not PdfSignatureRevocationEvidenceKind.Crl and not PdfSignatureRevocationEvidenceKind.Ocsp)
                    throw new ArgumentException("Explicit supported revocation artifacts are required.", "options");
                int maximum = item.Kind == PdfSignatureRevocationEvidenceKind.Crl ? r.CrlBytes : r.OcspBytes;
                if (item.Der.Length > maximum) throw budget.Limit(item.Kind == PdfSignatureRevocationEvidenceKind.Crl ? "MaxCrlBytes" : "MaxOcspBytes");
                if (item.Der.Length > r.Bytes - bytes) throw budget.Limit("MaxAggregateRevocationBytes");
                bytes += item.Der.Length; budget.Reserve(96); evidence[i] = new(item.Kind, Copy(item.Der));
            }
            if (r.Evidence.Count != count) throw new ArgumentException("Evidence collection changed during capture.", "options");
            revocation = r with { Evidence = evidence };
        }
        capturedTrust = policy with { Anchors = anchors, Intermediates = intermediates, Revocation = revocation };
    }

    private ReadOnlyMemory<byte>[] CopyCertificates(IReadOnlyList<ReadOnlyMemory<byte>> source,
        int maximum, string limit, int byteLimit)
    {
        int count = source.Count; if (count > maximum) throw budget.Limit(limit);
        budget.Reserve(64L + 16L * count); var result = new ReadOnlyMemory<byte>[count];
        for (int i = 0; i < count; i++)
        {
            budget.Work(1); var item = source[i];
            if (item.IsEmpty) throw new ArgumentException("Explicit DER certificates are required.", "options");
            if (item.Length > Math.Min(byteLimit, budget.Limits.CertificateBytes)) throw budget.Limit("MaxCertificateBytes");
            if (item.Length > Math.Min(settings.Trust!.TotalBytes, budget.Limits.TotalCertificates) - policyCertificateBytes)
                throw budget.Limit("MaxAggregateCertificateBytes");
            policyCertificateBytes += item.Length; result[i] = Copy(item);
        }
        if (source.Count != count) throw new ArgumentException("Certificate collection changed during capture.", "options");
        return result;
    }

    private byte[] Copy(ReadOnlyMemory<byte> input)
    {
        var copy = budget.Bytes(input.Length);
        try { budget.Add(policyBuffers, copy); } catch { budget.Clear(copy); throw; }
        for (int offset = 0; offset < copy.Length;)
        {
            int count = Math.Min(1024, copy.Length - offset); budget.Work(count);
            input.Span.Slice(offset, count).CopyTo(copy.AsSpan(offset, count)); offset += count;
        }
        return copy;
    }
}
