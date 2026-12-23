using System.Formats.Asn1;
using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed record CmsAlgorithm(string Oid, bool SelectedParameters);
internal sealed class CmsSigner
{
    internal int Index, Version, UnsignedAttributes, TotalAttributes;
    internal ReadOnlyMemory<byte> Issuer, Serial, KeyIdentifier, Signature, Attributes, MessageDigest;
    internal bool SubjectKeyIdentifier;
    internal CmsAlgorithm Digest = null!, Algorithm = null!;
    internal PdfCmsIntegrityStatus? Failure;
    internal string ContentType = SignatureCms.DataOid;
    internal ReadOnlyMemory<byte> TimestampToken, SigningCertificateV2;
    internal int TimestampTokens, SigningCertificateV2Count;
}
internal sealed class CmsCertificate
{
    internal ReadOnlyMemory<byte> Der, Issuer, Serial, Subject, KeyIdentifier, Exponent, Extensions;
    internal int KeyBits;
    internal PdfCmsIntegrityStatus? KeyFailure;
}
internal sealed record CmsDocument(List<CmsSigner> Signers, List<CmsCertificate> Certificates,
    ReadOnlyMemory<byte> Content = default);

internal static partial class SignatureCms
{
    internal const string SignedDataOid = "1.2.840.113549.1.7.2", DataOid = "1.2.840.113549.1.7.1";
    internal const string RsaOid = "1.2.840.113549.1.1.1";
    internal const string TstInfoOid = "1.2.840.113549.1.9.16.1.4";
    internal static readonly Asn1Tag Context0 = new(TagClass.ContextSpecific, 0, true);
    internal static readonly Asn1Tag Context1 = new(TagClass.ContextSpecific, 1, true);
    internal static bool Tag(AsnReader reader, TagClass kind, int value)
        => reader.HasData && reader.PeekTag().TagClass == kind && reader.PeekTag().TagValue == value;
    internal static CmsAlgorithm Algorithm(AsnReader reader, SignatureBudget budget)
    {
        budget.Reserve(160); budget.Work(1);
        var sequence = reader.ReadSequence(); string oid = SignatureDer.Oid(sequence, budget);
        bool selected = true;
        if (sequence.HasData)
        {
            if (Tag(sequence, TagClass.Universal, 5)) sequence.ReadNull();
            else { sequence.ReadEncodedValue(); selected = false; }
        }
        sequence.ThrowIfNotEmpty(); return new(oid, selected);
    }
    internal static HashAlgorithmName Digest(CmsAlgorithm algorithm)
        => algorithm.SelectedParameters ? algorithm.Oid switch
        {
            "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
            "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
            "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
            _ => default
        } : default;
    internal static int DigestBytes(HashAlgorithmName algorithm)
        => algorithm == HashAlgorithmName.SHA256 ? 32 : algorithm == HashAlgorithmName.SHA384 ? 48
            : algorithm == HashAlgorithmName.SHA512 ? 64 : 0;

