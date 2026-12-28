using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class ContentAssemblySample
{
    internal static readonly string[] Recipes = ["catalog-lifecycle", "underlay-replace", "underlay-remove", "overlay-replace", "overlay-remove"];
    internal static readonly string[] Controls = ["unmapped-rollback", "explicit-graph", "removed-page"];
    internal sealed record Result(byte[] Pdf, object Description);
    private const string Packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:am=\"urn:am:content-assembly\"><am:Note>Inert independent catalog metadata</am:Note></rdf:Description></rdf:RDF></x:xmpmeta>";

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 16, MaxImages = 32, MaxIndirectObjects = 4096,
        MaxContentEditElements = 100_000, MaxContentEditFormDepth = 64, MaxContentEditInvocations = 10_000,
        MaxContentEditPathSegments = 100_000, MaxContentEditReplacementBytes = 16_777_216,
        MaxOptionalContentGroups = 32, MaxOptionalContentMemberships = 32, MaxOptionalContentConfigurations = 16,
        MaxOptionalContentNodes = 16_384, MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxNavigationNodes = 4096, MaxNavigationDepth = 32, MaxNavigationTextBytes = 65_536, MaxLinksPerPage = 64,
        MaxXmpBytes = 16_384, MaxXmpCharacters = 16_384, MaxXmpNodes = 512, MaxXmpAttributes = 128, MaxXmpDepth = 32,
        MaxAttachments = 16, MaxAttachmentEncodedBytes = 65_536, MaxAttachmentAggregateEncodedBytes = 262_144,
        MaxAttachmentDecodedBytes = 65_536, MaxAttachmentAggregateBytes = 262_144, MaxLifetimeAttachmentDecodedBytes = 1_048_576,
        MaxAttachmentTextBytes = 16_384, MaxAttachmentTreeDepth = 8, MaxPortfolioFields = 8, MaxPortfolioValues = 64,
        MaxPatterns = 32, MaxTransparencyGroups = 32, MaxSoftMasks = 32,
        MaxContentCommandsPerPage = 20_000, MaxGraphicsStateDepth = 64, MaxTextCodeUnitsPerRun = 4096,
        MaxLifetimeTextCodeUnits = 65_536, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 65_536, MaxLifetimeImageDecodedBytes = 2_097_152,
        MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 16_777_216,
        MaxIccProfileBytes = 65_536, MaxIccProfiles = 8, MaxOutputIntents = 8,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 8, MaxIndirectObjects = 4096,
        MaxContentOperatorsPerPage = 20_000, MaxGraphicsStateDepth = 64, MaxDirectNesting = 64,
        MaxReferenceTraversalDepth = 64, MaxTokenBytes = 65_536, MaxCollectionEntries = 16_384,
        MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 16_777_216,
        MaxOptionalContentGroups = 32, MaxOptionalContentMemberships = 32, MaxOptionalContentConfigurations = 16,
        MaxOptionalContentNodes = 16_384, MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxNavigationNodes = 4096, MaxNavigationDepth = 32, MaxNavigationTextBytes = 65_536, MaxLinksPerPage = 64,
        MaxAttachments = 16, MaxAttachmentEncodedBytes = 65_536, MaxAttachmentAggregateEncodedBytes = 262_144,
        MaxAttachmentDecodedBytes = 65_536, MaxAttachmentAggregateBytes = 262_144, MaxLifetimeAttachmentDecodedBytes = 1_048_576,
        MaxAttachmentTextBytes = 16_384, MaxAttachmentTreeDepth = 8, MaxPortfolioFields = 8, MaxPortfolioValues = 64,
        MaxImageResources = 32, MaxImageMaskResources = 32, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 65_536, MaxLifetimeImageDecodedBytes = 2_097_152,
        MaxTransparencyGroups = 32, MaxSoftMasks = 32, MaxIccProfileBytes = 65_536, MaxIccProfiles = 8, MaxOutputIntents = 8,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(source, OpenOptions(), token);

    private static async Task AuthorSource(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        await ContentNestedSample.Author(builder, asynchronous, token).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        page.MoveTo(20, 20, token); page.LineTo(100, 20, token); page.LineTo(60, 80, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        builder.SetDocumentInfo(new() { Title = "Source content lifecycle", Author = "AM" }, token);
        builder.SetXmpMetadata(Encoding.UTF8.GetBytes(Packet), token);
        builder.SetNamedDestinations([new("start", new(0, PdfDestinationKind.Fit))], token);
        builder.SetBookmarks([new("Source start", new PdfNamedDestinationTarget("start"), [])], token);
        builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal, "source-", 1)], token);
        builder.SetPageLinks(0, [new(new(20, 200, 160, 230), new PdfNamedDestinationTarget("start"), "Inert self link")], token);
        using (var data = new MemoryStream(Encoding.UTF8.GetBytes("Original inert lifecycle notes.\n"), writable: false))
        {
            var options = new PdfAttachmentOptions { FileName = "notes.txt", MediaType = "text/plain", LeaveOpen = true };
            if (asynchronous) await builder.AddAttachmentAsync("notes", data, options, token).ConfigureAwait(false);
            else builder.AddAttachment("notes", data, options, token);
        }
        builder.SetPortfolio(new(PdfPortfolioView.Details, "notes", [new("Title", "Title", PdfPortfolioFieldKind.Text)], [],
            [new("notes", [new("Title", new PdfPortfolioTextValue("Lifecycle notes"))])]), token);
        using var profileInput = typeof(ContentAssemblySample).Assembly.GetManifestResourceStream("sample-color/cmyk-lut16.icc")
            ?? throw new InvalidOperationException("The original synthetic output-intent profile is missing.");
        var profile = asynchronous ? await builder.RegisterIccProfileAsync(profileInput, new() { LeaveOpen = true }, token).ConfigureAwait(false)
            : builder.RegisterIccProfile(profileInput, new() { LeaveOpen = true }, token);
        builder.AddOutputIntent(new() { Subtype = PdfOutputIntentSubtype.PdfX, Profile = profile,
            OutputConditionIdentifier = "AM synthetic lifecycle", Info = "Inert declaration; no PDF/X conformance or measured color claim" }, token);
    }

    private static async Task<PdfNavigationImportReport> Import(PdfDocumentBuilder builder, PdfDocument source,
        int[] selection, string prefix, bool asynchronous, CancellationToken token)
    {
        var navigation = new PdfNavigationImportOptions { DestinationNamePrefix = prefix,
            MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences };
        var limits = new PdfImportOptions { MaxPagesPerImport = 4, MaxCopiedBytes = 2_097_152,
            MaxClosureObjects = 2048, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(30) };
        return asynchronous ? await builder.ImportPagesWithNavigationAsync(source, selection, navigation, limits, token).ConfigureAwait(false)
            : builder.ImportPagesWithNavigation(source, selection, navigation, limits, token);
    }

    internal static object Navigation(PdfNavigation value)
    {
        object Bookmark(PdfBookmark item) => new { item.Title, target = (object?)item.Target,
            children = item.Children.Select(Bookmark).ToArray() };
        return new { value.PageLabels, value.PageLabelRanges, value.NamedDestinations,
            bookmarks = value.Bookmarks.Select(Bookmark).ToArray(),
            links = value.PageLinks.Select(page => new { page.PageIndex,
                links = page.Links.Select(link => new { link.Rectangle, target = (object?)link.Target, link.Contents }).ToArray() }).ToArray() };
    }

    private static async Task<object> Observe(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0; var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfDocumentInfo? info; byte[]? xmp; PdfNavigation navigation; PdfOptionalContent graph;
        IReadOnlyList<PdfAttachmentInfo> attachments; PdfPortfolio? portfolio;
        var pages = new List<PdfPageContentSnapshot>(); int pageCount;
        using var owned = Builder();
        try
        {
            pageCount = document.PageCount; info = document.GetDocumentInfo(token);
            xmp = asynchronous ? await document.GetXmpMetadataAsync(token).ConfigureAwait(false) : document.GetXmpMetadata(token);
            navigation = asynchronous ? await document.GetNavigationAsync(token).ConfigureAwait(false) : document.GetNavigation(token);
            graph = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false) : document.GetOptionalContent(token);
            attachments = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
            portfolio = asynchronous ? await document.GetPortfolioAsync(token).ConfigureAwait(false) : document.GetPortfolio(token);
            await Import(owned, document, Enumerable.Range(0, document.PageCount).ToArray(), "observe/", asynchronous, token).ConfigureAwait(false);
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        for (var index = 0; index < pageCount; index++) pages.Add(owned.GetPageContent(index, token));
        return new { info, xmp, navigation = Navigation(navigation), graph, attachments, portfolio = PortfolioSample.View(portfolio),
            pages = pages.Select(page => ContentInventorySample.Describe(page, token)).ToArray(),
            note = "Detached catalog observations and new-owner content inventory; no independent byte/geometry/resource oracle." };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        object journey;
        using (var builder = Builder())
        {
            await ContentNestedSample.Author(builder, asynchronous, token).ConfigureAwait(false);
            var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            if (recipe != "catalog-lifecycle")
            {
                builder.AddTextStamp(0, font, "STAMP EDITED TEXT", new() { X = 30, Y = 300, FontSize = 12,
                    Layer = recipe.StartsWith("underlay", StringComparison.Ordinal) ? PdfStampLayer.Underlay : PdfStampLayer.Overlay }, token);
                var before = builder.GetPageContent(0, token);
                var stamp = before.Elements.Single(element => element.Kind == PdfContentElementKind.Text && element.Text == "STAMP EDITED TEXT");
                var edit = recipe.EndsWith("remove", StringComparison.Ordinal) ? builder.RemoveText(stamp, token)
                    : builder.ReplaceText(stamp, "EDITED", token);
                journey = new { edit, before = ContentInventorySample.Describe(before, token),
                    after = ContentInventorySample.Describe(builder.GetPageContent(0, token), token),
                    limitation = "Basic ASCII whole-show stamp edits; shaped/paragraph/ActualText stamps retain their extended-profile refusal." };
            }
            else
            {
                using var encoded = ContentInventorySample.Slab();
                using (var original = Builder())
                {
                    await AuthorSource(original, asynchronous, token).ConfigureAwait(false);
                    await ContentInventorySample.Save(original, encoded, asynchronous, token).ConfigureAwait(false);
                }
                encoded.Position = 0; var source = await Open(encoded, asynchronous, token).ConfigureAwait(false);
                PdfContentElement retained; PdfNavigationImportReport firstImport, secondImport; PdfAttachmentImportReport files;
                try
                {
                    firstImport = await Import(builder, source, [1, 0, 1], "first/", asynchronous, token).ConfigureAwait(false);
                    retained = builder.GetPageContent(2, token).Elements.First(element => element.Kind == PdfContentElementKind.Text);
                    _ = builder.GetOptionalContent(token);
                    secondImport = await Import(builder, source, [0], "second/", asynchronous, token).ConfigureAwait(false);
                    var options = new PdfAttachmentImportOptions { NamePrefix = "copied/", IncludePortfolio = true };
                    files = asynchronous ? await builder.ImportAttachmentsAsync(source, ["notes"], options, token).ConfigureAwait(false)
                        : builder.ImportAttachments(source, ["notes"], options, token);
                    builder.SetDocumentInfo(source.GetDocumentInfo(token), token);
                    var xmp = asynchronous ? await source.GetXmpMetadataAsync(token).ConfigureAwait(false) : source.GetXmpMetadata(token);
                    builder.SetXmpMetadata(xmp, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
                encoded.Dispose();
                builder.ReorderPages([4, 2, 3, 1, 0], token);
                var movedEdit = builder.ReplaceText(retained, "EDITED", token);
                var stale = builder.GetPageContent(1, token).Elements.First(element => element.Kind == PdfContentElementKind.Text);
                builder.ResizePage(1, new(306, 396), PdfPageResizeMode.ScaleContent, token);
                builder.AddTextStamp(1, font, "STAMP EDITED TEXT", new() { X = 20, Y = 300, FontSize = 12 }, token);
                object? staleDiagnostic = null;
                try { builder.ReplaceText(stale, "EDITED", token); }
                catch (InvalidOperationException error) when (error.GetType() == typeof(InvalidOperationException))
                { staleDiagnostic = new { exception = "InvalidOperationException" }; }
                if (staleDiagnostic is null) throw new InvalidOperationException("The stale selection unexpectedly succeeded.");
                var image = builder.GetPageContent(4, token).Elements.First(element => element.Kind == PdfContentElementKind.Image);
                var replacement = await LayerAuthoringSample.Image(builder, asynchronous, token).ConfigureAwait(false);
                var imageEdit = builder.ReplaceImage(image, replacement, token);
                var nested = builder.GetPageContent(1, token).Elements.First(element => element.Kind == PdfContentElementKind.Text && element.Text == "NESTED EDIT IMAGE PATH");
                var nestedEdit = builder.RemoveText(nested, token);
                var removal = builder.RemovePage(0, new PdfNavigationRemovalOptions { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
                var snapshots = Enumerable.Range(0, 4).Select(index => ContentInventorySample.Describe(builder.GetPageContent(index, token), token)).ToArray();
                journey = new { firstImport, secondImport, files, movedEdit, staleDiagnostic, imageEdit, nestedEdit, removal,
                    navigation = Navigation(builder.GetNavigation(token)), graph = builder.GetOptionalContent(token),
                    attachments = builder.GetAttachments(token), portfolio = PortfolioSample.View(builder.GetPortfolio(token)), snapshots,
                    note = "Native selection survives unrelated import/lazy graph observation and reorder. Resize/stamp invalidates old selections. Authored nested image alias remains owned by a live registered group while an unrelated page is removed. Metadata/attachments are adopted explicitly; output intents use compatible page import. These are unexecuted observations." };
            }
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var rewritten = await Observe(output, asynchronous, token).ConfigureAwait(false);
        output.Position = 0; using var revision = ContentInventorySample.Slab();
        var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true,
            DocumentInfo = new() { Title = "Edited content after typed revision", Author = "AM" }, PageRotations = [new(0, 180)] };
        var optionsRevision = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = ContentInventorySample.OutputLimit,
            MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 134_217_728,
            MaxWorkPerOperation = 100_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var report = asynchronous ? await PdfRevisionWriter.SaveAsync(output, revision, changes, OpenOptions(), optionsRevision, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(output, revision, changes, OpenOptions(), optionsRevision, token);
        var revised = await Observe(revision, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(revision.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
            journey, rewritten, revised, revision = report, repeatedSaveBytes = repeated.Length,
            note = "Full rewrite represents content edits; typed revision only changes supported Info/rotation and preserves untouched streams. No new revision content-edit API. Rendering, resource-sharing/byte/geometry assertions, redaction, sanitization, PDF/X conformance and performance evidence remain outside this unexecuted journey." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder();
        await ContentNestedSample.Author(builder, asynchronous, token).ConfigureAwait(false);
        var before = builder.GetPageContent(0, token);
        var selection = before.Elements.First(element => element.Kind == PdfContentElementKind.Text);
        if (control == "explicit-graph") builder.SetOptionalContent(builder.GetOptionalContent(token), token);
        if (control == "removed-page") builder.RemovePage(0, token);
        object? diagnostic = null;
        try { builder.ReplaceText(selection, control == "unmapped-rollback" ? "\u2603" : "EDITED", token); }
        catch (InvalidOperationException error) when ((control is "explicit-graph" or "removed-page") && error.GetType() == typeof(InvalidOperationException))
        { diagnostic = new { exception = "InvalidOperationException" }; }
        catch (PdfException error) when (control == "unmapped-rollback" && error.Operation == "ReplaceText"
            && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-024" && error.LimitName is null)
        { diagnostic = new { error.Code, error.FeatureId, error.Operation }; }
        if (diagnostic is null) throw new InvalidOperationException("The lifecycle refusal unexpectedly succeeded.");
        PdfContentEditReport? followup = control == "unmapped-rollback" ? builder.ReplaceText(selection, "EDITED", token) : null;
        return new { control, asynchronous, refused = true, diagnostic, followup,
            before = ContentInventorySample.Describe(before, token),
            after = control == "removed-page" ? null : ContentInventorySample.Describe(builder.GetPageContent(0, token), token),
            note = "Unmapped candidate failure leaves the old selection available for a valid follow-up by contract. Explicit graph replacement/page removal stale it. Setup outside narrow catches; no comparisons or requests ran." };
    }
}
