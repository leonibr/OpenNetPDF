namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal async ValueTask<PdfPageAnnotations> InspectAnnotations(int pageIndex, bool asynchronous)
    {
        budget.Storage(1024); Dictionary? catalog = null; SourceNavigationData? data = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            data = asynchronous ? await ReadSourceNavigationAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceNavigation(catalog, revisionXref);
            if ((uint)pageIndex >= (uint)data.AnnotationPages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            // Source inspection already funds/admitted every ordered slot and its
            // detached metadata. No raw dictionary or lazy source reference is
            // exposed, and Widget facts confer no field-value editing authority.
            budget.Storage(128); var result = new PdfPageAnnotations(pageIndex, data.AnnotationPages[pageIndex].Items);
            budget.Check(); _ = data.DetachNavigation(); return result;
        }
        finally
        {
            data?.Dispose(); data = null; catalog = null;
            if (retainNavigationInspection) { retainNavigationInspection = false; ClearOptionalContentInventory(); }
            budget.ReleaseStorage(1024);
        }
    }
}
