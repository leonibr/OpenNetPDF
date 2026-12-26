using System.Formats.Asn1;

namespace OpenNetPdf;

internal sealed record SignatureOcspSingle(CmsAlgorithm Digest, ReadOnlyMemory<byte> NameHash,
    ReadOnlyMemory<byte> KeyHash, ReadOnlyMemory<byte> Serial, PdfRevocationEvidenceSignedStatus Status,
    DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, DateTimeOffset Expiry,
    DateTimeOffset? RevocationTime, int? Reason, bool Unsupported);

internal sealed class SignatureOcsp
{
    internal bool Unavailable, Unsupported, ByKey;
    internal ReadOnlyMemory<byte> Tbs, Responder, Signature, Nonce;
    internal DateTimeOffset ProducedAt;
    internal CmsAlgorithm Algorithm = new("", false);
    internal readonly List<SignatureOcspSingle> Responses = new();
    internal readonly List<CmsCertificate> Certificates = new();

    internal static SignatureOcsp Parse(ReadOnlyMemory<byte> der, SignatureRevocationSession session, SignatureBudget budget)
    {
        SignatureDer.Preflight(der, budget, AsnEncodingRules.DER);
        budget.Reserve(384); var result = new SignatureOcsp();
        var input = SignatureDer.Reader(der, budget); var outer = input.ReadSequence(); input.ThrowIfNotEmpty();
        var status = outer.ReadEnumeratedBytes();
        if (status.Length != 1 || status.Span[0] is 4 or > 6) throw new CrlFault();
        result.Unavailable = status.Span[0] != 0;
        if (!outer.HasData)
        { if (!result.Unavailable) throw new CrlFault(); return result; }
        var explicitBytes = outer.ReadSequence(Context(0)); var responseBytes = explicitBytes.ReadSequence();
        explicitBytes.ThrowIfNotEmpty(); outer.ThrowIfNotEmpty();
        string type = SignatureDer.Oid(responseBytes, budget); var bytes = SignatureDer.Octets(responseBytes);
        responseBytes.ThrowIfNotEmpty(); SignatureDer.Preflight(bytes, budget, AsnEncodingRules.DER);
        var framed = SignatureDer.Reader(bytes, budget); framed.ReadEncodedValue(); framed.ThrowIfNotEmpty();
        if (type != "1.3.6.1.5.5.7.48.1.1") { result.Unsupported = true; return result; }
        var basicInput = SignatureDer.Reader(bytes, budget); var basic = basicInput.ReadSequence(); basicInput.ThrowIfNotEmpty();
        result.Tbs = basic.PeekEncodedValue(); var data = basic.ReadSequence();
        if (Tag(data, 0))
        {
            var version = data.ReadSequence(Context(0)); int value = SignatureDer.SmallInteger(version); version.ThrowIfNotEmpty();
            if (value == 0) throw new CrlFault(); // DER omits DEFAULT v1.
            result.Unsupported = true;
        }
        if (Tag(data, 1))
        {
            var name = data.ReadSequence(Context(1)); result.Responder = name.ReadEncodedValue(); name.ThrowIfNotEmpty();
            SignatureCms.CrlName(result.Responder, budget);
        }
        else
        {
            var key = data.ReadSequence(Context(2)); result.ByKey = true;
            result.Responder = SignatureDer.Octets(key); key.ThrowIfNotEmpty();
            if (result.Responder.Length != 20) throw new CrlFault();
        }
        result.ProducedAt = data.ReadGeneralizedTime().ToUniversalTime();
        var responses = data.ReadSequence(); if (!responses.HasData) throw new CrlFault();
        while (responses.HasData)
        {
            session.Response(); budget.Reserve(256);
            var single = responses.ReadSequence(); var id = single.ReadSequence();
            var algorithm = SignatureCms.Algorithm(id, budget);
            var nameHash = SignatureDer.Octets(id); var keyHash = SignatureDer.Octets(id);
            var serial = SignatureCrl.Serial(id.ReadIntegerBytes(), false); id.ThrowIfNotEmpty();
            bool unsupported = !algorithm.SelectedParameters || algorithm.Oid is not "1.3.14.3.2.26" and not "2.16.840.1.101.3.4.2.1";
            int length = algorithm.Oid == "1.3.14.3.2.26" ? 20 : 32;
            if (!unsupported && (nameHash.Length != length || keyHash.Length != length)) throw new CrlFault();
            PdfRevocationEvidenceSignedStatus signed; DateTimeOffset? revoked = null; int? reason = null;
            if (Tag(single, 0))
            { single.ReadNull(new Asn1Tag(TagClass.ContextSpecific, 0)); signed = PdfRevocationEvidenceSignedStatus.NoRevocationReported; }
            else if (Tag(single, 1))
            {
                var info = single.ReadSequence(Context(1)); revoked = info.ReadGeneralizedTime().ToUniversalTime();
                if (info.HasData)
                {
                    var explicitReason = info.ReadSequence(Context(0)); var encoded = explicitReason.ReadEnumeratedBytes();
                    if (encoded.Length != 1 || encoded.Span[0] is 7 or > 10) throw new CrlFault();
                    reason = encoded.Span[0]; explicitReason.ThrowIfNotEmpty();
                    if (reason == 8) unsupported = true;
                }
                info.ThrowIfNotEmpty(); signed = PdfRevocationEvidenceSignedStatus.Revoked;
            }
            else
            { single.ReadNull(new Asn1Tag(TagClass.ContextSpecific, 2)); signed = PdfRevocationEvidenceSignedStatus.Unknown; }
            var thisUpdate = single.ReadGeneralizedTime().ToUniversalTime(); DateTimeOffset? next = null;
            if (Tag(single, 0))
            { var explicitNext = single.ReadSequence(Context(0)); next = explicitNext.ReadGeneralizedTime().ToUniversalTime(); explicitNext.ThrowIfNotEmpty(); }
            if (next is { } until && until < thisUpdate) throw new CrlFault();
            if (single.HasData) unsupported |= Extensions(single.ReadSequence(Context(1)), session, budget);
            single.ThrowIfNotEmpty();
            DateTimeOffset expiry = thisUpdate.Add(session.Settings.OcspAge);
            if (next is { } bound && bound < expiry) expiry = bound;
            _ = expiry.Add(session.Settings.Skew); _ = thisUpdate.Subtract(session.Settings.Skew);
            if (result.ProducedAt < thisUpdate.Subtract(session.Settings.Skew)) throw new CrlFault();
            result.Unsupported |= unsupported;
            budget.Add(result.Responses, new(algorithm, nameHash, keyHash, serial, signed, thisUpdate, next,
                expiry, revoked, reason, unsupported));
        }
        if (data.HasData) result.Unsupported |= Extensions(data.ReadSequence(Context(1)), session, budget, value => result.Nonce = value);
        data.ThrowIfNotEmpty(); result.Algorithm = SignatureCms.Algorithm(basic, budget);
        if (!SignatureCrl.SelectedAlgorithm(result.Algorithm)) result.Unsupported = true;
        if (!basic.TryReadPrimitiveBitString(out int unused, out result.Signature) || unused != 0 || result.Signature.IsEmpty)
            throw new CrlFault();
        if (basic.HasData)
        {
            var explicitCertificates = basic.ReadSequence(Context(0)); var certificates = explicitCertificates.ReadSequence();
            explicitCertificates.ThrowIfNotEmpty(); if (!certificates.HasData) throw new CrlFault();
            while (certificates.HasData)
            {
                var encoded = certificates.ReadEncodedValue(); session.Certificate(encoded.Length);
                var certificate = SignatureCms.TrustCertificate(encoded, budget);
                // Decode responder-specific extensions even on unselected supplied branches.
                _ = SignatureCms.OcspMetadata(certificate, budget);
                bool duplicate = false;
                foreach (var prior in result.Certificates)
                    if (budget.Equal(prior.Der.Span, certificate.Der.Span)) { duplicate = true; break; }
                if (!duplicate) budget.Add(result.Certificates, certificate);
            }
        }
        basic.ThrowIfNotEmpty(); return result;
    }

