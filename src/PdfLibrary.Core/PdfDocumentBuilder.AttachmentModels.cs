namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AttachmentChunk
    {
        internal byte[] Bytes = [];
        internal int Count;
        internal AttachmentChunk? Next;
    }

    private sealed class AttachmentDefinition
    {
        internal string Name = null!, FileName = null!, FallbackFileName = null!;
        internal string? Description, MediaType, CreationDate, ModificationDate;
        internal AttachmentChunk? First, Last;
        internal AttachmentDefinition? Next;
        internal long Length, Storage, TextBytes;
        internal int FileSpecificationObject, PayloadObject;
        internal long FileSpecificationObjectBytes, PayloadObjectBytes;
        internal CopiedPdfValue? Native;
        internal CopiedAttachmentNode? NativePayload;
        internal PdfAttachmentInfo? NativeInfo;
    }

    // Sorted by ordinal UTF-16 code units: all authored tree keys use the same
    // UTF-16BE BOM, so this is their unsigned encoded-byte ordering as well.
    private AttachmentDefinition? attachments;
    private int attachmentCount;
    private long attachmentBytes, attachmentTextBytes, lifetimeAttachmentDecodedBytes;
    private bool lifetimeAttachmentOverflow;
    private CopiedAttachmentImport? attachmentImports;

    private static void DropAttachmentCandidate(AttachmentDefinition? item)
    {
        if (item is null) return;
        item.Name = item.FileName = item.FallbackFileName = null!;
        item.Description = item.MediaType = item.CreationDate = item.ModificationDate = null;
        item.First = item.Last = null; item.Next = null;
        item.Native = null; item.NativePayload = null; item.NativeInfo = null;
    }

    private void ReleaseAttachments()
    { attachments = null; attachmentImports = null; attachmentCount = 0; attachmentBytes = attachmentTextBytes = 0; }
}
