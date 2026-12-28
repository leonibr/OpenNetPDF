using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Text;

namespace OpenNetPdf;

internal sealed record SignatureTimestampBinding(ReadOnlyMemory<byte> Signature,
    ReadOnlyMemory<byte> Nonce, string? Policy);

internal static class SignatureTimestamp
{
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";
    private static readonly Asn1Tag Integer0 = new(TagClass.ContextSpecific, 0);
    private static readonly Asn1Tag Integer1 = new(TagClass.ContextSpecific, 1);

    internal static PdfSignatureTimestampReport Inspect(CmsSigner parent, SignatureBudget budget,
        SignatureTimestampBinding? binding = null)
    {
        if (parent.TimestampTokens == 0) return PdfSignatureTimestampReport.Missing;
        for (int i = 0; i < parent.TimestampTokens; i++) budget.TimestampToken();
        if (parent.TimestampTokens != 1) { budget.Reserve(256); return new(PdfTimestampIntegrityStatus.UnsupportedProfile); }
        return Verify(parent.TimestampToken, parent.Signature, budget, binding);
    }

    internal static PdfSignatureTimestampReport Verify(ReadOnlyMemory<byte> token, ReadOnlyMemory<byte> signature,
        SignatureBudget budget, SignatureTimestampBinding? binding, ReadOnlyMemory<byte>? completedImprint = null,
        Action<CmsCertificate, List<CmsCertificate>, CmsSigner>? verifiedMaterial = null, int? maxClaimTimeBytes = null)
    {
        try
        {
            var cms = SignatureCms.Parse(token, budget, timestamp: true);
            if (cms.Signers.Count != 1) throw CmsFault.Unsupported();
            var signer = cms.Signers[0];
            if (signer.Attributes.IsEmpty || signer.TimestampTokens != 0) throw CmsFault.Unsupported();
            if (signer.Failure is { } failure) throw new CmsFault(failure);
            var facts = ReadInfo(cms.Content, budget, maxClaimTimeBytes);
            var digest = Hash(cms.Content.Span, SignatureCms.Digest(signer.Digest), budget);
            PdfCmsIntegrityStatus integrity; PdfSignerCertificateInfo? certificateInfo; CmsCertificate? certificate;
            try
            {
                integrity = SignatureIntegrityConsumer.VerifySigner(signer, cms.Certificates, digest,
                    budget, out certificateInfo, out certificate);
            }
            finally { budget.Clear(digest); }
            if (integrity != PdfCmsIntegrityStatus.Verified)
                return Result(integrity == PdfCmsIntegrityStatus.SignatureMismatch || integrity == PdfCmsIntegrityStatus.ContentDigestMismatch
                    ? PdfTimestampIntegrityStatus.SignatureMismatch : integrity == PdfCmsIntegrityStatus.CryptoProviderUnavailable
                    ? PdfTimestampIntegrityStatus.CryptoProviderUnavailable : integrity is PdfCmsIntegrityStatus.UnsupportedProfile
                        or PdfCmsIntegrityStatus.SignerCertificateUnavailable or PdfCmsIntegrityStatus.AmbiguousSignerCertificate
                    ? PdfTimestampIntegrityStatus.UnsupportedProfile : PdfTimestampIntegrityStatus.Malformed,
                    integrity: integrity);
            CheckCertificate(certificate!, signer, budget);
            bool imprint;
            if (completedImprint is { } completed) imprint = budget.Equal(facts.Imprint.Span, completed.Span);
            else
            {
                var rawDigest = Hash(signature.Span, HashAlgorithmName.SHA256, budget);
                try { imprint = budget.Equal(facts.Imprint.Span, rawDigest); }
                finally { budget.Clear(rawDigest); }
            }
            budget.Work(facts.Nonce.Length + (long)(binding?.Nonce.Length ?? 0));
            bool matches = imprint && (binding is null || (budget.Equal(Unsigned(facts.Nonce).Span,
                Unsigned(binding.Nonce).Span) && !facts.Nonce.IsEmpty && facts.Nonce.Span[0] < 128
                    && (binding.Policy is null || facts.Policy == binding.Policy)));
            if (!facts.Tsa.IsEmpty) CheckTsa(facts.Tsa, certificate!, budget);
            if (matches) verifiedMaterial?.Invoke(certificate!, cms.Certificates, signer);
            budget.Reserve(512L + 2L * (facts.Serial.Length * 2L + facts.Time.Length));
            budget.Work(facts.Serial.Length + facts.Time.Length);
            return new(matches ? PdfTimestampIntegrityStatus.Verified : PdfTimestampIntegrityStatus.BindingMismatch,
                binding is null ? PdfTimestampRequestBinding.NotEvaluated : matches ? PdfTimestampRequestBinding.Matches
                    : PdfTimestampRequestBinding.Mismatch, imprint, facts.Policy, Convert.ToHexString(facts.Serial.Span),
                facts.Time, facts.Accuracy, facts.Ordering, !facts.Nonce.IsEmpty, certificateInfo, integrity);
        }
        catch (TimestampBindingFault) { return Result(PdfTimestampIntegrityStatus.BindingMismatch); }
        catch (CmsFault fault)
        { return Result(fault.Status == PdfCmsIntegrityStatus.UnsupportedProfile ? PdfTimestampIntegrityStatus.UnsupportedProfile : PdfTimestampIntegrityStatus.Malformed); }
        catch (AsnContentException) { return Result(PdfTimestampIntegrityStatus.Malformed); }
        catch (Exception error) when (error is CryptographicException or NotSupportedException)
        { return Result(PdfTimestampIntegrityStatus.CryptoProviderUnavailable); }

        PdfSignatureTimestampReport Result(PdfTimestampIntegrityStatus status, PdfCmsIntegrityStatus? integrity = null)
        { budget.Reserve(256); return new(status, tokenIntegrity: integrity); }
    }

