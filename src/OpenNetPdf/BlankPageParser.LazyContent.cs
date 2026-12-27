namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal void RequireLazyContent()
    {
        if (budget.Security is not null) throw budget.Unsupported();
    }

    private Reference? lazyCatalog;
    private List<Reference>? lazyPath;
    internal BlankPageParser? LazySource { get; set; }
    private int? SelectedPage => LazySource?.lastPage?.PageIndex;

    internal bool MatchesSelection(PdfPageGeometry result, int pageIndex)
        => lastPage is { } page && page.PageIndex == pageIndex && result.MediaBox == page.MediaBox
            && (result.ExplicitCropBox ?? result.MediaBox) == page.CropBox && result.Rotation == page.Rotation
            && (result.ExplicitBleedBox ?? page.CropBox) == page.BleedBox
            && (result.ExplicitTrimBox ?? page.CropBox) == page.TrimBox
            && (result.ExplicitArtBox ?? page.CropBox) == page.ArtBox;

    private void RecordLazyChild(Reference child)
    {
        if (lazyPath is null)
        {
            budget.Storage(128);
            lazyPath = new();
        }
        if (lazyPath.Count == lazyPath.Capacity)
            budget.Storage(32L * Math.Max(4, lazyPath.Count));
        lazyPath.Add(child);
    }

    // The session guard protects the immutable source index and the selected
    // path. Mutable resource caches and decoder state belong to this operation.
    private async ValueTask<PdfPageGeometry[]> ReadSelectedPageAsync(BlankPageParser source, bool asynchronous)
    {
        var ownedIndex = index;
        try
        {
            if (asynchronous) asyncLexer!.PageSource = source.asyncLexer;
            index = source.index;
            asyncLookup = source.asyncLookup;
            asyncStandaloneTail = source.asyncStandaloneTail;
            historicalSections = source.historicalSections;
            eof = source.eof;
            if (!asynchronous) lexer.End = source.lexer.End;
            HeaderVersion = source.HeaderVersion;
            revisionStream = source.revisionStream;
            revisionHybrid = source.revisionHybrid;
            encounteredModernIndex = source.encounteredModernIndex;
            encounteredPredictor16 = source.encounteredPredictor16;
            var root = source.lazyCatalog!;
            var catalog = RequireDictionary(source.resolved[root.Object]);
            var origin = AttachmentOwnerOrigin(root, 0, asynchronous);
            AdmitEdition(catalog);
            RefuseUnknownExtensions(catalog);
            AllowPageReaderCatalog(catalog);
            // Structure trees and interactive forms need document-wide joins.
            if (TryGet(catalog, "StructTreeRoot", out var structure) && structure is not Null
                || TryGet(catalog, "AcroForm", out var form) && form is not Null)
                throw budget.Unsupported(origin);
            if (asynchronous) await ReadSourceOptionalContentCatalogAsync(catalog, origin).ConfigureAwait(false);
            else ReadSourceOptionalContentCatalog(catalog, origin);
            if (extractionPage >= 0 && extractionLimits.OptionalContentMode == PdfOptionalContentMode.VisibleOnly)
                _ = ExtractOptionalMembership(null, origin);
            using var intents = TryGet(catalog, "OutputIntents", out var raw) && raw is not Null
                ? asynchronous ? await ReadSourceOutputIntentsAsync(catalog, origin).ConfigureAwait(false)
                    : ReadSourceOutputIntents(catalog, origin) : null;
            sourceCatalogOutputIntents = intents;
            var pages = asynchronous ? await ReadPagesAsync(source.lazyRoot!, root.Object).ConfigureAwait(false)
                : ReadPages(source.lazyRoot!, root.Object);
            // Appearance execution is normally performed by catalog navigation.
            if (renderingSink is not null && sourcePageAnnotations) throw budget.Unsupported(origin);
            return pages;
        }
        finally
        {
            index = ownedIndex;
            historicalSections = null;
            asyncLookup = null;
        }
    }
}
