namespace OpenNetPdf.Samples.Web;

internal static partial class TransparencySample
{
    private static async Task<Result> Journey(MemoryStream generated, object[] original,
        bool asynchronous, CancellationToken token)
    {
        using var target = Builder();
        var stampFont = await Font(target, asynchronous, token).ConfigureAwait(false);
        generated.Position = 0;
        var source = await Open(generated, asynchronous, token).ConfigureAwait(false);
        try
        {
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 4_194_304,
                MaxClosureObjects = 512, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await target.ImportPagesAsync(source, [0, 0], options, token).ConfigureAwait(false);
            else target.ImportPages(source, [0, 0], options, token);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        generated.Dispose(); // caller source lifetime ends before copy consumers and save
        target.AddTextStamp(0, stampFont, "Opaque underlay", new()
        { X = 32, Y = 110, FontSize = 15, Layer = PdfStampLayer.Underlay }, token);
        target.AddTextStamp(0, stampFont, "Opaque overlay after alpha-zero source", new()
        { X = 32, Y = 80, FontSize = 15, Layer = PdfStampLayer.Overlay }, token);
        target.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        target.SetPageRotation(1, 90, token);
        using var rewritten = Slab();
        await Save(target, rewritten, asynchronous, token).ConfigureAwait(false);
        rewritten.Position = 0;
        var reopened = await Open(rewritten, asynchronous, token).ConfigureAwait(false);
        object[] rewrittenPages;
        try { rewrittenPages = await Describe(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        rewritten.Position = 0;
        using var revised = Slab();
        var changes = new PdfRevisionChanges { PageRotations = [new(0, 180)] };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 32, MaxRevisions = 4, MaxAccountedStorageBytes = 67_108_864,
            MaxWorkPerOperation = 10_000_000, Deadline = TimeSpan.FromSeconds(30) };
        PdfRevisionSaveReport revision = asynchronous
            ? await PdfRevisionWriter.SaveAsync(rewritten, revised, changes, OpenOptions(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(rewritten, revised, changes, OpenOptions(), revisionOptions, token);
        revised.Position = 0;
        var latest = await Open(revised, asynchronous, token).ConfigureAwait(false);
        object[] revisedPages; PdfVersionInfo version;
        try
        {
            revisedPages = await Describe(latest, asynchronous, token).ConfigureAwait(false);
            version = latest.GetVersionInfo(token);
        }
        finally { await Close(latest, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested(); var bytes = revised.ToArray();
        return new(bytes, new { status = Status, preset = "journey", asynchronous, original,
            rewrittenPages, revisedPages, revision, version, outputBytes = bytes.Length,
            sourceClosedBeforeSave = true, limits = Limits(),
            note = "I31-07 consumer integration recipe. Full rewrite remaps the graph; typed incremental rotation preserves original painting bytes/resources. No transparency replacement field, flattening, signature validity or independent pixel/prefix oracle claim." });
    }
}