    private static bool Extensions(AsnReader explicitExtensions, SignatureRevocationSession session, SignatureBudget budget,
        Action<ReadOnlyMemory<byte>>? readNonce = null)
    {
        var extensions = explicitExtensions.ReadSequence(); explicitExtensions.ThrowIfNotEmpty();
        if (!extensions.HasData) throw new CrlFault();
        budget.Reserve(128); var seen = new List<string>(); bool unsupported = false;
        while (extensions.HasData)
        {
            session.Extension(); budget.Reserve(160); var extension = extensions.ReadSequence();
            string oid = SignatureDer.Oid(extension, budget);
            foreach (var prior in seen) { budget.Work(oid.Length + 1L); if (oid == prior) throw new CrlFault(); }
            budget.Add(seen, oid); bool critical = false;
            if (extension.HasData && extension.PeekTag().HasSameClassAndValue(new Asn1Tag(UniversalTagNumber.Boolean)))
            { critical = extension.ReadBoolean(); if (!critical) throw new CrlFault(); }
            var value = SignatureDer.Octets(extension); extension.ThrowIfNotEmpty();
            SignatureDer.Preflight(value, budget, AsnEncodingRules.DER);
            var decoded = SignatureDer.Reader(value, budget);
            if (oid == "1.3.6.1.5.5.7.48.1.2")
            {
                var nonce = SignatureDer.Octets(decoded); if (nonce.IsEmpty) throw new CrlFault();
                if (readNonce is null) unsupported = true; else readNonce(nonce);
            }
            else decoded.ReadEncodedValue();
            decoded.ThrowIfNotEmpty();
            // Offline nonce bytes have no challenge-binding claim; provider evidence
            // is checked against its operation-owned expected nonce before authentication.
            // Unknown critical semantics are never silently ignored.
            unsupported |= critical;
        }
        return unsupported;
    }
    private static Asn1Tag Context(int value) => new(TagClass.ContextSpecific, value, true);
    private static bool Tag(AsnReader reader, int value) => reader.HasData
        && reader.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, value));
}

