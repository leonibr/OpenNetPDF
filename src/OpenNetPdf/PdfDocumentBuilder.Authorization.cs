namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Deliberately independent of live page/batch reachability. No resource retirement refunds rights.
    private PdfBuilderAuthorizationInfo? retainedAuthorization;
    private static readonly PdfSecurityPermissions UnrestrictedBuilderPermissions = new(true, true, true, true, true, true, true, true);
    [Flags]
    private enum AuthorizationAccess
    {
        Unclassified=0, Facts=1, Extract=2, Assembly=4, Annotation=8, Fill=16, General=32,
        ImportPages=Assembly, ImportAttachments=General
    }

    public PdfBuilderAuthorizationInfo GetAuthorizationInfo(CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetAuthorizationInfo), cancellationToken, AuthorizationAccess.Facts);
        operation.Reserve(128); operation.Charge(1);
        var facts = retainedAuthorization;
        return new(facts is not null, facts?.HasUserAuthenticatedOrigin ?? false,
            facts?.HasOwnerAuthenticatedOrigin ?? false, facts?.DeclaredPermissions ?? UnrestrictedBuilderPermissions,
            facts?.EffectivePermissions ?? UnrestrictedBuilderPermissions);
    }

    private void RequireAuthorization(AuthorizationAccess access, string operation)
    {
        if (retainedAuthorization is not { } facts || access == AuthorizationAccess.Facts) return;
        var p = facts.EffectivePermissions;
        if (access == AuthorizationAccess.Unclassified || (access & ~(AuthorizationAccess.Facts | AuthorizationAccess.Extract
            | AuthorizationAccess.Assembly | AuthorizationAccess.Annotation | AuthorizationAccess.Fill | AuthorizationAccess.General)) != 0)
        {
            // Unknown operations never inherit authorization from a permissive category.
            var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-050");
            error.Data["PdfLibrary.SecurityReason"] = "RetainedAuthorizationOperationUnavailable"; throw error;
        }
        if ((access & AuthorizationAccess.Extract) != 0 && !p.Extract) throw AuthorizationDenied(operation,"Extract");
        if ((access & AuthorizationAccess.Assembly) != 0 && !p.Assemble && !p.Modify) throw AuthorizationDenied(operation,"AssembleOrModify");
        if ((access & AuthorizationAccess.Annotation) != 0 && !p.Annotate && !p.Modify) throw AuthorizationDenied(operation,"AnnotateOrModify");
        if ((access & AuthorizationAccess.Fill) != 0 && !p.FillForms && !p.Modify) throw AuthorizationDenied(operation,"FillFormsOrModify");
        if ((access & AuthorizationAccess.General) != 0 && !p.Modify) throw AuthorizationDenied(operation,"Modify");
    }

    private static PdfException AuthorizationDenied(string operation, string permission)
    {
        var error = new PdfException("PermissionDenied", operation, featureId: "PDF-050");
        error.Data["PdfLibrary.Permission"] = permission; return error;
    }

    private PdfBuilderAuthorizationInfo? StageImportAuthorization(PdfSecurityInfo input, Action<long> reserve)
    {
        if (!input.IsEncrypted) return retainedAuthorization;
        reserve(256);
        var previous = retainedAuthorization;
        return new(true, (previous?.HasUserAuthenticatedOrigin ?? false) || input.Authentication == PdfSecurityAuthentication.User,
            (previous?.HasOwnerAuthenticatedOrigin ?? false) || input.Authentication == PdfSecurityAuthentication.Owner,
            Intersect(previous?.DeclaredPermissions ?? UnrestrictedBuilderPermissions, input.DeclaredPermissions),
            Intersect(previous?.EffectivePermissions ?? UnrestrictedBuilderPermissions, input.EffectivePermissions));

        static PdfSecurityPermissions Intersect(PdfSecurityPermissions a, PdfSecurityPermissions b)
            => new(a.Print && b.Print, a.Modify && b.Modify, a.Extract && b.Extract,
                a.Annotate && b.Annotate, a.FillForms && b.FillForms,
                a.ExtractForAccessibility && b.ExtractForAccessibility, a.Assemble && b.Assemble,
                a.HighQualityPrint && b.HighQualityPrint);
    }
}