    internal static CmsDocument Parse(ReadOnlyMemory<byte> contents, SignatureBudget budget, bool timestamp = false)
    {
        var encoded = SignatureDer.Container(contents, budget);
        if (timestamp && encoded.Length != contents.Length) throw CmsFault.Invalid();
        var reader = SignatureDer.Reader(encoded, budget); var outer = reader.ReadSequence();
        if (SignatureDer.Oid(outer, budget) != SignedDataOid) throw CmsFault.Unsupported();
        var explicitData = outer.ReadSequence(Context0); var data = explicitData.ReadSequence();
        reader.ThrowIfNotEmpty(); outer.ThrowIfNotEmpty(); explicitData.ThrowIfNotEmpty();
        int version = SignatureDer.SmallInteger(data);
        var digestSet = SignatureDer.Set(data, budget); budget.Reserve(256);
        var digests = new List<CmsAlgorithm>();
        while (digestSet.HasData) budget.Add(digests, Algorithm(digestSet, budget));
        var encapsulated = data.ReadSequence();
        string contentType = timestamp ? TstInfoOid : DataOid;
        if (SignatureDer.Oid(encapsulated, budget) != contentType) throw CmsFault.Unsupported();
        ReadOnlyMemory<byte> content = default;
        if (timestamp)
        {
            var explicitContent = encapsulated.ReadSequence(Context0);
            content = SignatureDer.Octets(explicitContent); explicitContent.ThrowIfNotEmpty();
            encapsulated.ThrowIfNotEmpty();
            var framedContent = SignatureDer.Container(content, budget);
            if (framedContent.Length != content.Length) throw CmsFault.Invalid();
        }
        else if (encapsulated.HasData) throw CmsFault.Unsupported();
        budget.Reserve(256); var certificates = new List<CmsCertificate>();
        if (Tag(data, TagClass.ContextSpecific, 0))
        {
            var choices = SignatureDer.Set(data, budget, Context0);
            while (choices.HasData)
            {
                var certificate = choices.ReadEncodedValue(); budget.Certificate(certificate.Length);
                if (certificate.Span[0] != 0x30) throw CmsFault.Unsupported();
                bool duplicate = false;
                foreach (var prior in certificates)
                { budget.Work(1); if (budget.Equal(prior.Der.Span, certificate.Span)) { duplicate = true; break; } }
                if (!duplicate) budget.Add(certificates, Certificate(certificate, budget));
            }
        }
        bool otherRevocation = false;
        if (Tag(data, TagClass.ContextSpecific, 1))
        {
            var crls = SignatureDer.Set(data, budget, Context1);
            while (crls.HasData)
            {
                budget.Work(1); var tag = crls.PeekTag(); crls.ReadEncodedValue();
                if (tag.TagClass == TagClass.ContextSpecific && tag.TagValue == 1) otherRevocation = true;
                else if (tag.TagClass != TagClass.Universal || tag.TagValue != 16) throw CmsFault.Unsupported();
            }
        }
        var signerSet = SignatureDer.Set(data, budget); data.ThrowIfNotEmpty();
        budget.Reserve(256); var signers = new List<CmsSigner>(); bool ski = false;
        while (signerSet.HasData)
        {
            if (signers.Count == budget.Limits.Signers) throw budget.Limit("MaxSignersPerSignature");
            var signer = Signer(signerSet, signers.Count, budget, contentType); ski |= signer.SubjectKeyIdentifier;
            bool declared = false;
            foreach (var digest in digests)
            { budget.Work(digest.Oid.Length + 1L); if (digest == signer.Digest) { declared = true; break; } }
            if (!declared) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
            budget.Add(signers, signer);
        }
        if (signers.Count == 0) throw CmsFault.Unsupported();
        if (version != (otherRevocation ? 5 : timestamp || ski ? 3 : 1)) throw CmsFault.Invalid();
        budget.Reserve(96); return new(signers, certificates, content);
    }