internal sealed record SignatureOcspCertificate(ReadOnlyMemory<byte> Key, DateTimeOffset NotBefore,
    DateTimeOffset NotAfter, bool DelegatedUsage, bool NoCheck);

internal static partial class SignatureCms
{
    internal static SignatureOcspCertificate OcspMetadata(CmsCertificate certificate, SignatureBudget budget)
    {
        budget.Reserve(256); budget.Work(certificate.Der.Length);
        var input = SignatureDer.Reader(certificate.Der, budget); var outer = input.ReadSequence(); var tbs = outer.ReadSequence();
        if (Tag(tbs, TagClass.ContextSpecific, 0)) tbs.ReadEncodedValue();
        tbs.ReadIntegerBytes(); tbs.ReadEncodedValue(); tbs.ReadEncodedValue();
        var validity = tbs.ReadSequence(); var notBefore = OcspCertificateTime(validity); var notAfter = OcspCertificateTime(validity);
        tbs.ReadEncodedValue(); var spki = tbs.ReadSequence(); spki.ReadEncodedValue();
        if (!spki.TryReadPrimitiveBitString(out int unused, out var key) || unused != 0) throw new CrlFault();
        for (int id = 1; id <= 2; id++) if (Tag(tbs, TagClass.ContextSpecific, id)) tbs.ReadEncodedValue();
        bool signing = true, eku = false, noCheck = false, invalidNoCheck = false;
        if (tbs.HasData)
        {
            var explicitExtensions = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 3, true));
            var extensions = explicitExtensions.ReadSequence();
            while (extensions.HasData)
            {
                budget.Work(1); var extension = extensions.ReadSequence(); string oid = SignatureDer.Oid(extension, budget);
                bool critical = Tag(extension, TagClass.Universal, 1) && extension.ReadBoolean();
                var encoded = SignatureDer.Octets(extension); var value = SignatureDer.Reader(encoded, budget);
                if (oid == "2.5.29.15")
                {
                    if (!value.TryReadPrimitiveBitString(out _, out var bits)) throw new CrlFault();
                    signing = !bits.IsEmpty && (bits.Span[0] & 128) != 0;
                }
                else if (oid == "2.5.29.37")
                {
                    var purposes = value.ReadSequence(); if (!purposes.HasData) throw new CrlFault();
                    while (purposes.HasData) { budget.Work(1); if (SignatureDer.Oid(purposes, budget) == "1.3.6.1.5.5.7.3.9") eku = true; }
                }
                else if (oid == "1.3.6.1.5.5.7.48.1.5")
                { value.ReadNull(); noCheck = !critical; invalidNoCheck = critical; }
                else value.ReadEncodedValue();
                value.ThrowIfNotEmpty();
            }
        }
        return new(key, notBefore, notAfter, signing && eku && !invalidNoCheck, noCheck);
    }
    private static DateTimeOffset OcspCertificateTime(AsnReader reader) => Tag(reader, TagClass.Universal, 23)
        ? reader.ReadUtcTime().ToUniversalTime() : reader.ReadGeneralizedTime().ToUniversalTime();
}
