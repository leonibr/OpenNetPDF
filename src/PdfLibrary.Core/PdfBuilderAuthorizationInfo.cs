namespace PdfLibrary;

/// <summary>Detached cooperative authorization retained by a builder, not encryption of its output.</summary>
public sealed class PdfBuilderAuthorizationInfo
{
    internal PdfBuilderAuthorizationInfo(bool encrypted, bool user, bool owner,
        PdfSecurityPermissions declared, PdfSecurityPermissions effective)
    {
        HasEncryptedOrigin = encrypted; HasUserAuthenticatedOrigin = user;
        HasOwnerAuthenticatedOrigin = owner; DeclaredPermissions = declared; EffectivePermissions = effective;
    }

    public bool HasEncryptedOrigin { get; }
    public bool HasUserAuthenticatedOrigin { get; }
    public bool HasOwnerAuthenticatedOrigin { get; }
    /// <summary>Intersection of input declarations; not an aggregate raw P value.</summary>
    public PdfSecurityPermissions DeclaredPermissions { get; }
    /// <summary>Intersection of actual authenticated input rights. Removal never raises these rights.</summary>
    public PdfSecurityPermissions EffectivePermissions { get; }
    /// <summary>Eligibility only; encrypted-derived clear output still requires an implemented explicit save policy.</summary>
    public bool IsClearOutputEligible => All(EffectivePermissions);

    internal static bool All(PdfSecurityPermissions p) => p.Print && p.Modify && p.Extract
        && p.Annotate && p.FillForms && p.ExtractForAccessibility && p.Assemble && p.HighQualityPrint;
}
