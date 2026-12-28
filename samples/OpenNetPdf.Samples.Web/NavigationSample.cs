using System.Text;

namespace OpenNetPdf.Samples.Web;

// Fixed consumers of the I35 contract. Readiness is promoted by the shared integrator.
internal static partial class NavigationSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static string StatusFor(string recipe) => Status;
    internal static readonly string[] Recipes = ["xmp", "destinations", "page-labels", "bookmarks", "links", "assembly"];
    internal static bool IsRecipe(string recipe) => Array.IndexOf(Recipes, recipe) >= 0;
    internal sealed record Result(byte[] Pdf, object Description);
    private const int OutputLimit = 1_048_576;
    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[OutputLimit], true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder(int xmpDepth = 32) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 24, MaxIndirectObjects = 1024, MaxContentCommandsPerPage = 128,
        MaxXmpBytes = 16_384, MaxXmpCharacters = 16_384, MaxXmpDepth = xmpDepth,
        MaxXmpNodes = 512, MaxXmpAttributes = 128, MaxNavigationNodes = 2048,
        MaxNavigationDepth = 16, MaxNavigationTextBytes = 32_768, MaxLinksPerPage = 16,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 24, MaxIndirectObjects = 1024,
        MaxXmpBytes = 16_384, MaxXmpCharacters = 16_384, MaxXmpDepth = 32,
        MaxXmpNodes = 512, MaxXmpAttributes = 128, MaxNavigationNodes = 2048,
        MaxNavigationDepth = 16, MaxNavigationTextBytes = 32_768, MaxLinksPerPage = 16,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
    }
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task<PdfNavigation> Read(PdfDocument document, bool asynchronous, CancellationToken token)
        => asynchronous ? await document.GetNavigationAsync(token).ConfigureAwait(false) : document.GetNavigation(token);
    private static async Task<byte[]?> Packet(PdfDocument document, bool asynchronous, CancellationToken token)
        => asynchronous ? await document.GetXmpMetadataAsync(token).ConfigureAwait(false) : document.GetXmpMetadata(token);
    // Preserve derived target fields in JSON without imposing serialization attributes on Core.
    private sealed record BookmarkView(string Title, object? Target, BookmarkView[] Children,
        bool Expanded, bool Bold, bool Italic, PdfBookmarkColor? Color);
    private static BookmarkView Bookmark(PdfBookmark item) => new(item.Title, item.Target,
        item.Children.Select(Bookmark).ToArray(), item.Expanded, item.Bold, item.Italic, item.Color);
    private static object View(PdfNavigation navigation) => new
    {
        navigation.PageLabels, navigation.PageLabelRanges, navigation.NamedDestinations,
        Bookmarks = navigation.Bookmarks.Select(Bookmark).ToArray(),
        PageLinks = navigation.PageLinks.Select(page => new { page.PageIndex,
            Links = page.Links.Select(link => new { link.Rectangle, Target = (object?)link.Target,
                link.Contents, link.Print }).ToArray() }).ToArray()
    };
    private static async Task<PdfNavigationImportReport> Import(PdfDocumentBuilder builder, PdfDocument source,
        int[] pages, string prefix, bool drop, bool asynchronous, CancellationToken token,
        bool bookmarks = true, bool labels = true)
    {
        var options = new PdfNavigationImportOptions { DestinationNamePrefix = prefix,
            MissingTargets = drop ? PdfNavigationMissingTargetPolicy.DropReferences : PdfNavigationMissingTargetPolicy.Refuse,
            IncludeBookmarks = bookmarks, IncludePageLabels = labels };
        return asynchronous ? await builder.ImportPagesWithNavigationAsync(source, pages, options, cancellationToken: token).ConfigureAwait(false)
            : builder.ImportPagesWithNavigation(source, pages, options, cancellationToken: token);
    }
    private static void Pages(PdfDocumentBuilder builder, int count, CancellationToken token)
    {
        for (var i = 0; i < count; i++)
        {
            var page = builder.AddPage(new PdfPageSize(300, 400));
            // Distinct visible bars identify the original page without loading a font.
            for (var bar = 0; bar <= i; bar++)
            {
                page.MoveTo(20 + bar * 12, 300, token); page.LineTo(26 + bar * 12, 300, token);
                page.LineTo(26 + bar * 12, 340, token); page.LineTo(20 + bar * 12, 340, token);
                page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
            }
        }
    }
    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (!IsRecipe(recipe)) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        if (recipe == "xmp") return await Xmp(asynchronous, token).ConfigureAwait(false);
        if (recipe == "assembly") return await Assembly(asynchronous, token).ConfigureAwait(false);
        using var builder = Builder();
        Pages(builder, recipe == "page-labels" ? 12 : 8, token);
        object declared = recipe switch
        {
            "destinations" => Destinations(builder, token),
            "page-labels" => Labels(builder, token),
            "bookmarks" => Bookmarks(builder, token),
            "links" => Links(builder, token),
            _ => throw new ArgumentOutOfRangeException(nameof(recipe))
        };
        var authored = builder.GetNavigation(token);
        PdfNavigation? inserted = null;
        if (recipe == "page-labels")
        {
            builder.ReorderPages([11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0], token);
            builder.InsertPage(1, new PdfPageSize(300, 400), token);
            inserted = builder.GetNavigation(token);
            builder.RemovePage(1, token); // Removes only the new, untargeted page.
        }
        else builder.ReorderPages([7, 6, 5, 4, 3, 2, 1, 0], token);
        var edited = builder.GetNavigation(token);
        using var first = Slab(); using var repeated = Slab();
        await Save(builder, first, asynchronous, token).ConfigureAwait(false);
        await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        using var copy = Builder();
        var source = await Open(first, asynchronous, token).ConfigureAwait(false);
        PdfNavigation read; PdfNavigationImportReport import;
        try
        {
            read = await Read(source, asynchronous, token).ConfigureAwait(false);
            import = await Import(copy, source, Enumerable.Range(0, source.PageCount).Reverse().ToArray(),
                "copy/", false, asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        first.Dispose();
        using var final = Slab(); await Save(copy, final, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(final, asynchronous, token).ConfigureAwait(false);
        PdfNavigation copied;
        try { copied = await Read(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        return new(final.ToArray(), new { status = Status, recipe, asynchronous, declared,
            authored = View(authored), inserted = inserted is null ? null : View(inserted),
            edited = View(edited), read = View(read), import, copied = View(copied), repeatedSaveBytes = repeated.Length,
            rewrittenBytes = final.Length, limitation = "Actual semantic snapshots and reports; no runtime, output, visual or interoperability checks have been executed during implementation." });
    }
}
