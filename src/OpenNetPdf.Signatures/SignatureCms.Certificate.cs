using System.Formats.Asn1;

namespace OpenNetPdf;

internal static partial class SignatureCms
{
    internal static void ValidateName(ReadOnlyMemory<byte> encoded, SignatureBudget budget)
    {
        var input = SignatureDer.Reader(encoded, budget); var name = input.ReadSequence(); input.ThrowIfNotEmpty();
        while (name.HasData)
        {
            var rdn = SignatureDer.Set(name, budget);
            if (!rdn.HasData) throw CmsFault.Invalid();
            while (rdn.HasData)
            {
                budget.Work(1); var item = rdn.ReadSequence(); SignatureDer.Oid(item, budget);
                item.ReadEncodedValue(); item.ThrowIfNotEmpty();
            }
        }
    }

    internal static CmsCertificate Certificate(ReadOnlyMemory<byte> encoded, SignatureBudget budget)
    {
        budget.Reserve(384); var certificate = new CmsCertificate { Der = encoded };
        var input = SignatureDer.Reader(encoded, budget); var outer = input.ReadSequence(); input.ThrowIfNotEmpty();
        var tbs = outer.ReadSequence(); var signatureEncoding = outer.PeekEncodedValue(); var signature = Algorithm(outer, budget);
        if (!outer.TryReadPrimitiveBitString(out int unused, out _) || unused != 0) throw CmsFault.Invalid();
        outer.ThrowIfNotEmpty(); int version = 0;
        if (Tag(tbs, TagClass.ContextSpecific, 0))
        {
            var explicitVersion = tbs.ReadSequence(Context0); version = SignatureDer.SmallInteger(explicitVersion);
            explicitVersion.ThrowIfNotEmpty();
            if (version is < 1 or > 2) throw CmsFault.Invalid(); // DER omits the DEFAULT v1 value.
        }
        certificate.Serial = tbs.ReadIntegerBytes();
        if (Positive(certificate.Serial).IsEmpty) throw CmsFault.Invalid();
        var tbsSignatureEncoding = tbs.PeekEncodedValue(); var tbsSignature = Algorithm(tbs, budget);
        if (signature != tbsSignature || (!signature.SelectedParameters
            && !budget.Equal(signatureEncoding.Span, tbsSignatureEncoding.Span))) throw CmsFault.Invalid();
        certificate.Issuer = tbs.ReadEncodedValue(); ValidateName(certificate.Issuer, budget);
        var validity = tbs.ReadSequence(); ReadTime(validity); ReadTime(validity); validity.ThrowIfNotEmpty();
        certificate.Subject = tbs.ReadEncodedValue(); ValidateName(certificate.Subject, budget);
        var spki = tbs.ReadSequence(); var keyAlgorithm = Algorithm(spki, budget);
        if (!spki.TryReadPrimitiveBitString(out unused, out var key) || unused != 0) throw CmsFault.Invalid();
        spki.ThrowIfNotEmpty();
        if (keyAlgorithm.Oid == RsaOid && keyAlgorithm.SelectedParameters)
            ValidateRsa(key, certificate, budget);
        else certificate.KeyFailure = PdfCmsIntegrityStatus.UnsupportedProfile;
        for (int id = 1; id <= 2; id++)
            if (Tag(tbs, TagClass.ContextSpecific, id))
            {
                if (version == 0 || !tbs.TryReadPrimitiveBitString(out _, out _, new Asn1Tag(TagClass.ContextSpecific, id)))
                    throw CmsFault.Invalid();
            }
        if (Tag(tbs, TagClass.ContextSpecific, 3))
        {
            if (version != 2) throw CmsFault.Invalid();
            var explicitExtensions = tbs.ReadSequence(new(TagClass.ContextSpecific, 3, true));
            certificate.Extensions = explicitExtensions.PeekEncodedValue();
            var extensions = explicitExtensions.ReadSequence(); explicitExtensions.ThrowIfNotEmpty();
            budget.Reserve(128); var seen = new List<string>();
            if (!extensions.HasData) throw CmsFault.Invalid();
            while (extensions.HasData)
            {
                var extension = extensions.ReadSequence(); string oid = SignatureDer.Oid(extension, budget);
                foreach (var prior in seen) { budget.Work(oid.Length + 1L); if (prior == oid) throw CmsFault.Invalid(); }
                budget.Add(seen, oid);
                if (Tag(extension, TagClass.Universal, 1) && !extension.ReadBoolean()) throw CmsFault.Invalid();
                var value = SignatureDer.Octets(extension); extension.ThrowIfNotEmpty();
                SignatureDer.Preflight(value, budget, AsnEncodingRules.DER);
                var decodedExtension = SignatureDer.Reader(value, budget);
                if (oid == "2.5.29.14")
                    certificate.KeyIdentifier = SignatureDer.Octets(decodedExtension);
                else decodedExtension.ReadEncodedValue();
                decodedExtension.ThrowIfNotEmpty();
            }
        }
        tbs.ThrowIfNotEmpty(); return certificate;
    }

    private static void ReadTime(AsnReader reader)
    {
        if (Tag(reader, TagClass.Universal, 23)) reader.ReadUtcTime();
        else reader.ReadGeneralizedTime();
    }

    private static void ValidateRsa(ReadOnlyMemory<byte> encoded, CmsCertificate certificate, SignatureBudget budget)
    {
        SignatureDer.Preflight(encoded, budget, AsnEncodingRules.DER);
        var input = SignatureDer.Reader(encoded, budget); var key = input.ReadSequence(); input.ThrowIfNotEmpty();
        var modulus = Positive(key.ReadIntegerBytes()); var exponent = Positive(key.ReadIntegerBytes()); key.ThrowIfNotEmpty();
        certificate.Exponent = exponent;
        if (modulus.IsEmpty || exponent.IsEmpty) throw CmsFault.Invalid();
        budget.Work(modulus.Length + exponent.Length);
        int leading = 0; byte first = modulus.Span[0];
        for (int mask = 128; (first & mask) == 0; mask >>= 1) leading++;
        int bits = checked(modulus.Length * 8 - leading); certificate.KeyBits = bits;
        if (bits is < 2048 or > 8192 || exponent.Length > 1024)
        { certificate.KeyFailure = PdfCmsIntegrityStatus.UnsupportedProfile; return; }
        if ((exponent.Span[^1] & 1) == 0 || (exponent.Length == 1 && exponent.Span[0] < 3)) throw CmsFault.Invalid();
        if (exponent.Length > modulus.Length || (exponent.Length == modulus.Length && exponent.Span.SequenceCompareTo(modulus.Span) >= 0))
            throw CmsFault.Invalid();
    }

    private static ReadOnlyMemory<byte> Positive(ReadOnlyMemory<byte> value)
    {
        if (value.IsEmpty || (value.Span[0] & 128) != 0) throw CmsFault.Invalid();
        if (value.Span[0] == 0) value = value[1..];
        return value;
    }
}
