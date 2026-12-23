namespace PdfLibrary;

/// <summary>Detached facts from a completed modern encrypted rewrite, without secrets.</summary>
public sealed class PdfEncryptedSaveInfo
{
    internal PdfEncryptedSaveInfo(int rawPermissions, bool encryptedOrigin, bool generatedOwner,
        bool emptyUser, bool explicitPermissions, PdfSecurityPermissions declared,
        PdfSecurityPermissions effective, PdfSecurityPermissions inputDeclared,
        PdfSecurityPermissions inputEffective, long strings, long streams, long bytes, long randomBytes)
    {
        RawPermissions = rawPermissions;
        HadEncryptedOrigin = encryptedOrigin;
        OwnerPasswordWasGenerated = generatedOwner;
        EmptyUserPassword = emptyUser;
        PermissionsWereExplicit = explicitPermissions;
        DeclaredPermissions = declared;
        EffectivePermissions = effective;
        InputDeclaredPermissions = inputDeclared;
        InputEffectivePermissions = inputEffective;
        EncryptedStringCount = strings;
        EncryptedStreamCount = streams;
        EncryptedBytes = bytes;
        RandomBytesGenerated = randomBytes;
    }

    public bool OutputIsEncrypted => true;
    public string Profile => "Standard-AESV3-R6";
    public int KeyLengthBits => 256;
    public int RawPermissions { get; }
    public bool EncryptMetadata => true;
    public bool HadEncryptedOrigin { get; }
    public bool OwnerPasswordWasGenerated { get; }
    public bool EmptyUserPassword { get; }
    public bool PermissionsWereExplicit { get; }
    public PdfSecurityPermissions DeclaredPermissions { get; }
    /// <summary>Output user rights; owner authentication has unrestricted effective access.</summary>
    public PdfSecurityPermissions EffectivePermissions { get; }
    public PdfSecurityPermissions InputDeclaredPermissions { get; }
    public PdfSecurityPermissions InputEffectivePermissions { get; }
    public long EncryptedStringCount { get; }
    public long EncryptedStreamCount { get; }
    public long EncryptedBytes { get; }
    public long RandomBytesGenerated { get; }
}
