namespace PdfLibrary;

/// <summary>Per-save credentials and permissions for the Standard AESV3/R6 profile.</summary>
/// <remarks>
/// Credentials remain caller-owned. A missing owner credential selects a private,
/// randomly generated credential that is never returned. Permissions are cooperative
/// PDF policy; they are not cryptographic DRM. Options never supply a raw file key.
/// </remarks>
public sealed class PdfEncryptionOptions
{
    /// <summary>Required explicitly. Prepared empty credentials need the separate opt-in.</summary>
    public ReadOnlyMemory<char>? UserPassword { get; init; }
    /// <summary>Optional distinct administration credential; restricted retained inputs forbid it.</summary>
    public ReadOnlyMemory<char>? OwnerPassword { get; init; }
    /// <summary>Allow an empty prepared user credential, which supplies no password confidentiality.</summary>
    public bool AllowEmptyUserPassword { get; init; }
    /// <summary>Defaults to retained declarations, or all permissions for authored documents.</summary>
    public PdfSecurityPermissions? Permissions { get; init; }
    public PdfEncryptionLimits Limits { get; init; } = new();
}

/// <summary>Additional finite encryption ceilings; builder and save limits still apply.</summary>
public sealed class PdfEncryptionLimits
{
    public int MaxPasswordCodeUnits { get; init; } = 4096;
    public int MaxPasswordHashRounds { get; init; } = 288;
    public long MaxEncryptedValues { get; init; } = 1000000;
    public long MaxEncryptedStringBytes { get; init; } = 16777216;
    public long MaxEncryptedStreamBytes { get; init; } = 536870912;
    public long MaxEncryptedBytes { get; init; } = 536870912;
    public long MaxRandomBytes { get; init; } = 33554432;
    public long MaxEncryptionAccountedStorageBytes { get; init; } = 16777216;
    public long MaxEncryptionWork { get; init; } = 100000000;
}

// Snapshot scalar policy only. Credentials must be copied into erasable storage
// under the invoking save's exclusive guard and aggregate funding.
internal readonly record struct EncryptionSettings(int PasswordCodeUnits, int PasswordHashRounds,
    long Values, long StringBytes, long StreamBytes, long Bytes, long RandomBytes, long Storage, long Work,
    bool AllowEmptyUserPassword, PdfSecurityPermissions? Permissions)
{
    internal static EncryptionSettings? Snapshot(PdfEncryptionOptions? value, PdfCleartextOutputPolicy cleartext)
    {
        if (value is null) return null;
        if (cleartext != PdfCleartextOutputPolicy.RefuseEncryptedOrigin)
            throw new ArgumentException("Encrypted output cannot also request clear-output consent.", "options");
        if (value.UserPassword is null)
            throw new ArgumentException("Encrypted output requires an explicit user credential.", "options");
        var limits = value.Limits ?? throw new ArgumentException("Encryption limits are required.", "options");
        var result = new EncryptionSettings(limits.MaxPasswordCodeUnits, limits.MaxPasswordHashRounds,
            limits.MaxEncryptedValues, limits.MaxEncryptedStringBytes, limits.MaxEncryptedStreamBytes,
            limits.MaxEncryptedBytes, limits.MaxRandomBytes, limits.MaxEncryptionAccountedStorageBytes,
            limits.MaxEncryptionWork, value.AllowEmptyUserPassword, value.Permissions);
        if (result.PasswordCodeUnits <= 0 || result.PasswordHashRounds <= 0 || result.Values <= 0 ||
            result.StringBytes <= 0 || result.StreamBytes <= 0 || result.Bytes <= 0 ||
            result.RandomBytes <= 0 || result.Storage <= 0 || result.Work <= 0)
            throw new ArgumentOutOfRangeException("options", "Positive encryption limits are required.");
        return result;
    }
}
