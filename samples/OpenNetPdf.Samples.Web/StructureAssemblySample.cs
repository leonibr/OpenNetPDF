namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAssemblySample
{
    internal static readonly string[] Recipes = ["partial", "unequal-repeat", "reversed", "empty-branches", "sparse", "no-page-root", "unused-resource-cut", "remove-page", "remove-all", "stable-handle", "form-domain", "appearance-all-slots", "appearance-widget", "appearance-states", "navigation-drop-link"];
    internal static readonly string[] Controls = ["default-component-cut", "default-unequal-repeat", "repeated-id", "existing-id", "language-conflict", "mark-conflict", "role-conflict", "elements-cap", "inverse-cap", "default-page-removal", "retired-group", "navigation-refuse-target", "navigation-drop-locked"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(string? cap = null) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 8, MaxFonts = 4, MaxImages = 4, MaxIndirectObjects = 8192,
        MaxStructureElements = cap == "elements-cap" ? 1 : 256, MaxStructureNodes = 32768,
        MaxStructureDepth = 24, MaxStructureContentItems = 512, MaxStructureTextBytes = 131072,
        MaxStructureParentTreeEntries = cap == "inverse-cap" ? 2 : 1024,
        MaxAnnotationsPerPage = 32, MaxAnnotationNodes = 32768, MaxAnnotationPoints = 8192,
        MaxAnnotationAppearanceBytes = 1048576, MaxAnnotationTextBytes = 262144, MaxAnnotationDepth = 32,
        MaxContentCommandsPerPage = 16384, MaxContentBytesPerStream = 1048576,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1600000000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 8, MaxIndirectObjects = 8192,
        MaxStructureElements = 256, MaxStructureNodes = 32768, MaxStructureDepth = 24,
        MaxStructureContentItems = 512, MaxStructureTextBytes = 131072, MaxStructureParentTreeEntries = 1024,
        MaxAnnotationsPerPage = 32, MaxAnnotationNodes = 32768, MaxAnnotationPoints = 8192,
        MaxAnnotationAppearanceBytes = 1048576, MaxAnnotationTextBytes = 262144, MaxAnnotationDepth = 32,
        MaxCollectionEntries = 16384, MaxTokenBytes = 16384, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 64,
        MaxContentOperatorsPerPage = 16384, MaxContentBytesPerStream = 1048576,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1600000000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token) => asynchronous
        ? PdfDocument.OpenAsync(input, OpenOptions(), token) : Task.FromResult(PdfDocument.Open(input, OpenOptions(), token));

    private static Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] pages, bool asynchronous,
        CancellationToken token, bool project = true, string prefix = "assembly")
    {
        var options = new PdfImportOptions {
            Structure = project ? PdfStructureImportMode.ProjectSelectedPages : PdfStructureImportMode.RequireClosedComponents,
            FormFieldNamePrefix = prefix,
            MaxPagesPerImport = 8, MaxCopiedBytes = 8388608, MaxClosureObjects = 4096,
            MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60)
        };
        if (asynchronous) return builder.ImportPagesAsync(source, pages, options, token);
        builder.ImportPages(source, pages, options, token); return Task.CompletedTask;
    }

    private static object? Project(PdfStructure? structure) => structure is null ? null : new {
        structure.DocumentLanguage, structure.MarkInfo, structure.RoleMap, roots = structure.RootElements.Select(Element).ToArray()
    };
    private static object Element(PdfStructureElementInfo element) => new {
        element.Index, element.Role, element.ResolvedStandardRole, storedPage = element.PageIndex,
        element.Title, element.Language, element.AlternateDescription, element.ActualText, element.ExpandedText,
        idBytes = element.ElementId?.ToArray(), children = element.Children.Select(Item).ToArray()
    };
    private static object Item(PdfStructureItem item) => item switch {
        PdfStructureElementInfo element => Element(element),
        PdfStructureMarkedContentInfo content => new {
            kind = "MCID", content.PageIndex, content.MarkedContentId, scope = content.Scope.ToString(),
            content.StreamIndex, content.AnnotationIndex, appearanceKind = content.AppearanceKind?.ToString(),
            appearanceStateNameBytes = content.AppearanceStateName?.ToArray()
        },
        PdfStructureObjectReferenceInfo reference => new {
            kind = "OBJR", reference.PageIndex, objectKind = reference.Kind.ToString(), reference.AnnotationIndex, reference.ObjectIndex
        },
        _ => throw new InvalidOperationException("Unknown structure snapshot item.")
    };
    private static object Annotations(PdfPageAnnotations annotations) => new {
        annotations.PageIndex, items = annotations.Items.Select(item => new {
            item.Index, kind = item.GetType().Name, item.Rectangle, item.Appearance
        }).ToArray()
    };
    private static object Snapshot(PdfDocumentBuilder builder, int pageCount, CancellationToken token) => new {
        pageCount, structure = Project(builder.GetStructure(token)),
        annotations = Enumerable.Range(0, pageCount).Select(index => Annotations(builder.GetAnnotations(index, token))).ToArray(),
        formPresent = builder.GetForm(token) is not null
    };
    private static async Task<object> Snapshot(PdfDocument source, bool asynchronous, CancellationToken token)
    {
        var structure = asynchronous ? await source.GetStructureAsync(token).ConfigureAwait(false) : source.GetStructure(token);
        var annotations = new object[source.PageCount];
        for (int i = 0; i < annotations.Length; i++) annotations[i] = Annotations(asynchronous
            ? await source.GetAnnotationsAsync(i, token).ConfigureAwait(false) : source.GetAnnotations(i, token));
        bool form = (asynchronous ? await source.GetFormAsync(token).ConfigureAwait(false) : source.GetForm(token)) is not null;
        return new { pageCount = source.PageCount, structure = Project(structure), annotations, formPresent = form };
    }
    private static async Task<object> Reopen(Stream output, bool asynchronous, CancellationToken token)
    {
        output.Position = 0; var source = await Open(output, asynchronous, token).ConfigureAwait(false);
        try { return await Snapshot(source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var second = ContentInventorySample.Slab();
        object? original = null, retainedSnapshotAfterMutation = null, handleObservation = null, navigationReport = null; object before, after;
        using (var builder = Builder()) {
            int pageCount;
            if (recipe == "stable-handle") {
                var first = builder.AddPage(PdfPageSize.Letter); var remaining = builder.AddPage(PdfPageSize.Letter);
                var root = builder.AddStructureElement(new("Document") { Language = "en-GB", Title = "Stable live handles" }, null, token);
                var child = builder.AddStructureElement(new("P") { Title = "Retained after its final content page is removed" }, root, token);
                first.BeginStructure(child, token); first.MoveTo(30, 30, token); first.LineTo(80, 30, token); first.Stroke(token); first.EndStructure(token);
                var old = builder.GetStructure(token); before = Snapshot(builder, 2, token);
                builder.RemovePage(0, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token);
                remaining.BeginStructure(child, token); remaining.MoveTo(40, 40, token); remaining.LineTo(90, 40, token); remaining.Stroke(token); remaining.EndStructure(token);
                retainedSnapshotAfterMutation = Project(old); handleObservation = "The original child handle records a new MCID on the surviving page.";
                pageCount = 1;
            }
            else {
                byte[] bytes = recipe == "navigation-drop-link" ? StructureAppearanceFixtures.Create("link", linkToOtherPage: true)
                    : recipe == "appearance-states" ? StructureAppearanceFixtures.Create("inactive-states") : Native(recipe == "unused-resource-cut" ? "unused" : "plain");
                using var input = new MemoryStream(bytes, false); var source = await Open(input, asynchronous, token).ConfigureAwait(false);
                int[] selection = recipe switch {
                    "unequal-repeat" or "no-page-root" => [1, 0, 1], "reversed" => [1, 0],
                    "remove-page" or "remove-all" => [0, 1, 2], "navigation-drop-link" => [0, 1], "empty-branches" or "unused-resource-cut" => [2],
                    "form-domain" => [0, 0], "appearance-states" => [0, 0], _ => [1]
                };
                try {
                    original = await Snapshot(source, asynchronous, token).ConfigureAwait(false);
                    await Import(builder, source, selection, asynchronous, token).ConfigureAwait(false);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
                input.Dispose(); pageCount = selection.Length;
                var old = builder.GetStructure(token); before = Snapshot(builder, pageCount, token);
                if (recipe == "navigation-drop-link") {
                    navigationReport = builder.RemovePage(1, PdfStructurePageRemovalMode.ProjectRemainingPages,
                        new PdfNavigationRemovalOptions { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
                    pageCount--;
                }
                if (recipe == "remove-page") { builder.RemovePage(1, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token); pageCount--; }
                if (recipe == "remove-all") {
                    while (pageCount != 0) { builder.RemovePage(0, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token); pageCount--; }
                    handleObservation = new { zeroPageState = Snapshot(builder, 0, token), blankPageAddedForExistingSaveContract = true };
                    builder.AddPage(PdfPageSize.Letter); pageCount = 1;
                }
                if (recipe == "reversed") { builder.ReorderPages([1, 0], token); builder.SetPageRotation(0, 90, token); builder.SetPageCropBox(0, new(10, 20, 590, 770), token); }
                retainedSnapshotAfterMutation = Project(old);
            }
            after = Snapshot(builder, pageCount, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, second, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var secondReopened = await Reopen(second, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new {
            status = "Implemented — verification deferred", recipe, asynchronous, original, before, after,
            retainedSnapshotAfterMutation, handleObservation, navigationReport, reopened, secondReopened, secondSaveBytes = second.Length,
            qualification = "Original fixed sources; detached observations, no assertions. Explicit projection retains complete element metadata, including descriptions of excluded pages. It is not confidential-page extraction or secure erasure. Stored claims are not accessibility or PDF/UA results. Verification remains deferred."
        });
    }
}
