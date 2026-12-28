namespace OpenNetPdf;

/// <summary>The actual decoded file bytes copied to the caller's destination.</summary>
public sealed record PdfAttachmentCopyResult(long BytesWritten);
