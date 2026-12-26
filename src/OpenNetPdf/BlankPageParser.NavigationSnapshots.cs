namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool retainNavigationInspection;
    internal void SelectNavigationInventory()
    { retainNavigationInspection = true; retainOptionalContentInventory = true; }
    internal async ValueTask<PdfNavigation> InspectNavigation(bool asynchronous)
    {
        budget.Storage(1024); Dictionary? catalog = null; SourceNavigationData? data = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            data = asynchronous ? await ReadSourceNavigationAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceNavigation(catalog, revisionXref);
            budget.Check(); return data.DetachNavigation();
        }
        finally
        {
            data?.Dispose(); data = null; catalog = null;
            if (retainNavigationInspection) { retainNavigationInspection = false; ClearOptionalContentInventory(); }
            budget.ReleaseStorage(1024);
        }
    }

    private bool sourcePageAnnotations;
    private async ValueTask<bool> HasSourceNavigation(Dictionary catalog, long origin, bool asynchronous)
    {
        if (sourcePageAnnotations) return true;
        budget.Storage(512, origin);
        try
        {
            foreach (var pair in catalog.Items)
            {
                budget.Work(1, origin);
                if (pair.Value is Null) continue;
                if (Matches(pair.Key, "Dests") || Matches(pair.Key, "Outlines") || Matches(pair.Key, "PageLabels")
                    || Matches(pair.Key, "OpenAction") || Matches(pair.Key, "AA") || Matches(pair.Key, "URI")) return true;
                if (!Matches(pair.Key, "Names")) continue;
                var value = asynchronous ? await PatternResolveAsync(pair.Value).ConfigureAwait(false) : PatternResolve(pair.Value);
                if (value is Null) continue;
                if (value is not Dictionary names) throw NavigationMalformed(origin);
                foreach (var entry in names.Items)
                {
                    budget.Work(1, origin);
                    if (Matches(entry.Key, "EmbeddedFiles")) continue;
                    var selected = asynchronous ? await PatternResolveAsync(entry.Value).ConfigureAwait(false) : PatternResolve(entry.Value);
                    if (selected is not Null) return true;
                }
            }
            return false;
        }
        finally { catalog = null!; budget.ReleaseStorage(512); }
    }
    private async ValueTask ValidateSourceCatalogNavigation(Dictionary catalog, long origin, bool asynchronous)
    {
        if (!await HasSourceNavigation(catalog, origin, asynchronous).ConfigureAwait(false)) return;
        SourceNavigationData? data = null;
        try
        {
            data = asynchronous ? await ReadSourceNavigationAsync(catalog, origin).ConfigureAwait(false) : ReadSourceNavigation(catalog, origin);
            if (importCopier is not null)
            {
                if (data.HasDocumentNavigation && !importLimits!.NavigationAware) throw NavigationUnsupported(origin);
                await importCopier.CaptureNavigationAsync(data, asynchronous).ConfigureAwait(false);
            }
        }
        finally { data?.Dispose(); data = null; catalog = null!; }
    }
}