    private static CmsSigner Signer(AsnReader parent, int index, SignatureBudget budget, string contentType)
    {
        budget.Reserve(512); var reader = parent.ReadSequence(); var signer = new CmsSigner { Index = index, ContentType = contentType };
        signer.Version = SignatureDer.SmallInteger(reader);
        if (Tag(reader, TagClass.Universal, 16))
        {
            var issuerAndSerial = reader.ReadSequence(); signer.Issuer = issuerAndSerial.ReadEncodedValue();
            ValidateName(signer.Issuer, budget);
            signer.Serial = issuerAndSerial.ReadIntegerBytes(); issuerAndSerial.ThrowIfNotEmpty();
            if (signer.Version != 1) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
        }
        else
        {
            signer.SubjectKeyIdentifier = true;
            signer.KeyIdentifier = SignatureDer.Octets(reader, new(TagClass.ContextSpecific, 0));
            if (signer.Version != 3) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
        }
        signer.Digest = Algorithm(reader, budget);
        var hash = Digest(signer.Digest);
        if (hash.Name is null) signer.Failure ??= PdfCmsIntegrityStatus.UnsupportedProfile;
        if (Tag(reader, TagClass.ContextSpecific, 0))
        {
            signer.Attributes = reader.PeekEncodedValue();
            if (signer.Attributes.Length > budget.Limits.SignedAttributes) throw budget.Limit("MaxSignedAttributesBytes");
            ReadAttributes(SignatureDer.Set(reader, budget, Context0), signer, true, budget);
        }
        signer.Algorithm = Algorithm(reader, budget);
        if (!signer.Algorithm.SelectedParameters) signer.Failure ??= PdfCmsIntegrityStatus.UnsupportedProfile;
        else
        {
            string? requiredDigest = signer.Algorithm.Oid switch
            {
                RsaOid => signer.Digest.Oid,
                "1.2.840.113549.1.1.11" => "2.16.840.1.101.3.4.2.1",
                "1.2.840.113549.1.1.12" => "2.16.840.1.101.3.4.2.2",
                "1.2.840.113549.1.1.13" => "2.16.840.1.101.3.4.2.3",
                _ => null
            };
            if (requiredDigest is null) signer.Failure ??= PdfCmsIntegrityStatus.UnsupportedProfile;
            else if (requiredDigest != signer.Digest.Oid) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
        }
        signer.Signature = SignatureDer.Octets(reader);
        if (Tag(reader, TagClass.ContextSpecific, 1)) ReadAttributes(SignatureDer.Set(reader, budget, Context1), signer, false, budget);
        reader.ThrowIfNotEmpty(); return signer;
    }

    private static void ReadAttributes(AsnReader attributes, CmsSigner signer, bool signed, SignatureBudget budget)
    {
        int count = 0; bool contentType = false, digest = false;
        while (attributes.HasData)
        {
            budget.Work(1);
            if (signer.TotalAttributes == budget.Limits.Attributes) throw budget.Limit("MaxAttributesPerSigner");
            signer.TotalAttributes++; count++;
            var attribute = attributes.ReadSequence(); string oid = SignatureDer.Oid(attribute, budget);
            var values = SignatureDer.Set(attribute, budget); attribute.ThrowIfNotEmpty();
            if (!values.HasData) throw CmsFault.Invalid();
            if (signed && oid == "1.2.840.113549.1.9.3")
            {
                if (contentType || SignatureDer.Oid(values, budget) != signer.ContentType) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
                contentType = true;
                if (values.HasData) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
                while (values.HasData) { budget.Work(1); values.ReadEncodedValue(); }
            }
            else if (signed && oid == "1.2.840.113549.1.9.4")
            {
                if (digest) signer.Failure = PdfCmsIntegrityStatus.InvalidCms; digest = true;
                signer.MessageDigest = SignatureDer.Octets(values);
                if (values.HasData) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
                while (values.HasData) { budget.Work(1); values.ReadEncodedValue(); }
                int expected = DigestBytes(Digest(signer.Digest));
                if (expected != 0 && signer.MessageDigest.Length != expected) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
            }
            else if (signed && oid == "1.2.840.113549.1.9.16.2.47")
            {
                signer.SigningCertificateV2Count++;
                signer.SigningCertificateV2 = values.ReadEncodedValue();
                if (values.HasData) signer.SigningCertificateV2Count++;
                while (values.HasData) { budget.Work(1); values.ReadEncodedValue(); }
            }
            else if (!signed && oid == "1.2.840.113549.1.9.16.2.14")
            {
                while (values.HasData)
                { budget.Work(1); signer.TimestampTokens++; signer.TimestampToken = values.ReadEncodedValue(); }
            }
            else while (values.HasData) { budget.Work(1); values.ReadEncodedValue(); }
        }
        if (signed && (!contentType || !digest)) signer.Failure = PdfCmsIntegrityStatus.InvalidCms;
        if (!signed) signer.UnsignedAttributes = count;
    }
}
