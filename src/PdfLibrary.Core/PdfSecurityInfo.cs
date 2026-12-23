namespace PdfLibrary;

/// <summary>The password role that authenticated the current reader.</summary>
public enum PdfSecurityAuthentication { None, User, Owner }

/// <summary>Declared or effective cooperative access permissions.</summary>
public sealed record PdfSecurityPermissions(
    bool Print, bool Modify, bool Extract, bool Annotate, bool FillForms,
    bool ExtractForAccessibility, bool Assemble, bool HighQualityPrint);

/// <summary>The selected standard crypt-filter facts, without key material.</summary>
public sealed record PdfSecurityCryptFilterInfo(
    string Name, string Method, int KeyLengthBytes, string AuthenticationEvent);

/// <summary>
/// Detached encryption and cooperative permission facts. These facts do not
/// authenticate document contents or establish signature validity.
/// </summary>
public sealed class PdfSecurityInfo
{
    internal PdfSecurityInfo(bool encrypted, string? profile, int? version, int? revision,
        int? keyLengthBits, PdfSecurityAuthentication authentication, bool defaultEmpty,
        int? rawPermissions, PdfSecurityPermissions declared, PdfSecurityPermissions effective,
        bool? encryptMetadata, IReadOnlyList<PdfSecurityCryptFilterInfo> filters,
        string? streamFilter, string? stringFilter, string? embeddedFileFilter, bool historical)
    {
        IsEncrypted = encrypted; Profile = profile; Version = version; Revision = revision;
        KeyLengthBits = keyLengthBits; Authentication = authentication;
        UsedDefaultEmptyPassword = defaultEmpty; RawPermissions = rawPermissions;
        DeclaredPermissions = declared; EffectivePermissions = effective;
        EncryptMetadata = encryptMetadata; CryptFilters = filters;
        StreamFilter = streamFilter; StringFilter = stringFilter;
        EmbeddedFileFilter = embeddedFileFilter; HasHistoricalProfileWarning = historical;
    }

    public bool IsEncrypted { get; }
    public string? Profile { get; }
    public int? Version { get; }
    public int? Revision { get; }
    public int? KeyLengthBits { get; }
    public PdfSecurityAuthentication Authentication { get; }
    public bool UsedDefaultEmptyPassword { get; }
    public int? RawPermissions { get; }
    public PdfSecurityPermissions DeclaredPermissions { get; }
    public PdfSecurityPermissions EffectivePermissions { get; }
    public bool? EncryptMetadata { get; }
    public IReadOnlyList<PdfSecurityCryptFilterInfo> CryptFilters { get; }
    public string? StreamFilter { get; }
    public string? StringFilter { get; }
    public string? EmbeddedFileFilter { get; }
    public bool HasHistoricalProfileWarning { get; }
}
