namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAppearanceSample
{
    internal static readonly string[] Recipes = [.. StructureAppearanceFixtures.Recipes, "source-close", "repeated-import", "page-lifecycle", "generated-widget-normal", "generated-widget-alternate", "generated-link-normal", "generated-link-form-stream-edit", "generated-annotation-normal"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 6, MaxIndirectObjects = 4096, MaxAnnotationsPerPage = 32,
        MaxStructureElements = 128, MaxStructureNodes = 8192, MaxStructureDepth = 24,
        MaxStructureContentItems = 256, MaxStructureTextBytes = 32768,
        MaxStructureParentTreeEntries = 512, MaxAnnotationNodes = 32768,
        MaxAnnotationPoints = 8192, MaxAnnotationAppearanceBytes = 1048576,
        MaxContentBytesPerStream = 131072, MaxContentCommandsPerPage = 8192,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1200000000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit,
        MaxPages = 6, MaxIndirectObjects = 4096, MaxAnnotationsPerPage = 32,
        MaxStructureElements = 128, MaxStructureNodes = 8192, MaxStructureDepth = 24,
        MaxStructureContentItems = 256, MaxStructureTextBytes = 32768,
        MaxStructureParentTreeEntries = 512, MaxAnnotationNodes = 32768,
        MaxAnnotationPoints = 8192, MaxAnnotationAppearanceBytes = 1048576,
        MaxContentBytesPerStream = 131072, MaxContentOperatorsPerPage = 8192,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1200000000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
    {
        if (input.CanSeek) input.Position = 0;
        return asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
    }

    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source,
        int[] selection, bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions
        {
            MaxPagesPerImport = 4, MaxCopiedBytes = 4194304,
            MaxClosureObjects = 2048, MaxReferenceDepth = 48,
            Deadline = TimeSpan.FromSeconds(60)
        };
        if (asynchronous) await builder.ImportPagesAsync(source, selection, options, token).ConfigureAwait(false);
        else builder.ImportPages(source, selection, options, token);
    }

    private static object Snapshot(PdfDocumentBuilder builder, int pages, CancellationToken token) => new
    {
        structure = Project(builder.GetStructure(token)),
        annotations = Enumerable.Range(0, pages).Select(i => AnnotationFacts(builder.GetAnnotations(i, token))).ToArray()
    };

    private static async Task<object> Snapshot(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var structure = asynchronous ? await document.GetStructureAsync(token).ConfigureAwait(false) : document.GetStructure(token);
        var annotations = new object[document.PageCount];
        for (int i = 0; i < annotations.Length; i++) annotations[i] = AnnotationFacts(asynchronous
            ? await document.GetAnnotationsAsync(i, token).ConfigureAwait(false) : document.GetAnnotations(i, token));
        return new { structure = Project(structure), annotations };
    }

    private static object? Project(PdfStructure? value) => value is null ? null : new
    {
        value.DocumentLanguage, value.MarkInfo, value.RoleMap,
        roots = value.RootElements.Select(Element).ToArray()
    };

    private static object Element(PdfStructureElementInfo value) => new
    {
        value.Index, value.Role, value.ResolvedStandardRole, value.PageIndex,
        value.Title, value.Language, value.AlternateDescription, value.ActualText,
        value.ExpandedText, idBytes = value.ElementId?.ToArray(),
        children = value.Children.Select(Item).ToArray()
    };

    private static object Item(PdfStructureItem value) => value switch
    {
        PdfStructureElementInfo element => Element(element),
        PdfStructureMarkedContentInfo content => new
        {
            kind = "MCID", content.PageIndex, content.MarkedContentId,
            scope = content.Scope.ToString(), content.StreamIndex, content.AnnotationIndex,
            appearanceKind = content.AppearanceKind?.ToString(),
            appearanceStateNameBytes = content.AppearanceStateName?.ToArray()
        },
        PdfStructureObjectReferenceInfo reference => new
        {
            kind = "Object", reference.PageIndex, objectKind = reference.Kind.ToString(),
            reference.AnnotationIndex, reference.ObjectIndex
        },
        _ => throw new InvalidOperationException("Unknown structure snapshot item.")
    };

    private static object AnnotationFacts(PdfPageAnnotations value) => new
    {
        value.PageIndex,
        items = value.Items.Select(item => new
        {
            item.Index, kind = item.GetType().Name, item.Rectangle, item.Flags,
            item.Name, item.Contents, item.Appearance
        }).ToArray()
    };

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        if (recipe == "generated-widget-normal")
            return await RunGeneratedWidgetNormalAppearance(asynchronous, token).ConfigureAwait(false);
        if (recipe == "generated-widget-alternate")
            return await RunGeneratedWidgetAlternateAppearance(asynchronous, token).ConfigureAwait(false);
        if (recipe == "generated-link-normal")
            return await RunGeneratedLinkNormalAppearance(asynchronous, token).ConfigureAwait(false);
        if (recipe == "generated-link-form-stream-edit")
            return await RunGeneratedLinkFormStreamEdit(asynchronous, token).ConfigureAwait(false);
        if (recipe == "generated-annotation-normal")
            return await RunGeneratedAnnotationNormalAppearance(asynchronous, token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string fixture = recipe is "source-close" or "repeated-import" or "page-lifecycle" ? "all-slots" : recipe;
        using var input = new MemoryStream(StructureAppearanceFixtures.Create(fixture), false);
        using var first = ContentInventorySample.Slab(); using var second = ContentInventorySample.Slab();
        object original, before, after;
        using (var builder = Builder())
        {
            var source = await Open(input, asynchronous, token).ConfigureAwait(false);
            int[] selection = recipe == "repeated-import" ? [0, 0] : [0, 1];
            try
            {
                original = await Snapshot(source, asynchronous, token).ConfigureAwait(false);
                await Import(builder, source, selection, asynchronous, token).ConfigureAwait(false);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            input.Dispose();
            before = Snapshot(builder, selection.Length, token);
            if (recipe == "page-lifecycle")
            {
                builder.ReorderPages([1, 0], token);
                builder.SetPageRotation(1, 90, token);
                builder.SetPageCropBox(1, new(10, 20, 590, 760), token);
                builder.ResizePage(1, new(306, 396), PdfPageResizeMode.BoxOnly, token);
                builder.AddPage(PdfPageSize.Letter); builder.RemovePage(2, token);
            }
            after = Snapshot(builder, selection.Length, token);
            await ContentInventorySample.Save(builder, first, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, second, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(first, asynchronous, token).ConfigureAwait(false);
        var secondReopened = await Reopen(second, asynchronous, token).ConfigureAwait(false);
        return new(first.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous,
            original, before, after, reopened, secondReopened, secondSaveBytes = second.Length,
            note = "All AP slots and inactive states have independent lexical domains. AS does not discard semantics or prove viewer activation. AP stream and optional StmOwn identities are distinct. Sources and builders close before reopen; observations contain no output or accessibility assertions."
        });
    }

    private static async Task<Result> RunGeneratedWidgetNormalAppearance(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        using var importedOutput = ContentInventorySample.Slab();
        using var removedOutput = ContentInventorySample.Slab(); using var removedImportOutput = ContentInventorySample.Slab();
        object before, afterRegeneration, afterReplacement, afterReassociation, afterAppearanceScale, afterRemoval;
        string duplicateAssociationRefusal = "not observed";
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            const string fieldName = "structure.generated-appearance";
            builder.SetForm(new([new PdfTextFieldDefinition(fieldName, new(font, 12))
            {
                Value = "I", Widgets = [new(0, new(40, 650, 320, 690))]
            }]), token);
            PdfFormAppearanceOptions style = new()
            { Styles = [new(fieldName) { TextStyle = new(font, 12, .12m, .24m, .42m) }] };
            builder.FillForm([new PdfFormTextUpdate(fieldName, "I")], style, token);
            var widget = builder.GetAnnotations(0, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var form = builder.AddStructureElement(new("Form"), document, token);
            builder.AssociateStructureAnnotation(form, 0, widget.Index, token);
            builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, token);
            before = Snapshot(builder, 1, token);
            try { builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, token); }
            catch (InvalidOperationException error) when (error.Message == "This widget normal appearance is already structurally associated.")
            { duplicateAssociationRefusal = nameof(InvalidOperationException); }
            if (duplicateAssociationRefusal == "not observed")
                throw new InvalidOperationException("The duplicate appearance association unexpectedly succeeded.");

            builder.RegenerateFormAppearances(new()
            { Styles = [new(fieldName) { TextStyle = new(font, 14, .2m, .35m, .55m) }] }, token);
            afterRegeneration = Snapshot(builder, 1, token);

            builder.SetForm(new([new PdfTextFieldDefinition(fieldName, new(font, 12))
            {
                Value = "I", Widgets = [new(0, new(40, 650, 320, 690))]
            }]), token);
            afterReplacement = Snapshot(builder, 1, token);
            builder.FillForm([new PdfFormTextUpdate(fieldName, "I")],
                new() { Styles = [new(fieldName) { TextStyle = new(font, 14, .22m, .36m, .54m) }] }, token);
            var replacementWidget = builder.GetAnnotations(0, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
            builder.AssociateStructureWidgetNormalAppearance(form, 0, replacementWidget.Index, token);
            afterReassociation = Snapshot(builder, 1, token);
            builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            afterAppearanceScale = Snapshot(builder, 1, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
            builder.SetForm(null, token);
            afterRemoval = Snapshot(builder, 1, token);
            await ContentInventorySample.Save(builder, removedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        object imported;
        using (var destination = Builder())
        {
            var source = await Open(output, asynchronous, token).ConfigureAwait(false);
            try
            {
                await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false);
                imported = Snapshot(destination, 1, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            await ContentInventorySample.Save(destination, importedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedImport = await Reopen(importedOutput, asynchronous, token).ConfigureAwait(false);
        var reopenedRemoved = await Reopen(removedOutput, asynchronous, token).ConfigureAwait(false);
        object removedImported;
        using (var destination = Builder())
        {
            var source = await Open(removedOutput, asynchronous, token).ConfigureAwait(false);
            try
            {
                await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false);
                removedImported = Snapshot(destination, 1, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            await ContentInventorySample.Save(destination, removedImportOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedRemovedImport = await Reopen(removedImportOutput, asynchronous, token).ConfigureAwait(false);
        return new(removedOutput.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe = "generated-widget-normal", asynchronous,
            before, afterRegeneration, afterReplacement, afterReassociation, afterAppearanceScale, afterRemoval,
            reopened, repeatedReopened, imported, reopenedImport,
            reopenedRemoved, removedImported, reopenedRemovedImport, repeatedSaveBytes = repeated.Length,
            importedSaveBytes = importedOutput.Length, removedSaveBytes = removedOutput.Length,
            removedImportSaveBytes = removedImportOutput.Length,
            refusals = new { duplicateAssociation = duplicateAssociationRefusal },
            note = "The fixed Form widget receives a library-generated direct normal appearance, then an explicit Form OBJR and AP MCR. Regeneration remaps the MCR. Replacing the authored form preserves the Form OBJR and retires the old AP MCR; after filling the replacement, the caller explicitly associates its new AP. ScaleContent transforms the widget rectangle while preserving that AP stream and Form relationship. SetForm(null) atomically removes the final MCR and OBJR with the form while retaining the structure element. Sync/async save, reopen, source-closed import and repeated-save snapshots report each relationship change. This does not claim visual rendering, viewer state selection, accessibility or PDF/UA conformance."
        });
    }

    private static async Task<Result> RunGeneratedLinkNormalAppearance(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        using var importedOutput = ContentInventorySample.Slab();
        using var removedOutput = ContentInventorySample.Slab(); using var removedImportOutput = ContentInventorySample.Slab();
        object before, afterReplacement, afterPageLinksGrowth, afterPageLinksShrink, afterAppearanceScale, afterRemoval;
        string duplicateAssociationRefusal = "not observed";
        string linkCountChangeRefusal = "not observed";
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter);
            int annotationIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/fixed"),
                    "Caller-authored navigation link"))
            {
                Border = new(2, PdfAnnotationBorderStyle.Solid),
                Color = new([.1, .4, .7])
            }, token);
            int secondAnnotationIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
                new PdfLinkAnnotation(new(60, 480, 360, 530), new PdfUriTarget("https://example.org/second-fixed"),
                    "Second independently tagged navigation link")), token);
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var link = builder.AddStructureElement(new("Link"), document, token);
            builder.AssociateStructureAnnotation(link, 0, annotationIndex, token);
            builder.AssociateStructureLinkNormalAppearance(link, 0, annotationIndex, token);
            var secondLink = builder.AddStructureElement(new("Link"), document, token);
            builder.AssociateStructureAnnotation(secondLink, 0, secondAnnotationIndex, token);
            builder.AssociateStructureLinkNormalAppearance(secondLink, 0, secondAnnotationIndex, token);
            before = Snapshot(builder, 1, token);

            try { builder.AssociateStructureLinkNormalAppearance(link, 0, annotationIndex, token); }
            catch (InvalidOperationException error) when (error.GetType() == typeof(InvalidOperationException))
            { duplicateAssociationRefusal = nameof(InvalidOperationException); }
            if (duplicateAssociationRefusal == "not observed")
                throw new InvalidOperationException("The duplicate Link appearance association unexpectedly succeeded.");

            builder.ReplaceAnnotation(0, annotationIndex, new PdfLinkAnnotationDefinition(
                new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/replacement"),
                    "Replacement Link retains the semantic owner")), token);
            afterReplacement = Snapshot(builder, 1, token);

            builder.SetPageLinks(0,
            [
                new PdfLinkAnnotation(new(60, 540, 360, 590),
                    new PdfUriTarget("https://example.org/page-links-growth"),
                    "SetPageLinks keeps the tagged Link at index zero"),
                new PdfLinkAnnotation(new(60, 480, 360, 530),
                    new PdfUriTarget("https://example.org/page-links-second-growth"),
                    "SetPageLinks also remaps the second tagged Link at index one"),
                new PdfLinkAnnotation(new(380, 540, 560, 590),
                    new PdfUriTarget("https://example.org/added-one"), "Unassociated added Link one"),
                new PdfLinkAnnotation(new(60, 480, 240, 530),
                    new PdfUriTarget("https://example.org/added-two"), "Unassociated added Link two")
            ], token);
            afterPageLinksGrowth = Snapshot(builder, 1, token);

            builder.SetPageLinks(0,
            [
                new PdfLinkAnnotation(new(60, 540, 360, 590),
                    new PdfUriTarget("https://example.org/page-links-shrink"),
                    "The tagged Link remains in the retained prefix"),
                new PdfLinkAnnotation(new(60, 480, 360, 530),
                    new PdfUriTarget("https://example.org/page-links-second-shrink"),
                    "The second tagged Link also remains in the retained prefix"),
                new PdfLinkAnnotation(new(380, 540, 560, 590),
                    new PdfUriTarget("https://example.org/retained"), "One unassociated Link remains")
            ], token);
            afterPageLinksShrink = Snapshot(builder, 1, token);

            try { builder.SetPageLinks(0, [], token); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-043")
            { linkCountChangeRefusal = error.Code; }
            if (linkCountChangeRefusal == "not observed")
                throw new InvalidOperationException("Removing the associated Link through a count-changing SetPageLinks unexpectedly succeeded.");

            builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            afterAppearanceScale = Snapshot(builder, 1, token);

            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
            builder.RemoveAnnotation(0, annotationIndex, token);
            afterRemoval = Snapshot(builder, 1, token);
            await ContentInventorySample.Save(builder, removedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        object imported;
        using (var destination = Builder())
        {
            var source = await Open(output, asynchronous, token).ConfigureAwait(false);
            try
            {
                await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false);
                imported = Snapshot(destination, 1, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            await ContentInventorySample.Save(destination, importedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedImport = await Reopen(importedOutput, asynchronous, token).ConfigureAwait(false);
        var reopenedRemoved = await Reopen(removedOutput, asynchronous, token).ConfigureAwait(false);
        object removedImported;
        using (var destination = Builder())
        {
            var source = await Open(removedOutput, asynchronous, token).ConfigureAwait(false);
            try
            {
                await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false);
                removedImported = Snapshot(destination, 1, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            await ContentInventorySample.Save(destination, removedImportOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedRemovedImport = await Reopen(removedImportOutput, asynchronous, token).ConfigureAwait(false);
        return new(removedOutput.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe = "generated-link-normal", asynchronous,
            before, afterReplacement, afterPageLinksGrowth, afterPageLinksShrink, afterAppearanceScale,
            afterRemoval, reopened, repeatedReopened, imported, reopenedImport,
            reopenedRemoved, removedImported, reopenedRemovedImport,
            repeatedSaveBytes = repeated.Length, importedSaveBytes = importedOutput.Length,
            removedSaveBytes = removedOutput.Length, removedImportSaveBytes = removedImportOutput.Length,
            refusals = new { duplicateAssociation = duplicateAssociationRefusal,
                changePageLinkCount = linkCountChangeRefusal },
            note = "The caller supplies Link semantics and the target; the builder adds an MCID-0 MCR to each generated normal appearance stream. Same-subtype ReplaceAnnotation and SetPageLinks growth/trailing shrink remap multiple AP MCRs while preserving each Link OBJR and /K position, provided every tagged Link remains at its original index. ScaleContent scales the associated Link rectangles while retaining their AP stream and structure relationships. Removing an associated position, page removal and other unsupported geometry changes remain refused. Sync/async saves, source-closed import, repeated saves, and reopened snapshots report the relationship changes. This does not claim visual rendering, viewer-state behavior, accessibility, or PDF/UA conformance."
        });
    }

    private static async Task<Result> RunGeneratedAnnotationNormalAppearance(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        using var importedOutput = ContentInventorySample.Slab();
        object before, afterReplacement, afterAppearanceScale, afterRemoval;
        string duplicateAssociationRefusal = "not observed";
        int remainingAnnotations;
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter);
            int annotationIndex = builder.AddAnnotation(0, new PdfHighlightAnnotationDefinition(
                new(60, 540, 360, 590), [new(new(60, 550), new(350, 550), new(350, 580), new(60, 580))])
            {
                Contents = "Caller-authored highlighted passage",
                Author = "Sample author"
            }, token);
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var annotate = builder.AddStructureElement(new("Annot"), document, token);
            builder.AssociateStructureAnnotation(annotate, 0, annotationIndex, token);
            builder.AssociateStructureAnnotationNormalAppearance(annotate, 0, annotationIndex, token);
            before = Snapshot(builder, 1, token);

            builder.ReplaceAnnotation(0, annotationIndex, new PdfHighlightAnnotationDefinition(
                new(80, 520, 380, 570), [new(new(80, 530), new(370, 530), new(370, 560), new(80, 560))])
            {
                Contents = "Updated highlighted passage",
                Author = "Sample author"
            }, token);

            try { builder.AssociateStructureAnnotationNormalAppearance(annotate, 0, annotationIndex, token); }
            catch (InvalidOperationException error) when (error.GetType() == typeof(InvalidOperationException))
            { duplicateAssociationRefusal = nameof(InvalidOperationException); }
            if (duplicateAssociationRefusal == "not observed")
                throw new InvalidOperationException("The duplicate annotation appearance association unexpectedly succeeded.");

            afterReplacement = Snapshot(builder, 1, token);
            builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            afterAppearanceScale = Snapshot(builder, 1, token);
            builder.RemoveAnnotation(0, annotationIndex, token);
            afterRemoval = Snapshot(builder, 1, token);
            remainingAnnotations = builder.GetAnnotations(0, token).Items.Count;
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        object imported;
        using (var destination = Builder())
        {
            var source = await Open(output, asynchronous, token).ConfigureAwait(false);
            try
            {
                await Import(destination, source, [0], asynchronous, token).ConfigureAwait(false);
                imported = Snapshot(destination, 1, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            await ContentInventorySample.Save(destination, importedOutput, asynchronous, token).ConfigureAwait(false);
        }
        var reopenedImport = await Reopen(importedOutput, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe = "generated-annotation-normal", asynchronous,
            before, afterReplacement, afterAppearanceScale, afterRemoval, remainingAnnotations,
            reopened, repeatedReopened, imported, reopenedImport,
            repeatedSaveBytes = repeated.Length, importedSaveBytes = importedOutput.Length,
            refusals = new { duplicateAssociation = duplicateAssociationRefusal },
            note = "The caller supplies the Highlight annotation and Annot structure element; the builder adds an MCID-0 MCR for its generated normal appearance stream. A same-subtype replacement remaps the MCR; ScaleContent transforms the annotation geometry while preserving the AP stream and its semantic relationships; removal atomically clears both the AP MCR and annotation OBJR while retaining the structure element. Sync/async saves, source-closed import, repeated saves, and reopened snapshots report the resulting structure. This does not claim visual rendering, accessibility, or PDF/UA conformance."
        });
    }

    private static async Task<object> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0; var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        try { return await Snapshot(document, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(StructureAppearanceFixtures.Controls, control) < 0)
            throw new ArgumentOutOfRangeException(nameof(control));
        using var input = new MemoryStream(StructureAppearanceFixtures.Create(control), false);
        string operation = asynchronous ? "OpenAsync" : "Open";
        bool domain = control is "shared-slot" or "ordinary-use";
        PdfDocument? source = null; object? diagnostic = null;
        try { source = await Open(input, asynchronous, token).ConfigureAwait(false); }
        catch (PdfException error) when (error.FeatureId == "PDF-055" && error.Operation == operation
            && error.Code == (domain ? "UnsupportedFeature" : "MalformedInput") && error.LimitName is null
            && (!domain || error.Data["PdfLibrary.UnsupportedBoundary"] as string == "I46-appearance-stream-owner-domain"))
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName, boundary = error.Data["PdfLibrary.UnsupportedBoundary"] as string }; }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The native appearance-owner input did not produce its selected refusal.");
        return new
        {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic,
            note = "Only the owning Open/OpenAsync diagnostic is caught. The source is an original fixed native input. No generic AP error is treated as evidence of a structure refusal; cancellation and unexpected diagnostics propagate."
        };
    }
}
