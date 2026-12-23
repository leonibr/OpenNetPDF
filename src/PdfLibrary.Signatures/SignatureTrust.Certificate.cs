using System.Formats.Asn1;

namespace PdfLibrary;

internal static partial class SignatureCms
{
    // Reuse the existing bounded certificate grammar, RSA admission and extension framing.
    internal static CmsCertificate TrustCertificate(ReadOnlyMemory<byte> der, SignatureBudget budget)
    {
        SignatureDer.Preflight(der, budget, AsnEncodingRules.DER);
        return Certificate(der, budget);
    }

    internal static bool TrustCertificateProfile(CmsCertificate certificate, SignatureBudget budget)
    {
        if (certificate.KeyFailure is not null) return false;
        var input = SignatureDer.Reader(certificate.Der, budget);
        var outer = input.ReadSequence(); outer.ReadEncodedValue();
        var algorithm = Algorithm(outer, budget);
        return algorithm.SelectedParameters && algorithm.Oid is
            "1.2.840.113549.1.1.11" or "1.2.840.113549.1.1.12" or "1.2.840.113549.1.1.13";
    }
}