    private sealed class TimestampBindingFault : Exception { }

    internal static byte[] Hash(ReadOnlySpan<byte> bytes, HashAlgorithmName algorithm, SignatureBudget budget)
    {
        int size = SignatureCms.DigestBytes(algorithm);
        if (size == 0) throw CmsFault.Unsupported();
        var output = budget.Bytes(size); IncrementalHash? hash = null; Exception? primary = null;
        bool reserved = false;
        try
        {
            budget.Reserve(131072); reserved = true;
            budget.Work(4096); hash = IncrementalHash.CreateHash(algorithm);
            for (int offset = 0; offset < bytes.Length;)
            {
                int length = Math.Min(1024, bytes.Length - offset); budget.HashBytes(length);
                hash.AppendData(bytes.Slice(offset, length)); offset += length;
            }
            budget.Work(4096);
            if (!hash.TryGetHashAndReset(output, out int written) || written != output.Length) throw new CryptographicException();
            budget.Check(); return output;
        }
        catch (Exception error) { primary = error; budget.Clear(output); throw; }
        finally
        {
            try { hash?.Dispose(); }
            catch { if (primary is null) { budget.Clear(output); throw; } }
            finally { if (reserved) budget.Release(131072); }
        }
    }

    private sealed record Info(string Policy, ReadOnlyMemory<byte> Imprint, ReadOnlyMemory<byte> Serial,
        string Time, PdfTimestampAccuracy? Accuracy, bool Ordering, ReadOnlyMemory<byte> Nonce, ReadOnlyMemory<byte> Tsa);

