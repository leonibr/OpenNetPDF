namespace OpenNetPdf;

/// <summary>Metadata and input ownership for a newly owned attachment.</summary>
public sealed class PdfAttachmentOptions
{
    public required string FileName { get; init; }
    public string? Description { get; init; }
    public string? MediaType { get; init; }
    public string? CreationDate { get; init; }
    public string? ModificationDate { get; init; }
    public bool LeaveOpen { get; init; } = true;
}
