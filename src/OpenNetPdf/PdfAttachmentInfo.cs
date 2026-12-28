namespace OpenNetPdf;

/// <summary>Detached, inert metadata for an EmbeddedFiles tree entry.</summary>
/// <remarks>SuggestedFileName is a convenience basename, not an extraction path.
/// DeclaredDecodedBytes is the optional source Size declaration, not measured data.</remarks>
public sealed record PdfAttachmentInfo
{
    public string Name { get; }
    public string DisplayName { get; }
    public string? UnicodeFileName { get; }
    public byte[]? OriginalFileNameBytes { get; }
    public string SuggestedFileName { get; }
    public string? Description { get; }
    public string? MediaType { get; }
    public string? CreationDate { get; }
    public string? ModificationDate { get; }
    public long? DeclaredDecodedBytes { get; }

    public PdfAttachmentInfo(string Name, string DisplayName, string? UnicodeFileName, byte[]? OriginalFileNameBytes,
        string SuggestedFileName, string? Description, string? MediaType, string? CreationDate, string? ModificationDate,
        long? DeclaredDecodedBytes)
        : this(Name, DisplayName, UnicodeFileName, OriginalFileNameBytes is null ? null : OriginalFileNameBytes.AsSpan().ToArray(),
            SuggestedFileName, Description, MediaType, CreationDate, ModificationDate, DeclaredDecodedBytes, true) { }

    internal PdfAttachmentInfo(string name, string displayName, string? unicodeFileName, byte[]? originalFileNameBytes,
        string suggestedFileName, string? description, string? mediaType, string? creationDate, string? modificationDate,
        long? declaredDecodedBytes, bool ownedSnapshot)
    {
        Name = name; DisplayName = displayName; UnicodeFileName = unicodeFileName; OriginalFileNameBytes = originalFileNameBytes;
        SuggestedFileName = suggestedFileName; Description = description; MediaType = mediaType; CreationDate = creationDate;
        ModificationDate = modificationDate; DeclaredDecodedBytes = declaredDecodedBytes;
    }
}
