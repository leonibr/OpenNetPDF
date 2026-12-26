namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static void ValidateCleartextOutputPolicy(PdfCleartextOutputPolicy policy)
    {
        if(policy is not PdfCleartextOutputPolicy.RefuseEncryptedOrigin
            and not PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin)
            throw new ArgumentOutOfRangeException(nameof(PdfSaveOptions.CleartextOutput));
    }

    // Called under the actual save guard before any serializer inventory or output mutation.
    private void RequireCleartextOutput(PdfCleartextOutputPolicy policy,string operation)
    {
        ValidateCleartextOutputPolicy(policy);
        if(retainedAuthorization is not {HasEncryptedOrigin:true} facts)return;
        if(!PdfBuilderAuthorizationInfo.All(facts.EffectivePermissions))
            throw AuthorizationDenied(operation,"UnrestrictedClearOutput");
        if(policy!=PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin)
        {
            var error=new PdfException("UnsupportedFeature",operation,featureId:"PDF-050");
            error.Data["PdfLibrary.SecurityReason"]="CleartextOutputConsentRequired";
            throw error;
        }
    }

    private PdfCleartextSaveInfo CreatePdfCleartextSaveInfo(PdfCleartextOutputPolicy policy,
        string operation,Action<long> reserve)
    {
        RequireCleartextOutput(policy,operation);
        // Fixed allowance funds this detached snapshot before allocation; no input-sized state.
        reserve(128);
        var facts=retainedAuthorization;
        return new(facts?.HasEncryptedOrigin??false,
            policy==PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin,
            facts?.DeclaredPermissions??UnrestrictedBuilderPermissions,
            facts?.EffectivePermissions??UnrestrictedBuilderPermissions);
    }
}
