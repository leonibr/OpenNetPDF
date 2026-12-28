namespace OpenNetPdf.Samples.Web;

internal static class FormAssemblySample
{
    internal static readonly string[] Recipes = ["all-types", "layered-edits", "widget-removal",
        "widgetless-projection", "replace-remove", "private-revision"];
    internal static readonly string[] Controls = ["partial-field", "collision", "scale-nozoom",
        "remove-ordinal", "repeat-ordinal", "widgets-cap", "revision-widget-removal"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(bool widgetCap = false) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 16, MaxIndirectObjects = 2048,
        MaxFormFields = 256, MaxFormWidgets = widgetCap ? 1 : 256, MaxFormDepth = 32, MaxFormOptions = 2048,
        MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 262_144, MaxFormNodes = 32_768,
        MaxOptionalContentGroups = 16, MaxOptionalContentMemberships = 16, MaxOptionalContentConfigurations = 8,
        MaxOptionalContentNodes = 4096, MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxNavigationNodes = 4096, MaxNavigationDepth = 32, MaxNavigationTextBytes = 65_536, MaxLinksPerPage = 64,
        MaxPatterns = 32, MaxTransparencyGroups = 32, MaxSoftMasks = 32,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 65_536,
        MaxContentBytesPerStream = 262_144, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 8, MaxIndirectObjects = 2048,
        MaxFormFields = 256, MaxFormWidgets = 256, MaxFormDepth = 32, MaxFormOptions = 2048,
        MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 262_144, MaxFormNodes = 32_768,
        MaxOptionalContentGroups = 16, MaxOptionalContentMemberships = 16, MaxOptionalContentConfigurations = 8,
        MaxOptionalContentNodes = 4096, MaxOptionalContentDepth = 32, MaxOptionalContentTextBytes = 65_536,
        MaxNavigationNodes = 4096, MaxNavigationDepth = 32, MaxNavigationTextBytes = 65_536, MaxLinksPerPage = 64,
        MaxTokenBytes = 65_536, MaxCollectionEntries = 16_384, MaxDirectNesting = 64, MaxReferenceTraversalDepth = 64,
        MaxPatterns = 32, MaxTransparencyGroups = 32, MaxSoftMasks = 32,
        MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = 262_144, MaxLifetimeContentBytes = 4_194_304,
        MaxAccountedStorageBytes = 134_217_728, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 1_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfImportOptions ImportOptions(string prefix) => new()
    {
        FormFieldNamePrefix = prefix, MaxPagesPerImport = 8, MaxClosureObjects = 2048,
        MaxCopiedBytes = 2_097_152, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRevisionSaveOptions RevisionOptions() => new()
    {
        LeaveOpen = true, MaxOutputBytes = ContentInventorySample.OutputLimit, MaxChangedObjects = 128,
        MaxRevisions = 4, MaxAccountedStorageBytes = 134_217_728,
        MaxWorkPerOperation = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static Stream Fixture(string name) => typeof(FormAssemblySample).Assembly
        .GetManifestResourceStream($"sample-forms/{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original form lifecycle input is missing.");
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
    }
    private static async Task<PdfForm?> Read(PdfDocument document, bool asynchronous, CancellationToken token)
        => asynchronous ? await document.GetFormAsync(token).ConfigureAwait(false) : document.GetForm(token);
    private static object Snapshot(PdfDocumentBuilder builder, CancellationToken token) => new
    {
        form = FormInventorySample.Project(builder.GetForm(token)),
        navigation = ContentAssemblySample.Navigation(builder.GetNavigation(token)),
        optionalContent = builder.GetOptionalContent(token)
    };
    private static async Task<object> Observe(Stream input, bool asynchronous, CancellationToken token)
    {
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfForm? form; PdfNavigation navigation; PdfOptionalContent optionalContent; PdfDocumentInfo? info;
        PdfPageInfo[] pages;
        try
        {
            form = await Read(document, asynchronous, token).ConfigureAwait(false);
            navigation = asynchronous ? await document.GetNavigationAsync(token).ConfigureAwait(false) : document.GetNavigation(token);
            optionalContent = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false) : document.GetOptionalContent(token);
            info = document.GetDocumentInfo(token); pages = new PdfPageInfo[document.PageCount];
            for (int i = 0; i < pages.Length; i++) { token.ThrowIfCancellationRequested(); pages[i] = document.GetPageInfo(i, token); }
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        return new { form = FormInventorySample.Project(form), navigation = ContentAssemblySample.Navigation(navigation),
            optionalContent, info, pages };
    }
    private static async Task<PdfNavigationImportReport> Import(PdfDocumentBuilder builder, PdfDocument source,
        int[] pages, string prefix, bool asynchronous, CancellationToken token)
    {
        var navigation = new PdfNavigationImportOptions { DestinationNamePrefix = prefix + "/",
            MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences };
        return asynchronous ? await builder.ImportPagesWithNavigationAsync(source, pages, navigation, ImportOptions(prefix), token).ConfigureAwait(false)
            : builder.ImportPagesWithNavigation(source, pages, navigation, ImportOptions(prefix), token);
    }
    private static async Task PlainImport(PdfDocumentBuilder builder, PdfDocument source, int[] pages,
        string prefix, bool asynchronous, CancellationToken token)
    {
        if (asynchronous) await builder.ImportPagesAsync(source, pages, ImportOptions(prefix), token).ConfigureAwait(false);
        else builder.ImportPages(source, pages, ImportOptions(prefix), token);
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
            using var input = Fixture(recipe == "all-types" ? "assembly-all-types" : "assembly-layered");
            var source = await Open(input, asynchronous, token).ConfigureAwait(false);
            PdfForm? original; PdfNavigationImportReport first; PdfNavigationImportReport? second = null;
            try
            {
                original = await Read(source, asynchronous, token).ConfigureAwait(false);
                int[] selection = recipe == "all-types" ? [1, 0, 1] : recipe == "layered-edits" ? [1, 0, 1, 2]
                    : recipe == "widgetless-projection" ? [2] : [0, 1, 2];
                first = await Import(builder, source, selection, "first", asynchronous, token).ConfigureAwait(false);
                if (recipe is "all-types" or "layered-edits")
                    second = await Import(builder, source, recipe == "all-types" ? [0, 1] : [0, 1, 2], "second", asynchronous, token).ConfigureAwait(false);
                builder.SetDocumentInfo(source.GetDocumentInfo(token), token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            input.Dispose();
            var imported = Snapshot(builder, token); object? boxOnly = null, replaced = null, removed = null;
            if (recipe is "all-types" or "layered-edits")
            {
                var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                builder.ReorderPages(recipe == "all-types" ? [4, 2, 3, 1, 0] : [6, 5, 4, 3, 2, 1, 0], token);
                int edited = recipe == "all-types" ? 0 : 5;
                builder.SetPageRotation(edited, 90, token); builder.SetPageCropBox(edited, new(0, 0, 180, 180), token);
                builder.ResizePage(edited, new(220, 220), PdfPageResizeMode.BoxOnly, token); boxOnly = Snapshot(builder, token);
                builder.ResizePage(edited, new(110, 110), PdfPageResizeMode.ScaleContent, token);
                builder.AddTextStamp(edited, font, "FORM UNDERLAY", new() { X = 8, Y = 90, FontSize = 9, Layer = PdfStampLayer.Underlay }, token);
                builder.AddTextStamp(1, font, "FORM OVERLAY", new() { X = 8, Y = 180, FontSize = 9 }, token);
                if (recipe == "layered-edits")
                    builder.RemovePage(1, new() { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
            }
            else if (recipe == "widget-removal")
            {
                builder.RemovePage(0, new() { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
                builder.RemovePage(0, new() { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
            }
            else if (recipe == "replace-remove")
            {
                var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("replacement", new(font))
                    { Value = "Explicit whole-form replacement", Widgets = [new(0, new(20, 20, 120, 40))] }]), token);
                replaced = Snapshot(builder, token); builder.SetForm(null, token); removed = Snapshot(builder, token);
            }
            journey = new { source = FormInventorySample.Project(original), first, second, imported, boxOnly, replaced, removed,
                final = Snapshot(builder, token), note = "Source reader and input closed before all destination edits and saves. Prefixes are explicit single partial names. Repeated selected occurrences share one logical transaction field; the second transaction has independent prefixed fields. No equality, geometry or appearance assertions." };
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var rewritten = await Observe(output, asynchronous, token).ConfigureAwait(false);
        if (recipe == "private-revision")
        {
            using var revised = ContentInventorySample.Slab(); output.Position = 0;
            var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true,
                DocumentInfo = new() { Title = "Form lifecycle after typed revision", Author = "AM" },
                PageRotations = [new(0, 180)], RemovePages = [2] };
            var report = asynchronous ? await PdfRevisionWriter.SaveAsync(output, revised, changes, OpenOptions(), RevisionOptions(), token).ConfigureAwait(false)
                : PdfRevisionWriter.Save(output, revised, changes, OpenOptions(), RevisionOptions(), token);
            var afterRevision = await Observe(revised, asynchronous, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new(revised.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
                journey, rewritten, afterRevision, revision = report, repeatedSaveBytes = repeated.Length,
                note = "Typed Info/rotation revision removes only the blank page without widgets. Private native password V/DV/RV/DS and ordinary rich data are retained, while reports redact password values and rich data. Download contains synthetic private examples and historical original bytes; redaction, hiding and revision are not secure erasure." });
        }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
            journey, rewritten, repeatedSaveBytes = repeated.Length,
            note = "Page edits preserve values and native AP mapping without filling, flattening or appearance regeneration. Removing widgets retains logical fields and nonvisual values/defaults; widgetless fields are included once per import transaction. SetForm(null) explicitly removes current form data, not historical copies or unrelated page content. Fixed downloads may contain synthetic private password/rich data. Snapshots and repeated saves are unexecuted observations." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        if (control == "revision-widget-removal") return await RevisionControl(asynchronous, token).ConfigureAwait(false);
        using var builder = Builder(control == "widgets-cap");
        using var input = Fixture(control is "remove-ordinal" or "repeat-ordinal" ? "all-types" : control == "scale-nozoom" ? "assembly-nozoom" : "assembly-layered");
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try
        {
            _ = await Read(source, asynchronous, token).ConfigureAwait(false);
            if (control == "widgets-cap")
            {
                builder.AddPage(new(200, 200));
                var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("initial", new(font))
                    { Value = "Initial", Widgets = [new(0, new(20, 20, 120, 40))] }]), token);
            }
            else await PlainImport(builder, source, control == "partial-field" ? [2]
                : control is "remove-ordinal" or "repeat-ordinal" ? [0, 1] : [0, 1, 2], "baseline", asynchronous, token).ConfigureAwait(false);
            if (control is "scale-nozoom" or "remove-ordinal")
            { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); source = null!; input.Dispose(); }
            var before = Snapshot(builder, token);
            string operation = control == "scale-nozoom" ? "ResizePage" : control == "remove-ordinal" ? "RemovePage"
                : asynchronous ? "ImportPagesAsync" : "ImportPages";
            object? diagnostic = null;
            try
            {
                if (control == "scale-nozoom") builder.ResizePage(1, new(100, 100), PdfPageResizeMode.ScaleContent, token);
                else if (control == "remove-ordinal") builder.RemovePage(0, new() { MissingTargets = PdfNavigationMissingTargetPolicy.DropReferences }, token);
                else await PlainImport(builder, source, control == "partial-field" ? [0] : control == "repeat-ordinal" ? [1, 0, 1] : [0, 1, 2],
                    control == "collision" ? "baseline" : "candidate", asynchronous, token).ConfigureAwait(false);
            }
            catch (InvalidOperationException error) when (control == "collision" && error.GetType() == typeof(InvalidOperationException))
            { diagnostic = new { exception = error.GetType().Name }; }
            catch (PdfException error) when (control != "collision" && error.Operation == operation
                && error.Code == (control == "widgets-cap" ? "ResourceLimitExceeded" : "UnsupportedFeature")
                && error.FeatureId == (control == "widgets-cap" ? "PDF-080" : "PDF-041")
                && error.LimitName == (control == "widgets-cap" ? "MaxFormWidgets" : null))
            { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            if (diagnostic is null) throw new InvalidOperationException("The form lifecycle refusal unexpectedly succeeded.");
            return new { control, asynchronous, refused = true, diagnostic, before, after = Snapshot(builder, token),
                note = "Valid baseline established outside the exact candidate catch. Partial-field projection, ambiguous repeated prefix, affected widget scale, ordinal button removal or aggregate widget ceiling refuses before publication. Before/after are observations without comparisons; unrelated failures/cancellation propagate." };
        }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }
    private static async Task<object> RevisionControl(bool asynchronous, CancellationToken token)
    {
        // Use a fixed authored form without optional-content catalog state so
        // the signature-impact guard does not mask the widget-removal boundary.
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab();
        using (var builder = Builder())
        {
            builder.AddPage(new(200, 200)); builder.AddPage(new(200, 200));
            var font = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            builder.SetForm(new([new PdfTextFieldDefinition("revision.widget", new(font, 12))
                { Value = "Retained form data", Widgets = [new(0, new(20, 20, 180, 60))] }]), token);
            await ContentInventorySample.Save(builder, input, asynchronous, token).ConfigureAwait(false);
        }
        var before = await Observe(input, asynchronous, token).ConfigureAwait(false); input.Position = 0;
        var changes = new PdfRevisionChanges { RemovePages = [0] };
        try
        {
            if (asynchronous) await PdfRevisionWriter.SaveAsync(input, output, changes, OpenOptions(), RevisionOptions(), token).ConfigureAwait(false);
            else PdfRevisionWriter.Save(input, output, changes, OpenOptions(), RevisionOptions(), token);
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-004"
            && error.Operation == (asynchronous ? "SaveRevisionAsync" : "SaveRevision") && error.LimitName is null)
        {
            var after = await Observe(input, asynchronous, token).ConfigureAwait(false);
            return new { control = "revision-widget-removal", asynchronous, refused = true,
                diagnostic = new { error.Code, error.FeatureId, error.Operation }, before, after, outputBytes = output.Length,
                note = "Valid admitted source before the typed revision catch. Removing a widget page needs field-tree editing outside this revision API. Existing revision diagnostic wrapping uses PDF-004; no output-length or equality assertion. Historical/private native data is not erased." };
        }
        throw new InvalidOperationException("The widget-page revision refusal unexpectedly succeeded.");
    }
}
