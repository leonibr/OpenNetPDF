namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    private static async Task<object> AssemblyControl(string control, bool asynchronous, CancellationToken token)
    {
        if (control == "remove-referenced")
        {
            using var target = Builder(); Pages(target, 3, token);
            target.SetNamedDestinations([new("target", new(1, PdfDestinationKind.Fit))], token);
            target.SetBookmarks([new("Reference", new PdfNamedDestinationTarget("target"), [])], token);
            var before = View(target.GetNavigation(token));
            try { target.RemovePage(1, token); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-022"
                && error.Operation == "RemovePage" && error.LimitName is null)
            { return new { refusal = Diagnostic(control, asynchronous, error), before,
                after = View(target.GetNavigation(token)), expectation = "Default referenced removal refuses atomically." }; }
            throw Unexpected();
        }
        using var authored = Builder(); Pages(authored, 3, token);
        var missing = control == "import-missing";
        authored.SetNamedDestinations([new("target", new(missing ? 2 : 1, PdfDestinationKind.Fit))], token);
        authored.SetPageLinks(0, [new(new PdfPageBox(20, 20, 100, 60),
            new PdfNamedDestinationTarget("target"), "Referenced local target")], token);
        using var input = Slab(); await Save(authored, input, asynchronous, token).ConfigureAwait(false);
        if (control == "revision-referenced")
        {
            input.Position = 0; using var output = Slab();
            var changes = new PdfRevisionChanges { RemovePages = [1] };
            var options = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
                MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 33_554_432,
                MaxWorkPerOperation = 20_000_000, Deadline = TimeSpan.FromSeconds(30) };
            try
            {
                if (asynchronous) await PdfRevisionWriter.SaveAsync(input, output, changes, OpenOptions(), options, token).ConfigureAwait(false);
                else PdfRevisionWriter.Save(input, output, changes, OpenOptions(), options, token);
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-004"
                && error.Operation == (asynchronous ? "SaveRevisionAsync" : "SaveRevision") && error.LimitName is null)
            { return new { refusal = Diagnostic(control, asynchronous, error), outputBytes = output.Length,
                expectation = "Referenced revision removal refuses before writing destination bytes." }; }
            throw Unexpected();
        }
        if (control is not ("import-missing" or "import-collision")) throw new ArgumentOutOfRangeException(nameof(control));
        using var destination = Builder(); Pages(destination, 1, token);
        if (!missing) destination.SetNamedDestinations([new("scope/target", new(0, PdfDestinationKind.Fit))], token);
        var snapshot = View(destination.GetNavigation(token));
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try
        {
            try { await Import(destination, source, missing ? [0] : [0, 1], "scope/", false, asynchronous, token).ConfigureAwait(false); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-022"
                && error.Operation == (asynchronous ? "ImportPagesWithNavigationAsync" : "ImportPagesWithNavigation")
                && error.LimitName is null)
            { return new { refusal = Diagnostic(control, asynchronous, error), before = snapshot,
                after = View(destination.GetNavigation(token)),
                expectation = "Refused missing-target or namespace-collision import publishes no pages or navigation." }; }
            throw Unexpected();
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
    }
}