    private static Info ReadInfo(ReadOnlyMemory<byte> encoded, SignatureBudget b, int? maxClaimTimeBytes)
    {
        var input = SignatureDer.Reader(encoded, b); var r = input.ReadSequence(); input.ThrowIfNotEmpty();
        if (SignatureDer.SmallInteger(r) != 1) throw CmsFault.Unsupported();
        string policy = SignatureDer.Oid(r, b); var imprint = r.ReadSequence();
        var algorithm = SignatureCms.Algorithm(imprint, b);
        if (algorithm.Oid != Sha256 || !algorithm.SelectedParameters) throw CmsFault.Unsupported();
        var digest = SignatureDer.Octets(imprint); imprint.ThrowIfNotEmpty();
        if (digest.Length != 32) throw CmsFault.Invalid();
        var serial = r.ReadIntegerBytes(); b.Work(serial.Length);
        var timeBytes = r.PeekContentBytes();
        if (maxClaimTimeBytes is { } maximum && timeBytes.Length > maximum) throw b.Limit("MaxClaimTimeBytes");
        r.ReadGeneralizedTime();
        b.Reserve(64L + 2L * timeBytes.Length); b.Work(timeBytes.Length);
        string time = Encoding.ASCII.GetString(timeBytes.Span);
        PdfTimestampAccuracy? accuracy = null;
        if (SignatureCms.Tag(r, TagClass.Universal, 16))
        {
            var a = r.ReadSequence(); long? seconds = null; int? millis = null, micros = null;
            if (SignatureCms.Tag(a, TagClass.Universal, 2))
            {
                if (!a.TryReadInt64(out long value)) throw CmsFault.Unsupported();
                if (value < 0) throw CmsFault.Invalid(); seconds = value;
            }
            if (SignatureCms.Tag(a, TagClass.ContextSpecific, 0))
            { if (!a.TryReadInt32(out int value, Integer0) || value is < 1 or > 999) throw CmsFault.Invalid(); millis = value; }
            if (SignatureCms.Tag(a, TagClass.ContextSpecific, 1))
            { if (!a.TryReadInt32(out int value, Integer1) || value is < 1 or > 999) throw CmsFault.Invalid(); micros = value; }
            a.ThrowIfNotEmpty(); b.Reserve(128); accuracy = new(seconds, millis, micros);
        }
        bool ordering = false;
        if (SignatureCms.Tag(r, TagClass.Universal, 1))
        { ordering = r.ReadBoolean(); if (!ordering) throw CmsFault.Invalid(); }
        ReadOnlyMemory<byte> nonce = default, tsa = default;
        if (SignatureCms.Tag(r, TagClass.Universal, 2))
            nonce = r.ReadIntegerBytes();
        if (SignatureCms.Tag(r, TagClass.ContextSpecific, 0))
        { var name = r.ReadSequence(SignatureCms.Context0); tsa = name.ReadEncodedValue(); name.ThrowIfNotEmpty(); GeneralName(tsa, b); }
        if (SignatureCms.Tag(r, TagClass.ContextSpecific, 1))
        {
            var extensions = r.ReadSequence(SignatureCms.Context1); b.Reserve(128); var seen = new List<string>();
            if (!extensions.HasData) throw CmsFault.Invalid();
            while (extensions.HasData)
            {
                var e = extensions.ReadSequence(); string oid = SignatureDer.Oid(e, b);
                foreach (string prior in seen) { b.Work(oid.Length + 1L); if (oid == prior) throw CmsFault.Invalid(); }
                b.Add(seen, oid); bool critical = false;
                if (SignatureCms.Tag(e, TagClass.Universal, 1)) { critical = e.ReadBoolean(); if (!critical) throw CmsFault.Invalid(); }
                var value = SignatureDer.Octets(e); e.ThrowIfNotEmpty();
                SignatureDer.Preflight(value, b, AsnEncodingRules.DER);
                if (critical) throw CmsFault.Unsupported();
            }
        }
        r.ThrowIfNotEmpty(); b.Reserve(256); return new(policy, digest, serial, time, accuracy, ordering, nonce, tsa);
    }

