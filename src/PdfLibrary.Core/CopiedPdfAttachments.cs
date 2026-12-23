namespace PdfLibrary;

internal readonly record struct AttachmentPayloadValidation(CopiedAttachmentNode Payload, PdfAttachmentInfo Info,
    Action<long, bool, long> Production, Action<long> Work, Action<long> Decoded, long Origin);

// Attachment-native ownership is independent of page resource batches. Every
// indirect node owns its direct value tree and optional exact encoded extent.
internal sealed class CopiedAttachmentNode
{
    internal CopiedPdfObject Object = null!;
    internal long Storage;
    internal long ObjectBytes;
    internal bool Reachable;
    internal bool Payload;
    internal long DecodedBytes;
}

internal sealed class CopiedAttachmentEntry
{
    internal PdfAttachmentInfo Info = null!;
    internal CopiedPdfValue FileSpecification = null!;
    internal CopiedAttachmentNode Payload = null!;
    internal long MetadataStorage;
    internal long MetadataTextBytes;
}

internal sealed class CopiedAttachmentImport
{
    internal PdfImportPlaintext? Plaintext;
    internal CopiedAttachmentNode[] Nodes = [];
    internal CopiedAttachmentEntry[] Entries = [];
    internal PdfPortfolio? Portfolio;
    internal CopiedPdfValue? Collection;
    internal long Storage, PortfolioStorage, EntryStorage, CollectionStorage;
    internal long TextBytes;
    internal int MaxDirectDepth;
    internal CopiedAttachmentImport? Next;
    internal void Clear()
    { Nodes = []; Entries = []; Portfolio = null; Collection = null; }
}
