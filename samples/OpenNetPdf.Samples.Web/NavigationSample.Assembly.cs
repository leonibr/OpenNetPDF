namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    private static async Task<Result> Assembly(bool asynchronous, CancellationToken token)
    {
        using var authored = Builder(); Pages(authored, 3, token);
        authored.SetNamedDestinations([
            new("start", new(0, PdfDestinationKind.Fit)), new("repeat", new(1, PdfDestinationKind.Fit)),
            new("outside", new(2, PdfDestinationKind.Fit))
        ], token);
        authored.SetBookmarks([new("Container", null, [
            new("Included", new PdfNamedDestinationTarget("start"), []),
            new("Outside subset", new PdfNamedDestinationTarget("outside"), [])
        ])], token);
        authored.SetPageLabels([new(0, PdfPageLabelStyle.LowerRoman, "p-", 4)], token);
        authored.SetPageLinks(1, [
            new(new PdfPageBox(20, 20, 100, 60), new PdfPageDestinationTarget(new(1, PdfDestinationKind.Fit)), "Self repeated occurrence"),
            new(new PdfPageBox(20, 80, 100, 120), new PdfNamedDestinationTarget("start"), "First occurrence"),
            new(new PdfPageBox(20, 140, 100, 180), new PdfNamedDestinationTarget("outside"), "Missing selected target")
        ], token);
        authored.SetXmpMetadata(System.Text.Encoding.UTF8.GetBytes(PacketText), token);
        using var input = Slab(); await Save(authored, input, asynchronous, token).ConfigureAwait(false);
        using var merged = Builder(); using var split = Builder();
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfNavigationImportReport repeated, secondNamespace, splitReport;
        try
        {
            repeated = await Import(merged, source, [1, 0, 1], "A/", true, asynchronous, token).ConfigureAwait(false);
            secondNamespace = await Import(merged, source, [2], "B/", true, asynchronous, token).ConfigureAwait(false);
            splitReport = await Import(split, source, [0], "split/", true, asynchronous, token,
                bookmarks: false, labels: false).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        // The revision writer reads the original stream independently, after the first owner closed.
        using var revision = Slab(); input.Position = 0;
        var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true,
            DocumentInfo = new PdfDocumentInfo { Title = "Info-only revision; navigation/XMP untouched" } };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var revisionReport = asynchronous ? await PdfRevisionWriter.SaveAsync(input, revision, changes,
            OpenOptions(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(input, revision, changes, OpenOptions(), revisionOptions, token);
        var revised = await Open(revision, asynchronous, token).ConfigureAwait(false);
        PdfNavigation revisedNavigation; byte[]? revisedPacket;
        try { revisedNavigation = await Read(revised, asynchronous, token).ConfigureAwait(false); revisedPacket = await Packet(revised, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(revised, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        var imported = merged.GetNavigation(token);
        merged.ReorderPages([3, 2, 1, 0], token);
        merged.ResizePage(1, new PdfPageSize(600, 200), PdfPageResizeMode.ScaleContent, token);
        var beforeRemoval = merged.GetNavigation(token);
        var removal = merged.RemovePage(0, new PdfNavigationRemovalOptions
            { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
        var afterRemoval = merged.GetNavigation(token);
        using var final = Slab(); using var repeatedSave = Slab(); using var splitBytes = Slab();
        await Save(merged, final, asynchronous, token).ConfigureAwait(false);
        await Save(merged, repeatedSave, asynchronous, token).ConfigureAwait(false);
        await Save(split, splitBytes, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(final, asynchronous, token).ConfigureAwait(false);
        PdfNavigation copied; byte[]? mergedPacket;
        try { copied = await Read(reopened, asynchronous, token).ConfigureAwait(false); mergedPacket = await Packet(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        var splitDocument = await Open(splitBytes, asynchronous, token).ConfigureAwait(false);
        PdfNavigation splitNavigation;
        try { splitNavigation = await Read(splitDocument, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(splitDocument, asynchronous).ConfigureAwait(false); }
        return new(final.ToArray(), new { status = Status, recipe = "assembly", asynchronous,
            repeated, secondNamespace, splitReport, imported = View(imported), beforeRemoval = View(beforeRemoval),
            removal, afterRemoval = View(afterRemoval), copied = View(copied), mergedPacket,
            splitNavigation = View(splitNavigation), revisionReport, revisedNavigation = View(revisedNavigation), revisedPacket,
            repeatedSaveBytes = repeatedSave.Length,
            expectation = "Selection[1,0,1] creates distinct pages: source1 occurrences0/1 map to builder0/2 and each self-link maps to its own occurrence; source0 maps to builder1. A/outside and missing links are reported as drops. Prefixes A/ and B/ are explicit namespaces. Split intentionally omits bookmarks and labels with report changes. XMP/Info do not automatically merge. Referenced removal explicitly drops references; the Info-only revision preserves native XMP/navigation. Verification deferred." });
    }
}
