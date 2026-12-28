namespace OpenNetPdf.Samples.Web;

internal static partial class StructureObjectsSample
{
    internal static readonly string[] Recipes = ["annotation-note", "annotation-link", "annotation-widget", "image", "same-page-repeat", "multi-page", "transparency-group", "nested-image", "native-mixed", "native-form", "source-close", "page-lifecycle", "repeated-import"];
    internal static readonly string[] Controls = ["wrong-owner", "wrong-role", "duplicate-association", "duplicate-page", "missing-render-page", "draw-extra-page", "remove-associated-page", "object-quota", "inverse-array", "inverse-owner", "extra-render", "overlap", "duplicate-objr", "component-cut", "id-collision"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(bool cap = false) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 8, MaxFonts = 2, MaxImages = 4, MaxIndirectObjects = 4096,
        MaxStructureElements = 128, MaxStructureNodes = 16_384, MaxStructureDepth = 24,
        MaxStructureContentItems = cap ? 1 : 256, MaxStructureTextBytes = 65_536, MaxStructureParentTreeEntries = 512,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768, MaxAnnotationPoints = 16_384,
        MaxAnnotationTextBytes = 262_144, MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxContentCommandsPerPage = 16_384, MaxContentBytesPerStream = 1_048_576,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 8, MaxIndirectObjects = 4096,
        MaxStructureElements = 128, MaxStructureNodes = 16_384, MaxStructureDepth = 24,
        MaxStructureContentItems = 256, MaxStructureTextBytes = 65_536, MaxStructureParentTreeEntries = 512,
        MaxAnnotationsPerPage = 64, MaxAnnotationNodes = 32_768, MaxAnnotationPoints = 16_384,
        MaxAnnotationTextBytes = 262_144, MaxAnnotationAppearanceBytes = 1_048_576, MaxAnnotationDepth = 32,
        MaxCollectionEntries = 8192, MaxTokenBytes = 16_384, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 64,
        MaxContentOperatorsPerPage = 16_384, MaxContentBytesPerStream = 1_048_576,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);

    private static Task<PdfImage> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
        => CodecSample.Register(builder, "jpeg-baseline", "rgb", asynchronous, token);

    private static PdfStructureElement Document(PdfDocumentBuilder builder, CancellationToken token)
        => builder.AddStructureElement(new("Document") { Language = "en-GB", Title = "Explicit whole-object relationships" }, null, token);

    private static PdfStructureElement Figure(PdfDocumentBuilder builder, PdfStructureElement parent, CancellationToken token)
        => builder.AddStructureElement(new("Figure") { AlternateDescription = "A fixed sample graphic supplied by the caller" }, parent, token);

