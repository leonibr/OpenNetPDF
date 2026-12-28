namespace OpenNetPdf;

/// <summary>Detached input-authorization facts for an ordinary, unencrypted save.</summary>
/// <remarks>These permissions describe the retained inputs; clear output does not enforce them.</remarks>
public sealed class PdfCleartextSaveInfo
{
    internal PdfCleartextSaveInfo(bool encryptedOrigin,bool explicitlyAllowed,
        PdfSecurityPermissions declared,PdfSecurityPermissions effective)
    {
        HadEncryptedOrigin=encryptedOrigin;
        CleartextOutputExplicitlyAllowed=explicitlyAllowed;
        DeclaredPermissions=declared;
        EffectivePermissions=effective;
    }

    public bool OutputIsEncrypted => false;
    public bool HadEncryptedOrigin { get; }
    /// <summary>Whether this save selected explicit clear-output consent, not a retained builder setting.</summary>
    public bool CleartextOutputExplicitlyAllowed { get; }
    public PdfSecurityPermissions DeclaredPermissions { get; }
    public PdfSecurityPermissions EffectivePermissions { get; }
}
