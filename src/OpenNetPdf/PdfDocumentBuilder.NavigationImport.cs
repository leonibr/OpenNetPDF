namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class NavigationImportRequest(PdfNavigationImportOptions options)
    { internal PdfNavigationImportOptions Options = options; internal PdfNavigationImportReport? Report; }

    private void ValidateNavigationPrefix(string value, Action<long> charge, string operation)
    {
        long bytes = 0;
        for (var i = 0; i < value.Length; i++)
        {
            charge(1); var c = value[i];
            if (c < 32 || c == 127 || c is >= '\u0080' and <= '\u009f') throw new ArgumentException("Invalid destination-name prefix.", "navigationOptions");
            if (char.IsHighSurrogate(c))
            { charge(1); if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid Unicode destination-name prefix.", "navigationOptions"); bytes += 4; }
            else if (char.IsLowSurrogate(c)) throw new ArgumentException("Invalid Unicode destination-name prefix.", "navigationOptions");
            else bytes += c < 128 ? 1 : c < 2048 ? 2 : 3;
            RequireCapacity(NavigationTextLimit, bytes, "MaxNavigationTextBytes", operation);
        }
    }

    public PdfNavigationImportReport ImportPagesWithNavigation(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfNavigationImportOptions navigationOptions, PdfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportNavigationEntry(source, pageIndexes, navigationOptions, options, cancellationToken, false).GetAwaiter().GetResult();

    public Task<PdfNavigationImportReport> ImportPagesWithNavigationAsync(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfNavigationImportOptions navigationOptions, PdfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportNavigationEntry(source, pageIndexes, navigationOptions, options, cancellationToken, true).AsTask();

    private async ValueTask<PdfNavigationImportReport> ImportNavigationEntry(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfNavigationImportOptions navigationOptions, PdfImportOptions? options, CancellationToken token, bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(pageIndexes); ArgumentNullException.ThrowIfNull(navigationOptions);
        ArgumentException.ThrowIfNullOrEmpty(navigationOptions.DestinationNamePrefix);
        if (navigationOptions.MissingTargets is < PdfNavigationMissingTargetPolicy.Refuse or > PdfNavigationMissingTargetPolicy.DropReferences)
            throw new ArgumentOutOfRangeException(nameof(navigationOptions));
        var count = pageIndexes.Count; if (count < 0) throw new ArgumentOutOfRangeException(nameof(pageIndexes));
        var limits = CopyImportOptions(options ?? new()); limits.NavigationAware = true;
        NavigationImportRequest? request = new(new() { DestinationNamePrefix = navigationOptions.DestinationNamePrefix,
            MissingTargets = navigationOptions.MissingTargets, IncludeBookmarks = navigationOptions.IncludeBookmarks, IncludePageLabels = navigationOptions.IncludePageLabels });
        source.EnterImport();
        try
        {
            await ImportPagesCoreAsync(source, pageIndexes, limits, count, token, asynchronous, request).ConfigureAwait(false);
            return request.Report ?? throw new InvalidOperationException("Navigation import did not produce a report.");
        }
        finally { request = null; source = null!; pageIndexes = null!; navigationOptions = null!; options = null; }
    }

    private void BindImportedNavigationLinks(NavigationImportPlan plan, CopiedPdfBatch batch, Action<long> charge)
    {
        for (var page = plan.Links; page is not null; page = page.Next)
        foreach (var link in page.Links)
        {
            charge(1); if (link.SourcePageIndex < 0 || link.Native is not null) continue;
            foreach (var source in batch.NavigationLinks)
            {
                charge(1); if (source.SourcePageIndex != link.SourcePageIndex) continue;
                if ((uint)link.SourceLinkIndex >= (uint)source.Links.Length) throw new InvalidOperationException("Missing native imported link style.");
                link.Native = source.Links[link.SourceLinkIndex]; link.Batch = batch;
                link.HasInertOptionalContent = source.InertOptionalContent[link.SourceLinkIndex]; break;
            }
            if (link.Native is null) throw new InvalidOperationException("Missing native imported link page.");
        }
    }
    private void ReleaseImportedNavigationProjection(CopiedPdfBatch batch, Action<long> release, Action<long> charge)
    {
        var storage = batch.NavigationStorage; batch.Navigation = null; batch.NavigationStorage = 0;
        if (batch.NavigationLinks.Length != 0)
        {
            storage = checked(storage + ImportArrayStorage(batch.NavigationLinks.Length, IntPtr.Size));
            foreach (var links in batch.NavigationLinks)
            {
                charge(1); storage = checked(storage + 128 + ImportArrayStorage(links.Links.Length, IntPtr.Size)
                    + ImportArrayStorage(links.InertOptionalContent.Length, 1));
            }
        }
        else if (storage != 0) storage += ImportArrayStorage(0, IntPtr.Size);
        batch.NavigationLinks = []; if (storage != 0) release(storage);
    }
}
