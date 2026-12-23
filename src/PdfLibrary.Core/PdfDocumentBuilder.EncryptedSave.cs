namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record EncryptionAuthorization(int RawPermissions, bool EncryptedOrigin,
        bool ExplicitPermissions, PdfSecurityPermissions Declared, PdfSecurityPermissions Effective,
        PdfSecurityPermissions InputDeclared, PdfSecurityPermissions InputEffective);

    // Distinct from clear-output consent and from editing authorization. Save
    // never retroactively authorizes a source-derived modification.
    private EncryptionAuthorization PrepareEncryptionAuthorization(EncryptionSettings settings,
        bool suppliedOwnerPassword, PdfEncryptionContext security, string operation)
    {
        security.Work(128); security.Reserve(1024);
        var input = retainedAuthorization;
        var inputDeclared = input?.DeclaredPermissions ?? UnrestrictedBuilderPermissions;
        var inputEffective = input?.EffectivePermissions ?? UnrestrictedBuilderPermissions;
        // Restricted retained rights require an unreturned generated Owner.
        // The selected User's normalized output rights are still checked below,
        // including when declarations default to the retained intersection.
        if (!PdfBuilderAuthorizationInfo.All(inputEffective) && suppliedOwnerPassword)
        {
            var denied = AuthorizationDenied(operation, "PreservedEncryptedOutput");
            denied.Data["PdfLibrary.SecurityReason"] = "RestrictedOriginOwnerCredentialUnavailable";
            throw denied;
        }
        var declared = settings.Permissions ?? inputDeclared;
        var effective = new PdfSecurityPermissions(declared.Print, declared.Modify, declared.Extract,
            declared.Annotate, declared.FillForms || declared.Annotate, declared.ExtractForAccessibility,
            declared.Assemble || declared.Modify, declared.HighQualityPrint && declared.Print);
        if ((effective.Print && !inputEffective.Print) || (effective.Modify && !inputEffective.Modify) ||
            (effective.Extract && !inputEffective.Extract) || (effective.Annotate && !inputEffective.Annotate) ||
            (effective.FillForms && !inputEffective.FillForms) ||
            (effective.ExtractForAccessibility && !inputEffective.ExtractForAccessibility) ||
            (effective.Assemble && !inputEffective.Assemble) || (effective.HighQualityPrint && !inputEffective.HighQualityPrint))
            throw AuthorizationDenied(operation, "PreservedEncryptedOutput");
        uint bits = 0xFFFFF0C0u;
        if (declared.Print) bits |= 1u << 2;
        if (declared.Modify) bits |= 1u << 3;
        if (declared.Extract) bits |= 1u << 4;
        if (declared.Annotate) bits |= 1u << 5;
        if (declared.FillForms) bits |= 1u << 8;
        if (declared.ExtractForAccessibility) bits |= 1u << 9;
        if (declared.Assemble) bits |= 1u << 10;
        if (declared.HighQualityPrint) bits |= 1u << 11;
        return new(unchecked((int)bits), input?.HasEncryptedOrigin ?? false, settings.Permissions is not null,
            declared, effective, inputDeclared, inputEffective);
    }
}