    private static void CheckCertificate(CmsCertificate certificate, CmsSigner signer, SignatureBudget b)
    {
        if (signer.SigningCertificateV2Count != 1) throw CmsFault.Invalid();
        var input = SignatureDer.Reader(signer.SigningCertificateV2, b); var signing = input.ReadSequence(); input.ThrowIfNotEmpty();
        var certs = signing.ReadSequence(); if (!certs.HasData) throw CmsFault.Invalid();
        bool first = true;
        while (certs.HasData)
        {
            b.Work(1); var id = certs.ReadSequence();
            if (SignatureCms.Tag(id, TagClass.Universal, 16))
            {
                var peek = id.PeekEncodedValue(); var ar = SignatureDer.Reader(peek, b).ReadSequence();
                string oid = SignatureDer.Oid(ar, b); bool absent = !ar.HasData;
                var alg = SignatureCms.Algorithm(id, b);
                if (oid == Sha256 && absent) throw CmsFault.Invalid(); // Exact DEFAULT must be omitted.
                if (alg.Oid != Sha256 || !alg.SelectedParameters) throw CmsFault.Unsupported();
            }
            var certHash = SignatureDer.Octets(id);
            if (certHash.Length != 32) throw CmsFault.Invalid();
            if (first)
            {
                var actual = Hash(certificate.Der.Span, HashAlgorithmName.SHA256, b);
                try { if (!b.Equal(actual, certHash.Span)) throw new TimestampBindingFault(); }
                finally { b.Clear(actual); }
            }
            if (id.HasData)
            {
                var issuerSerial = id.ReadSequence(); var names = issuerSerial.ReadSequence(); bool matched = false;
                if (!names.HasData) throw CmsFault.Invalid();
                while (names.HasData)
                {
                    var name = names.ReadEncodedValue(); b.Work(1); GeneralName(name, b);
                    if (name.Span[0] == 0xA4)
                    {
                        var nr = SignatureDer.Reader(name, b).ReadSequence(new(TagClass.ContextSpecific, 4, true));
                        var value = nr.ReadEncodedValue(); nr.ThrowIfNotEmpty();
                        if (b.Equal(value.Span, certificate.Issuer.Span)) matched = true;
                    }
                }
                var serial = issuerSerial.ReadIntegerBytes(); issuerSerial.ThrowIfNotEmpty();
                if (first && (!matched || !b.Equal(serial.Span, certificate.Serial.Span))) throw new TimestampBindingFault();
            }
            id.ThrowIfNotEmpty(); first = false;
        }
        if (signing.HasData)
        {
            var policies = signing.ReadSequence();
            while (policies.HasData)
            {
                var policy = policies.ReadSequence(); SignatureDer.Oid(policy, b);
                if (policy.HasData)
                {
                    var qualifiers = policy.ReadSequence(); if (!qualifiers.HasData) throw CmsFault.Invalid();
                    while (qualifiers.HasData)
                    { var q = qualifiers.ReadSequence(); SignatureDer.Oid(q, b); q.ReadEncodedValue(); q.ThrowIfNotEmpty(); }
                }
                policy.ThrowIfNotEmpty();
            }
        }
        signing.ThrowIfNotEmpty();
        bool eku = false;
        if (!certificate.Extensions.IsEmpty)
        {
            var extensions = SignatureDer.Reader(certificate.Extensions, b).ReadSequence();
            while (extensions.HasData)
            {
                var e = extensions.ReadSequence(); string oid = SignatureDer.Oid(e, b);
                bool critical = SignatureCms.Tag(e, TagClass.Universal, 1) && e.ReadBoolean();
                var value = SignatureDer.Octets(e); e.ThrowIfNotEmpty();
                if (oid == "2.5.29.37")
                {
                    var purpose = SignatureDer.Reader(value, b).ReadSequence();
                    if (!critical || SignatureDer.Oid(purpose, b) != "1.3.6.1.5.5.7.3.8" || purpose.HasData) throw CmsFault.Unsupported();
                    eku = true;
                }
                else if (oid == "2.5.29.15")
                {
                    var ku = SignatureDer.Reader(value, b);
                    if (!ku.TryReadPrimitiveBitString(out _, out var bits) || bits.IsEmpty
                        || (bits.Span[0] & 0xC0) == 0) throw CmsFault.Unsupported();
                    ku.ThrowIfNotEmpty();
                }
                else if (oid == "2.5.29.19")
                {
                    var bcInput = SignatureDer.Reader(value, b); var bc = bcInput.ReadSequence(); bcInput.ThrowIfNotEmpty();
                    if (SignatureCms.Tag(bc, TagClass.Universal, 1))
                    { if (!bc.ReadBoolean()) throw CmsFault.Invalid(); throw CmsFault.Unsupported(); }
                    if (bc.HasData) throw CmsFault.Unsupported();
                }
                else if (oid == "2.5.29.17")
                {
                    var sanInput = SignatureDer.Reader(value, b); var names = sanInput.ReadSequence(); sanInput.ThrowIfNotEmpty();
                    if (!names.HasData) throw CmsFault.Invalid();
                    while (names.HasData) GeneralName(names.ReadEncodedValue(), b);
                }
                else if (critical) throw CmsFault.Unsupported();
            }
        }
        if (!eku) throw CmsFault.Unsupported();
    }

