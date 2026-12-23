namespace PdfLibrary;

/// <summary>Per-save consent for ordinary unencrypted output derived from encrypted input.</summary>
public enum PdfCleartextOutputPolicy
{
    /// <summary>Refuse any retained encrypted origin, even when its effective permissions are unrestricted.</summary>
    RefuseEncryptedOrigin = 0,
    /// <summary>Permit clear output only when every retained effective permission is granted.</summary>
    AllowUnrestrictedEncryptedOrigin = 1
}
