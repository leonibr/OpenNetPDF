namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    internal async ValueTask<PdfPortfolio?> InspectPortfolio(bool asynchronous)
    {
        budget.Storage(1024); Dictionary? catalog = null; SourceAttachmentInventory? inventory = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            inventory = asynchronous ? await ReadSourceAttachmentsAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceAttachments(catalog, revisionXref);
            budget.Check(); return inventory.DetachPortfolio();
        }
        finally { inventory?.Dispose(); inventory = null; catalog = null; budget.ReleaseStorage(1024); }
    }
}