    private static void CheckTsa(ReadOnlyMemory<byte> name, CmsCertificate certificate, SignatureBudget b)
    {
        if (name.Span[0] == 0xA4)
        {
            var reader = SignatureDer.Reader(name, b).ReadSequence(new(TagClass.ContextSpecific, 4, true));
            var value = reader.ReadEncodedValue(); reader.ThrowIfNotEmpty();
            if (b.Equal(value.Span, certificate.Subject.Span)) return;
        }
        if (!certificate.Extensions.IsEmpty)
        {
            var extensions = SignatureDer.Reader(certificate.Extensions, b).ReadSequence();
            while (extensions.HasData)
            {
                var e = extensions.ReadSequence(); string oid = SignatureDer.Oid(e, b);
                if (SignatureCms.Tag(e, TagClass.Universal, 1)) e.ReadBoolean();
                var value = SignatureDer.Octets(e); e.ThrowIfNotEmpty();
                if (oid != "2.5.29.17") continue;
                var names = SignatureDer.Reader(value, b).ReadSequence();
                while (names.HasData)
                {
                    var candidate = names.ReadEncodedValue(); GeneralName(candidate, b);
                    if (b.Equal(name.Span, candidate.Span)) return;
                }
            }
        }
        throw new TimestampBindingFault();
    }
    private static void GeneralName(ReadOnlyMemory<byte> encoded, SignatureBudget b)
    {
        var r = SignatureDer.Reader(encoded, b); var tag = r.PeekTag();
        if (tag.TagClass != TagClass.ContextSpecific || tag.TagValue is < 0 or > 8) throw CmsFault.Invalid();
        bool constructed = tag.TagValue is 0 or 3 or 4 or 5;
        if (tag.IsConstructed != constructed) throw CmsFault.Invalid();
        if (tag.TagValue == 4)
        {
            var name = r.ReadSequence(tag); SignatureCms.ValidateName(name.ReadEncodedValue(), b); name.ThrowIfNotEmpty();
        }
        else if (tag.TagValue is 1 or 2 or 6)
        {
            foreach (byte value in r.PeekContentBytes().Span) { b.Work(1); if (value > 127) throw CmsFault.Invalid(); }
            r.ReadEncodedValue();
        }
        else if (tag.TagValue == 7)
        {
            if (r.PeekContentBytes().Length is not 4 and not 16) throw CmsFault.Invalid();
            r.ReadEncodedValue();
        }
        else if (tag.TagValue == 8) r.ReadObjectIdentifier(tag);
        else throw CmsFault.Unsupported(); // The other structured GeneralName alternatives need their own schema.
        r.ThrowIfNotEmpty();
    }
    private static ReadOnlyMemory<byte> Unsigned(ReadOnlyMemory<byte> bytes)
    {
        while (!bytes.IsEmpty && bytes.Span[0] == 0) bytes = bytes[1..];
        return bytes;
    }
}