    private static async Task Author(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        var first = builder.AddPage(PdfPageSize.Letter); var second = builder.AddPage(PdfPageSize.Letter);
        if (recipe.StartsWith("annotation-", StringComparison.Ordinal)) {
            if (recipe == "annotation-link") builder.SetPageLinks(0, [new(new(40, 650, 240, 680), new PdfUriTarget("https://example.org/inert"))], token);
            else if (recipe == "annotation-widget") {
                var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("fixed.structure.field", new(font, 12)) {
                    Value = "Independent field value", Widgets = [new(0, new(40, 650, 260, 685))]
                }]), token);
            }
            else builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(40, 650, 64, 674)) {
                Contents = "A caller-authored note", Popup = new(new(90, 480, 300, 640))
            }, token);
            var annotations = builder.GetAnnotations(0, token);
            int index = annotations.Items.Single(item => recipe switch {
                "annotation-link" => item is PdfLinkAnnotationInfo,
                "annotation-widget" => item is PdfWidgetAnnotationInfo,
                _ => item is PdfTextAnnotationInfo
            }).Index;
            var parent = Document(builder, token);
            var element = builder.AddStructureElement(new(recipe switch { "annotation-link" => "Link", "annotation-widget" => "Form", _ => "Annot" }), parent, token);
            builder.AssociateStructureAnnotation(element, 0, index, token);
            return;
        }
        if (recipe == "transparency-group") {
            var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 100), Isolated = true, BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb }, token);
            recording.SetFillRgb(.1m, .35m, .8m, token); recording.MoveTo(10, 10, token);
            recording.LineTo(90, 10, token); recording.LineTo(50, 90, token); recording.ClosePath(token); recording.Fill(PdfFillRule.Nonzero, token);
            var group = recording.Complete(token); first.DrawTransparencyGroup(group, 1, 0, 0, 1, 50, 500, token);
            var parent = Document(builder, token); var figure = Figure(builder, parent, token);
            builder.AssociateStructureTransparencyGroup(figure, group, [0], token); return;
        }
        var image = await Image(builder, asynchronous, token).ConfigureAwait(false);
        if (recipe == "nested-image") {
            var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 100), Isolated = true, BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb }, token);
            recording.DrawImage(image, 10, 10, 80, 80, token);
            var group = recording.Complete(token); first.DrawTransparencyGroup(group, 1, 0, 0, 1, 50, 500, token);
        }
        else first.DrawImage(image, 50, 500, 100, 100, token);
        if (recipe == "same-page-repeat") first.DrawImage(image, 250, 500, 100, 100, token);
        bool multi = recipe is "multi-page" or "source-close" or "page-lifecycle" or "repeated-import";
        if (multi) second.DrawImage(image, 50, 500, 100, 100, token);
        var document = Document(builder, token); var item = Figure(builder, document, token);
        builder.AssociateStructureImage(item, image, multi ? [0, 1] : [0], token);
    }

    private static object ProjectAnnotations(PdfPageAnnotations page) => new {
        page.PageIndex, items = page.Items.Select(item => new { item.Index, kind = item.GetType().Name, item.Rectangle, item.Flags, item.Appearance }).ToArray()
    };

    private static object Snapshot(PdfDocumentBuilder builder, int count, CancellationToken token)
    {
        var annotations = new object[count];
        for (int i = 0; i < count; i++) { token.ThrowIfCancellationRequested(); annotations[i] = ProjectAnnotations(builder.GetAnnotations(i, token)); }
        return new { structure = StructureFoundationSample.Project(builder.GetStructure(token)), annotations };
    }

    private static async Task<object> Snapshot(PdfDocument source, bool asynchronous, CancellationToken token)
    {
        var structure = asynchronous ? await source.GetStructureAsync(token).ConfigureAwait(false) : source.GetStructure(token);
        var annotations = new object[source.PageCount];
        for (int i = 0; i < annotations.Length; i++) annotations[i] = ProjectAnnotations(asynchronous
            ? await source.GetAnnotationsAsync(i, token).ConfigureAwait(false) : source.GetAnnotations(i, token));
        return new { structure = StructureFoundationSample.Project(structure), annotations };
    }

    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] selection, bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions { MaxPagesPerImport = 8, MaxCopiedBytes = 4_194_304, MaxClosureObjects = 4096, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
        if (asynchronous) await builder.ImportPagesAsync(source, selection, options, token).ConfigureAwait(false);
        else builder.ImportPages(source, selection, options, token);
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        object? original = null; object before, after; int pages = 2;
        using (var builder = Builder()) {
            if (recipe.StartsWith("native-", StringComparison.Ordinal) || recipe is "source-close" or "page-lifecycle" or "repeated-import") {
                if (recipe.StartsWith("native-", StringComparison.Ordinal)) {
                    byte[] bytes = NativeInput(recipe);
                    if (asynchronous) await input.WriteAsync(bytes.AsMemory(), token).ConfigureAwait(false); else input.Write(bytes);
                }
                else using (var author = Builder()) { await Author(author, recipe, asynchronous, token).ConfigureAwait(false); await ContentInventorySample.Save(author, input, asynchronous, token).ConfigureAwait(false); }
                input.Position = 0; var source = await Open(input, asynchronous, token).ConfigureAwait(false);
                try {
                    original = await Snapshot(source, asynchronous, token).ConfigureAwait(false);
                    int[] selection = recipe == "repeated-import" ? [0, 1, 0, 1] : [0, 1]; pages = selection.Length;
                    await Import(builder, source, selection, asynchronous, token).ConfigureAwait(false);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
                input.Dispose();
            }
            else await Author(builder, recipe, asynchronous, token).ConfigureAwait(false);
            before = Snapshot(builder, pages, token);
            if (recipe == "page-lifecycle") {
                builder.ReorderPages([1, 0], token); builder.SetPageRotation(0, 90, token);
                builder.SetPageCropBox(0, new(10, 20, 590, 760), token);
                builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            }
            after = Snapshot(builder, pages, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, original, before, after, reopened, repeatedReopened,
            repeatedSaveBytes = repeated.Length,
            qualification = "Fixed caller-authored relationships and original native inputs. Objects are placed before association. One scalar owner covers repeated same-page renderings; snapshots expose dense local object identities, not output numbers or editing handles. Sources/builders close before reopened observations. No assertions, rendering, accessibility, PDF/UA or release claim; URI and form data remain inert." });
    }

    private static async Task<object> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0; var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try { return await Snapshot(source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }
}
