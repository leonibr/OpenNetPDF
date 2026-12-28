namespace OpenNetPdf;

/// <summary>Page edges to which a PDF 1.7 Pagination or Background artifact is logically attached.</summary>
[Flags]
public enum PdfArtifactAttachment
{
    None = 0,
    Top = 1,
    Bottom = 2,
    Left = 4,
    Right = 8
}

/// <summary>The standard classification of an artifact marked-content sequence.</summary>
public enum PdfArtifactType
{
    Pagination,
    Layout,
    Page,
    Background
}

/// <summary>A standard subtype used to further classify an artifact.</summary>
public enum PdfArtifactSubtype
{
    Header,
    Footer,
    Watermark
}
