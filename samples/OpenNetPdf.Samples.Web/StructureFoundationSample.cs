using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class StructureFoundationSample
{
    internal static readonly string[] Recipes = ["authored-order", "authored-figure", "native-topology", "source-close", "page-transform", "document-language", "document-language-clear", "element-language", "element-language-clear", "mark-info", "figure-description", "figure-description-clear", "actual-text-set", "actual-text-clear", "expanded-text-set", "expanded-text-clear", "title-set", "title-clear", "element-order", "element-alt-set", "element-alt-clear", "role-set", "role-set-content", "element-reparent", "element-id-set", "element-id-clear", "list-structure", "list-numbering-edit", "text-flow-layout-edit", "table-structure", "table-summary-edit", "table-headers-edit", "table-properties-edit", "standard-roles", "artifact-content", "custom-roles", "tagged-form-fill", "annotation-replace", "annotation-associated-replace", "annotation-remove", "annotation-associated-remove", "annotation-link-remove", "annotation-link-replace", "annotation-link-associated-replace", "annotation-link-associated-remove", "annotation-page-links", "annotation-page-links-associated", "annotation-page-links-associated-resize", "annotation-add", "annotation-link-add", "tagged-form-create", "form-remove-unassociated", "form-remove-associated", "page-projection-remove", "annotation-link-import-associated-remove", "annotation-link-import-associated-replace", "annotation-import-associated-remove", "annotation-import-associated-replace", "form-import-associated-remove", "form-import-associated-fill", "form-replace-unassociated", "form-replace-associated", "form-import-associated-appearance", "form-import-associated-replace", "form-import-associated-tail-add"];
    internal static readonly string[] Controls = ["orphan", "inverse", "cycle", "id-tree", "role-cycle", "elements-cap", "component-cut", "repeated-id", "list-numbering-role", "text-flow-layout-role"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 4, MaxFonts = 2, MaxIndirectObjects = 2048,
        MaxStructureElements = 64, MaxStructureNodes = 2048, MaxStructureDepth = 16,
        MaxStructureContentItems = 128, MaxStructureTextBytes = 8192, MaxStructureParentTreeEntries = 128,
        MaxContentCommandsPerPage = 2048, MaxContentBytesPerStream = 131_072,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 600_000_000, Deadline = TimeSpan.FromSeconds(60)
    });

    private static PdfOpenOptions OpenOptions(bool cap = false) => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 4, MaxIndirectObjects = 2048,
        MaxStructureElements = cap ? 1 : 64, MaxStructureNodes = 2048, MaxStructureDepth = 16,
        MaxStructureContentItems = 128, MaxStructureTextBytes = 8192, MaxStructureParentTreeEntries = 128,
        MaxCollectionEntries = 4096, MaxTokenBytes = 16_384, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 48,
        MaxContentOperatorsPerPage = 4096, MaxContentBytesPerStream = 131_072,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 600_000_000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token, bool cap = false) =>
        asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(cap), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(cap), token);

    private static async Task<PdfStructure?> Read(PdfDocument source, bool asynchronous, CancellationToken token) =>
        asynchronous ? await source.GetStructureAsync(token).ConfigureAwait(false) : source.GetStructure(token);

    private static int WidgetCount(PdfForm? form) => form?.Fields.Sum(field => field.Widgets.Count) ?? 0;

    private static object ProjectFormWidgetAnnotations(PdfPageAnnotations page) => new {
        page.PageIndex,
        Widgets = page.Items.OfType<PdfWidgetAnnotationInfo>().Select(widget => new {
            widget.Index, widget.Rectangle, widget.Flags
        }).ToArray()
    };

    internal static object? Project(PdfStructure? value) => value is null ? null : new {
        value.DocumentLanguage, value.MarkInfo, value.RoleMap,
        roots = value.RootElements.Select(Element).ToArray()
    };

    private static object Element(PdfStructureElementInfo value)
    {
        var layout = value.Attributes?.Entries.Select(entry => entry.AttributeObject)
            .OfType<PdfStructureLayoutAttributesInfo>().FirstOrDefault();
        var effective = value.EffectiveLayout;
        return new {
            value.Index, value.Role, value.ResolvedStandardRole, value.PageIndex, value.Title, value.Language,
            value.AlternateDescription, value.ActualText, value.ExpandedText,
            listNumbering = value.EffectiveList.ListNumberingName, tableScope = value.EffectiveTable.Scope?.ToString(),
            rowSpan = value.EffectiveTable.RowSpan, columnSpan = value.EffectiveTable.ColSpan,
            tableSummary = value.EffectiveTable.Summary, value.HeaderElementIndices,
            layoutTextFlow = new {
                placement = layout?.Placement?.ToString(), writingMode = layout?.WritingMode?.ToString(),
                spaceBefore = layout?.SpaceBefore, spaceAfter = layout?.SpaceAfter,
                startIndent = layout?.StartIndent, endIndent = layout?.EndIndent,
                textIndent = layout?.TextIndent, textAlign = layout?.TextAlign?.ToString(),
                blockAlign = layout?.BlockAlign?.ToString(), inlineAlign = layout?.InlineAlign?.ToString(),
                lineHeightKind = layout?.LineHeight?.Kind.ToString(), lineHeight = layout?.LineHeight?.Number,
                effectivePlacement = effective.Placement?.ToString(), effectiveWritingMode = effective.WritingMode?.ToString()
            },
            idBytes = value.ElementId?.ToArray(), children = value.Children.Select(Item).ToArray()
        };
    }

    private static object Item(PdfStructureItem value) => value switch {
        PdfStructureElementInfo element => Element(element),
        PdfStructureMarkedContentInfo content => new { kind = "MCID", content.PageIndex, content.MarkedContentId, scope = content.Scope.ToString(), content.StreamIndex },
        PdfStructureObjectReferenceInfo reference => new { kind = "Object", reference.PageIndex, objectKind = reference.Kind.ToString(), reference.AnnotationIndex, reference.ObjectIndex },
        _ => throw new InvalidOperationException("Unknown structure snapshot item.")
    };

    private sealed record AuthoredElements(PdfStructureElement Document, PdfStructureElement FirstParagraph,
        PdfStructureElement SecondParagraph, PdfStructureElement? Figure, PdfStructureElement? ReparentTarget,
        PdfPageBuilder FirstPage, PdfFont Font);

    private static async Task<AuthoredElements> Author(PdfDocumentBuilder builder, bool figure, bool reparent, bool asynchronous, CancellationToken token)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var first = builder.AddPage(PdfPageSize.Letter); var second = builder.AddPage(PdfPageSize.Letter);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB", Title = "Fixed logical structure", ElementId = new byte[] { 65, 77, 49 } }, null, token);
        var lower = builder.AddStructureElement(new("P") { Title = "First logical paragraph" }, document, token);
        var reparentTarget = reparent ? builder.AddStructureElement(new("Div"), document, token) : null;
        var upper = builder.AddStructureElement(new("P") { Title = "Second logical paragraph" }, document, token);
        first.BeginStructure(lower, token); first.DrawText(font, "Logical first; positioned lower on the page", 36, 520, 12, token); first.EndStructure(token);
        first.BeginStructure(upper, token); first.DrawText(font, "Logical second; positioned higher on the page", 36, 700, 12, token); first.EndStructure(token);
        var tail = builder.AddStructureElement(new("P"), document, token);
        second.BeginStructure(tail, token); second.DrawText(font, "The same component continues on page two", 36, 700, 12, token); second.EndStructure(token);
        PdfStructureElement? figureElement = null;
        if (figure) {
            var shape = builder.AddStructureElement(new("Figure") { AlternateDescription = "A blue triangular sample marker" }, document, token);
            figureElement = shape;
            second.BeginStructure(shape, token); second.SetFillRgb(.1m, .35m, .8m, token);
            second.MoveTo(40, 600, token); second.LineTo(100, 600, token); second.LineTo(70, 650, token);
            second.ClosePath(token); second.Fill(PdfFillRule.Nonzero, token); second.EndStructure(token);
        }
        return new(document, lower, upper, figureElement, reparentTarget, first, font);
    }

    private static async Task<PdfStructureElement> AuthorList(PdfDocumentBuilder builder, bool asynchronous,
        CancellationToken token, string labelText = "1.")
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var list = builder.AddStructureElement(new("L"), document, token);
        var item = builder.AddStructureElement(new("LI"), list, token);
        var label = builder.AddStructureElement(new("Lbl"), item, token);
        var body = builder.AddStructureElement(new("LBody"), item, token);
        page.BeginStructure(label, token); page.DrawText(font, labelText, 36, 700, 12, token); page.EndStructure(token);
        page.BeginStructure(body, token); page.DrawText(font, "Caller-authored list item", 54, 700, 12, token); page.EndStructure(token);
        return list;
    }

    private sealed record AuthoredTable(PdfStructureElement Table, PdfStructureElement Header,
        PdfStructureElement Cell);

    private static async Task<AuthoredTable> AuthorTable(PdfDocumentBuilder builder, bool asynchronous,
        CancellationToken token, bool editableHeaders = false)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var table = builder.AddStructureElement(new("Table") {
            TableSummary = "Example table structure with Name and City headings and two data cells."
        }, document, token);
        var head = builder.AddStructureElement(new("THead"), table, token);
        var headerRow = builder.AddStructureElement(new("TR"), head, token);
        var header = builder.AddStructureElement(new("TH") {
            ElementId = new byte[] { 78, 65, 77, 69 }, TableScope = PdfStructureAttributeTableScope.Column,
            ColumnSpan = 2
        }, headerRow, token);
        var cityHeader = builder.AddStructureElement(new("TH") {
            ElementId = new byte[] { 67, 73, 84, 89 }, TableScope = PdfStructureAttributeTableScope.Column
        }, headerRow, token);
        var body = builder.AddStructureElement(new("TBody"), table, token);
        var bodyRow = builder.AddStructureElement(new("TR"), body, token);
        var cell = builder.AddStructureElement(new("TD") {
            TableHeaders = editableHeaders ? null
                : new ReadOnlyMemory<byte>[] { new(new byte[] { 78, 65, 77, 69 }) },
            RowSpan = 2, ColumnSpan = 2
        }, bodyRow, token);
        var cityCell = builder.AddStructureElement(new("TD") {
            TableHeaders = [new ReadOnlyMemory<byte>(new byte[] { 67, 73, 84, 89 })]
        }, bodyRow, token);
        page.BeginStructure(header, token); page.DrawText(font, "Name", 36, 700, 12, token); page.EndStructure(token);
        page.BeginStructure(cityHeader, token); page.DrawText(font, "City", 180, 700, 12, token); page.EndStructure(token);
        page.BeginStructure(cell, token); page.DrawText(font, "Alice", 36, 680, 12, token); page.EndStructure(token);
        page.BeginStructure(cityCell, token); page.DrawText(font, "London", 180, 680, 12, token); page.EndStructure(token);
        return new(table, header, cell);
    }

    private static async Task AuthorStandardRoles(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var quotation = builder.AddStructureElement(new("BlockQuote"), document, token);
        var quote = builder.AddStructureElement(new("Quote"), quotation, token);
        var code = builder.AddStructureElement(new("Code"), quotation, token);
        page.BeginStructure(quote, token); page.DrawText(font, "A caller-authored quotation.", 36, 700, 12, token); page.EndStructure(token);
        page.BeginStructure(code, token); page.DrawText(font, "var answer = 42;", 36, 680, 12, token); page.EndStructure(token);
    }

    private static async Task AuthorArtifact(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var paragraph = builder.AddStructureElement(new("P"), document, token);
        page.BeginStructure(paragraph, token); page.DrawText(font, "This sentence belongs to the logical structure.", 36, 700, 12, token); page.EndStructure(token);
        page.BeginArtifact(token);
        page.MoveTo(36, 680, token); page.LineTo(240, 680, token); page.Stroke(token);
        page.EndArtifact(token);
        page.BeginArtifact(PdfArtifactType.Pagination, PdfArtifactSubtype.Header,
            PdfArtifactAttachment.Top | PdfArtifactAttachment.Bottom, token, new(32, 650, 244, 670));
        page.MoveTo(36, 660, token); page.LineTo(240, 660, token); page.Stroke(token);
        page.EndArtifact(token);
    }

    private static async Task<AuthoredElements> AuthorTaggedForm(PdfDocumentBuilder builder,
        bool asynchronous, CancellationToken token)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        builder.SetForm(new([new PdfTextFieldDefinition("sample.tagged-field", new(font, 12))
        {
            Value = "Before fill", Widgets = [new(0, new(36, 650, 300, 685))]
        }]), token);
        int widgetIndex = builder.GetAnnotations(0, token).Items
            .Single(item => item is PdfWidgetAnnotationInfo).Index;
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var form = builder.AddStructureElement(new("Form"), document, token);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, token);
        return new(document, form, form, null, null, page, font);
    }

    private static void AuthorAnnotationReplacement(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Associated annotation" }, token);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(70, 650, 94, 674))
        { Name = "sample.replaceable-note", Contents = "Before replacement" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
    }

    private static void AuthorAnnotationRemoval(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Associated annotation" }, token);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(70, 650, 94, 674))
        { Name = "sample.removed-note", Contents = "Removed note" }, token);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(110, 650, 134, 674))
        { Name = "sample.surviving-note", Contents = "Surviving note" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
    }

    private static void AuthorLinkRemoval(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new(new(60, 540, 180, 580),
            new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
        { Name = "sample.associated-link", Contents = "Associated link" }, token);
        builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new(new(200, 540, 320, 580),
            new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
        { Name = "sample.removed-link", Contents = "Removed link" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var link = builder.AddStructureElement(new("Link"), document, token);
        builder.AssociateStructureAnnotation(link, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
    }

    private static void AuthorLinkReplacement(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new(new(60, 540, 180, 580),
            new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
        { Name = "sample.associated-link", Contents = "Associated link" }, token);
        builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new(new(200, 540, 320, 580),
            new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
        { Name = "sample.replaceable-link", Contents = "Before replacement" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var link = builder.AddStructureElement(new("Link"), document, token);
        builder.AssociateStructureAnnotation(link, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
    }

    private static void AuthorPageLinkUpdate(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Associated annotation" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
    }

    private static PdfStructureElement AuthorAnnotationAdd(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Existing associated note" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
        return document;
    }

    private static PdfStructureElement AuthorLinkAdd(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Existing associated note" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
        return document;
    }

    private static async Task<AuthoredElements> AuthorInitialForm(PdfDocumentBuilder builder,
        bool asynchronous, CancellationToken token)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
        { Name = "sample.associated-note", Contents = "Existing associated note" }, token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        builder.AssociateStructureAnnotation(note, 0, 0, token);
        builder.SetStructureMarkInfo(true, false, false, token);
        return new(document, note, note, null, null, page, font);
    }

    private static async Task<AuthoredElements> AuthorFormRemoval(PdfDocumentBuilder builder,
        bool asynchronous, CancellationToken token, bool associateWidget)
    {
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var page = builder.AddPage(PdfPageSize.Letter);
        builder.SetForm(new([new PdfTextFieldDefinition(associateWidget ? "sample.associated-field" : "sample.unassociated-field", new(font, 12))
        {
            Value = "Removed form", Widgets = [new(0, new(36, 650, 300, 685)), new(0, new(320, 650, 584, 685))]
        }]), token);
        var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        if (associateWidget)
        {
            var widgetIndexes = builder.GetAnnotations(0, token).Items
                .Where(item => item is PdfWidgetAnnotationInfo).Select(item => item.Index).ToArray();
            foreach (int widgetIndex in widgetIndexes)
            {
                var form = builder.AddStructureElement(new("Form"), document, token);
                builder.AssociateStructureAnnotation(form, 0, widgetIndex, token);
            }
        }
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
        { Name = "sample.surviving-note", Contents = "Structure remains after form removal" }, token);
        var note = builder.AddStructureElement(new("Annot"), document, token);
        int noteIndex = builder.GetAnnotations(0, token).Items
            .Single(item => item is PdfTextAnnotationInfo).Index;
        builder.AssociateStructureAnnotation(note, 0, noteIndex, token);
        builder.SetStructureMarkInfo(true, false, false, token);
        return new(document, note, note, null, null, page, font);
    }

    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] pages, bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions { MaxPagesPerImport = 4, MaxCopiedBytes = 4_194_304,
            MaxClosureObjects = 2048, MaxReferenceDepth = 48, Deadline = TimeSpan.FromSeconds(60) };
        if (asynchronous) await builder.ImportPagesAsync(source, pages, options, token).ConfigureAwait(false);
        else builder.ImportPages(source, pages, options, token);
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        object? original = null, before, after, formBefore = null, formAfter = null,
            formAfterRegeneration = null, tableSummarySet = null,
            annotationsBefore = null, annotationsAfter = null,
            tableHeadersSet = null, tableHeadersReplaced = null, tableHeadersCleared = null,
            tablePropertiesSet = null, tablePropertiesCleared = null,
            listNumberingSet = null, listNumberingCleared = null,
            textFlowSet = null, textFlowCleared = null;
        AuthoredElements? elements = null;
        PdfStructureElement? annotationAddRoot = null;
        PdfStructureElement? linkAddRoot = null;
        AuthoredTable? tableElements = null;
        PdfStructureElement? listElement = null;
        using (var builder = Builder()) {
            if (recipe is "native-topology" or "source-close" or "page-transform" or "annotation-link-import-associated-remove" or "annotation-link-import-associated-replace" or "annotation-import-associated-remove" or "annotation-import-associated-replace" or "form-import-associated-remove" or "form-import-associated-fill" or "form-import-associated-appearance" or "form-import-associated-replace" or "form-import-associated-tail-add") {
                if (recipe == "native-topology") {
                    var bytes = NativeInput("valid");
                    if (asynchronous) await input.WriteAsync(bytes.AsMemory(), token).ConfigureAwait(false); else input.Write(bytes);
                }
                else using (var author = Builder()) {
                    if(recipe=="annotation-link-import-associated-remove")AuthorLinkRemoval(author,token);
                    else if(recipe=="annotation-link-import-associated-replace")AuthorLinkReplacement(author,token);
                    else if(recipe=="annotation-import-associated-remove")AuthorAnnotationRemoval(author,token);
                    else if(recipe=="annotation-import-associated-replace")AuthorAnnotationReplacement(author,token);
                    else if(recipe is "form-import-associated-remove" or "form-import-associated-fill" or "form-import-associated-appearance" or "form-import-associated-replace" or "form-import-associated-tail-add")await AuthorTaggedForm(author,asynchronous,token).ConfigureAwait(false);
                    else await Author(author, true, false, asynchronous, token).ConfigureAwait(false);
                    await ContentInventorySample.Save(author, input, asynchronous, token).ConfigureAwait(false);
                }
                input.Position = 0; var source = await Open(input, asynchronous, token).ConfigureAwait(false);
                try
                {
                    original = Project(await Read(source, asynchronous, token).ConfigureAwait(false));
                    int[] selection = recipe is "annotation-link-import-associated-remove" or "annotation-link-import-associated-replace" or "annotation-import-associated-remove" or "annotation-import-associated-replace" or "form-import-associated-remove" or "form-import-associated-fill" or "form-import-associated-appearance" or "form-import-associated-replace" or "form-import-associated-tail-add" ? [0] : [0, 1];
                    await Import(builder, source, selection, asynchronous, token).ConfigureAwait(false);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
                input.Dispose();
            }
            else if (recipe is "list-structure" or "list-numbering-edit")
                listElement = await AuthorList(builder, asynchronous, token,
                    recipe == "list-numbering-edit" ? "i." : "1.").ConfigureAwait(false);
            else if (recipe is "table-structure" or "table-summary-edit" or "table-headers-edit" or "table-properties-edit")
                tableElements = await AuthorTable(builder, asynchronous, token, recipe == "table-headers-edit").ConfigureAwait(false);
            else if (recipe == "standard-roles")
                await AuthorStandardRoles(builder, asynchronous, token).ConfigureAwait(false);
            else if (recipe == "artifact-content")
                await AuthorArtifact(builder, asynchronous, token).ConfigureAwait(false);
            else if (recipe == "tagged-form-fill")
                elements = await AuthorTaggedForm(builder, asynchronous, token).ConfigureAwait(false);
            else if (recipe == "annotation-replace")
                AuthorAnnotationReplacement(builder, token);
            else if (recipe == "annotation-associated-replace")
                AuthorAnnotationReplacement(builder, token);
            else if (recipe == "annotation-remove")
                AuthorAnnotationRemoval(builder, token);
            else if (recipe == "annotation-associated-remove")
                AuthorAnnotationRemoval(builder, token);
            else if (recipe == "annotation-link-remove")
                AuthorLinkRemoval(builder, token);
            else if (recipe == "annotation-link-replace")
                AuthorLinkReplacement(builder, token);
            else if (recipe == "annotation-link-associated-replace")
                AuthorLinkReplacement(builder, token);
            else if (recipe == "annotation-link-associated-remove")
                AuthorLinkRemoval(builder, token);
            else if (recipe == "annotation-page-links")
                AuthorPageLinkUpdate(builder, token);
            else if (recipe == "annotation-page-links-associated")
                AuthorLinkReplacement(builder, token);
            else if (recipe == "annotation-page-links-associated-resize")
                AuthorLinkReplacement(builder, token);
            else if (recipe == "annotation-add")
                annotationAddRoot = AuthorAnnotationAdd(builder, token);
            else if (recipe == "annotation-link-add")
                linkAddRoot = AuthorLinkAdd(builder, token);
            else if (recipe == "tagged-form-create")
                elements = await AuthorInitialForm(builder, asynchronous, token).ConfigureAwait(false);
            else if (recipe is "form-remove-unassociated" or "form-remove-associated")
                elements = await AuthorFormRemoval(builder, asynchronous, token, recipe == "form-remove-associated").ConfigureAwait(false);
            else if (recipe == "form-replace-unassociated")
                elements = await AuthorFormRemoval(builder, asynchronous, token, false).ConfigureAwait(false);
            else if (recipe == "form-replace-associated")
                elements = await AuthorFormRemoval(builder, asynchronous, token, true).ConfigureAwait(false);
            else if (recipe == "page-projection-remove")
                elements = await Author(builder, false, false, asynchronous, token).ConfigureAwait(false);
            else {
                elements = await Author(builder, recipe is "authored-figure" or "figure-description" or "figure-description-clear",
                    recipe == "element-reparent", asynchronous, token).ConfigureAwait(false);
                if (recipe == "mark-info") builder.SetStructureMarkInfo(true, false, false, token);
            }
            if (recipe == "element-language-clear")
                builder.SetStructureElementLanguage(elements!.FirstParagraph, "es-MX", token);
            if (recipe == "actual-text-clear")
                builder.SetStructureElementActualText(elements!.FirstParagraph,
                    "Caller-authored replacement for the paragraph's marked content.", token);
            if (recipe == "expanded-text-clear")
                builder.SetStructureElementExpandedText(elements!.FirstParagraph,
                    "Caller-authored expansion for the paragraph's abbreviated content.", token);
            if (recipe == "title-clear")
                builder.SetStructureElementTitle(elements!.FirstParagraph,
                    "Caller-authored title before clearing.", token);
            if (recipe == "element-alt-clear")
                builder.SetStructureElementAlternateDescription(elements!.FirstParagraph,
                    "Caller-authored description before clearing.", token);
            if (recipe == "element-id-clear")
                builder.SetStructureElementId(elements!.FirstParagraph, new byte[] { 65, 77, 45, 80, 49 }, token);
            if (recipe == "page-projection-remove") builder.SetStructureMarkInfo(true, false, false, token);
            before = Project(builder.GetStructure(token));
            if (recipe == "list-numbering-edit")
            {
                builder.SetStructureElementListNumbering(listElement!, PdfStructureAttributeListNumbering.Decimal, token);
                listNumberingSet = Project(builder.GetStructure(token));
                builder.ClearStructureElementListNumbering(listElement!, token);
                listNumberingCleared = Project(builder.GetStructure(token));
                builder.SetStructureElementListNumbering(listElement!, PdfStructureAttributeListNumbering.LowerRoman, token);
            }
            if (recipe == "text-flow-layout-edit")
            {
                builder.SetStructureElementTextFlowAttributes(elements!.FirstParagraph, new()
                {
                    Placement = PdfStructureAttributePlacement.Block,
                    WritingMode = PdfStructureAttributeWritingMode.RlTb,
                    SpaceBefore = 6,
                    StartIndent = 12,
                    TextAlign = PdfStructureAttributeTextAlign.Justify,
                    LineHeightKind = PdfStructureAttributeLineHeightKind.Number,
                    LineHeightNumber = 18
                }, token);
                textFlowSet = Project(builder.GetStructure(token));
                builder.ClearStructureElementTextFlowAttributes(elements.FirstParagraph, token);
                textFlowCleared = Project(builder.GetStructure(token));
                builder.SetStructureElementTextFlowAttributes(elements.FirstParagraph, new()
                {
                    Placement = PdfStructureAttributePlacement.Block,
                    WritingMode = PdfStructureAttributeWritingMode.LrTb,
                    SpaceAfter = 4,
                    EndIndent = 8,
                    TextAlign = PdfStructureAttributeTextAlign.Start,
                    LineHeightKind = PdfStructureAttributeLineHeightKind.Normal
                }, token);
            }
            if (recipe == "page-projection-remove")
                builder.RemovePage(0, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token);
            if (recipe == "tagged-form-fill")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                builder.FillForm([new PdfFormTextUpdate("sample.tagged-field", "After fill")], null, token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                builder.RegenerateFormAppearances(new PdfFormAppearanceOptions
                {
                    Styles = [new("sample.tagged-field") { TextStyle = new(elements!.Font, 12) }]
                }, token);
                formAfterRegeneration = FormInventorySample.Project(builder.GetForm(token));
            }
            else if (recipe == "form-import-associated-fill")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                builder.FillForm([new PdfFormTextUpdate("sample.tagged-field", "After imported fill")], null, token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            else if (recipe == "form-import-associated-appearance")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                builder.RegenerateFormAppearances(new PdfFormAppearanceOptions
                {
                    Styles = [new("sample.tagged-field") { TextStyle = new(font, 12) }]
                }, token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            else if (recipe == "form-import-associated-replace")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                var replacementFont = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("sample.tagged-field", new(replacementFont, 12))
                {
                    Value = "After imported replacement", Widgets = [new(0, new(36, 610, 300, 645))]
                }]), token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            else if (recipe == "form-import-associated-tail-add")
            {
                formBefore = WidgetCount(builder.GetForm(token));
                annotationsBefore = ProjectFormWidgetAnnotations(builder.GetAnnotations(0, token));
                var replacementFont = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("sample.tagged-field", new(replacementFont, 12))
                {
                    Value = "Replacement value is intentionally not reported",
                    Widgets = [new(0, new(36, 610, 300, 645)), new(0, new(320, 610, 584, 645))]
                }]), token);
                formAfter = WidgetCount(builder.GetForm(token));
                annotationsAfter = ProjectFormWidgetAnnotations(builder.GetAnnotations(0, token));
            }
            else if (recipe == "form-replace-unassociated")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                builder.SetForm(new([new PdfTextFieldDefinition("sample.replacement-field", new(elements!.Font, 12))
                {
                    Value = "Replacement form", Widgets = [new(0, new(36, 610, 300, 645))]
                }]), token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            else if (recipe == "form-replace-associated")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                builder.SetForm(new([new PdfTextFieldDefinition("sample.associated-field", new(elements!.Font, 12))
                {
                    Value = "Replacement form", Widgets = [new(0, new(36, 610, 300, 645)), new(0, new(320, 610, 584, 645))]
                }]), token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            if (recipe == "tagged-form-create")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                builder.SetForm(new([new PdfTextFieldDefinition("sample.new-field", new(elements!.Font, 12))
                {
                    Value = "Initial value", Widgets = [new(0, new(70, 650, 300, 685))]
                }]), token);
                int widgetIndex = builder.GetAnnotations(0, token).Items
                    .Single(item => item is PdfWidgetAnnotationInfo).Index;
                var form = builder.AddStructureElement(new("Form"), elements.Document, token);
                builder.AssociateStructureAnnotation(form, 0, widgetIndex, token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
            }
            if (recipe is "form-remove-unassociated" or "form-remove-associated" or "form-import-associated-remove")
            {
                formBefore = FormInventorySample.Project(builder.GetForm(token));
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                builder.SetForm(null, token);
                formAfter = FormInventorySample.Project(builder.GetForm(token));
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            if (recipe is "annotation-replace" or "annotation-associated-replace" or "annotation-remove" or "annotation-associated-remove" or "annotation-link-remove" or "annotation-link-replace" or "annotation-link-associated-replace" or "annotation-link-associated-remove" or "annotation-page-links" or "annotation-page-links-associated" or "annotation-page-links-associated-resize" or "annotation-add" or "annotation-link-add" or "annotation-link-import-associated-remove" or "annotation-link-import-associated-replace" or "annotation-import-associated-remove" or "annotation-import-associated-replace")
            {
                annotationsBefore = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
                if (recipe == "annotation-replace")
                    builder.ReplaceAnnotation(0, 1, new PdfTextAnnotationDefinition(new(70, 650, 94, 674))
                    { Name = "sample.replaceable-note", Contents = "After replacement" }, token);
                else if (recipe is "annotation-associated-replace" or "annotation-import-associated-replace")
                    builder.ReplaceAnnotation(0, 0, new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
                    { Name = "sample.associated-note", Contents = "After associated replacement" }, token);
                else if (recipe == "annotation-link-replace")
                    builder.ReplaceAnnotation(0, 1, new PdfLinkAnnotationDefinition(new(new(200, 540, 320, 580),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
                    { Name = "sample.replaceable-link", Contents = "After replacement" }, token);
                else if (recipe is "annotation-link-associated-replace" or "annotation-link-import-associated-replace")
                    builder.ReplaceAnnotation(0, 0, new PdfLinkAnnotationDefinition(new(new(60, 540, 180, 580),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
                    { Name = "sample.associated-link", Contents = "After associated link replacement" }, token);
                else if (recipe == "annotation-page-links")
                    builder.SetPageLinks(0, [new PdfLinkAnnotation(new(200, 540, 320, 580),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "New unassociated link")], token);
                else if (recipe == "annotation-page-links-associated")
                    builder.SetPageLinks(0, [
                        new PdfLinkAnnotation(new(60, 540, 180, 580), new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Replaced associated link"),
                        new PdfLinkAnnotation(new(200, 540, 320, 580), new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Replaced unassociated link")], token);
                else if (recipe == "annotation-page-links-associated-resize")
                    builder.SetPageLinks(0, [new PdfLinkAnnotation(new(60, 540, 180, 580),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)), "Retained associated link")], token);
                else if (recipe == "annotation-add")
                {
                    int addedIndex = builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(70, 650, 94, 674))
                    { Name = "sample.added-note", Contents = "Added and explicitly associated note" }, token);
                    var addedNote = builder.AddStructureElement(new("Annot"), annotationAddRoot!, token);
                    builder.AssociateStructureAnnotation(addedNote, 0, addedIndex, token);
                }
                else if (recipe == "annotation-link-add")
                {
                    int addedIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new(new(200, 540, 320, 580),
                        new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
                    { Name = "sample.added-link", Contents = "Added and explicitly associated link" }, token);
                    var addedLink = builder.AddStructureElement(new("Link"), linkAddRoot!, token);
                    builder.AssociateStructureAnnotation(addedLink, 0, addedIndex, token);
                }
                else
                    builder.RemoveAnnotation(0, recipe is "annotation-link-associated-remove" or "annotation-link-import-associated-remove" or "annotation-associated-remove" or "annotation-import-associated-remove" ? 0 : 1, token);
                annotationsAfter = AnnotationNotesSample.Project(builder.GetAnnotations(0, token));
            }
            if (recipe == "table-headers-edit")
            {
                builder.SetStructureElementTableHeaders(tableElements!.Cell,
                    [new ReadOnlyMemory<byte>(new byte[] { 78, 65, 77, 69 })], token);
                tableHeadersSet = Project(builder.GetStructure(token));
                builder.SetStructureElementTableHeaders(tableElements.Cell,
                    [new ReadOnlyMemory<byte>(new byte[] { 78, 65, 77, 69 }),
                     new ReadOnlyMemory<byte>(new byte[] { 67, 73, 84, 89 })], token);
                tableHeadersReplaced = Project(builder.GetStructure(token));
                builder.ClearStructureElementTableHeaders(tableElements.Cell, token);
                tableHeadersCleared = Project(builder.GetStructure(token));
                builder.SetStructureElementTableHeaders(tableElements.Cell,
                    [new ReadOnlyMemory<byte>(new byte[] { 78, 65, 77, 69 }),
                     new ReadOnlyMemory<byte>(new byte[] { 67, 73, 84, 89 })], token);
            }
            if (recipe == "table-properties-edit")
            {
                builder.SetStructureElementTableScope(tableElements!.Header,
                    PdfStructureAttributeTableScope.Both, token);
                builder.SetStructureElementTableCellSpans(tableElements.Cell, 3, null, token);
                builder.SetStructureElementTableCellSpans(tableElements.Cell, 4, 5, token);
                tablePropertiesSet = Project(builder.GetStructure(token));
                builder.ClearStructureElementTableScope(tableElements.Header, token);
                builder.ClearStructureElementTableCellSpans(tableElements.Cell, token);
                tablePropertiesCleared = Project(builder.GetStructure(token));
                builder.SetStructureElementTableScope(tableElements.Header,
                    PdfStructureAttributeTableScope.Column, token);
                builder.SetStructureElementTableCellSpans(tableElements.Cell, 2, 2, token);
            }
            if (recipe == "element-language") {
                builder.SetStructureDocumentLanguage("fr-CA", token);
                builder.SetStructureElementLanguage(elements!.FirstParagraph, "es-MX", token);
            }
            if (recipe == "element-language-clear")
                builder.ClearStructureElementLanguage(elements!.FirstParagraph, token);
            if (recipe == "actual-text-set")
                builder.SetStructureElementActualText(elements!.FirstParagraph,
                    "Caller-authored replacement for the paragraph's marked content.", token);
            if (recipe == "actual-text-clear")
                builder.ClearStructureElementActualText(elements!.FirstParagraph, token);
            if (recipe == "expanded-text-set")
                builder.SetStructureElementExpandedText(elements!.FirstParagraph,
                    "Caller-authored expansion for the paragraph's abbreviated content.", token);
            if (recipe == "expanded-text-clear")
                builder.ClearStructureElementExpandedText(elements!.FirstParagraph, token);
            if (recipe == "title-set")
                builder.SetStructureElementTitle(elements!.FirstParagraph,
                    "Caller-authored title for the first paragraph.", token);
            if (recipe == "title-clear")
                builder.ClearStructureElementTitle(elements!.FirstParagraph, token);
            if (recipe == "element-order")
                builder.MoveStructureElementBefore(elements!.SecondParagraph, elements.FirstParagraph, token);
            if (recipe == "element-alt-set")
                builder.SetStructureElementAlternateDescription(elements!.FirstParagraph,
                    "A caller-authored description for the first paragraph.", token);
            if (recipe == "element-alt-clear")
                builder.ClearStructureElementAlternateDescription(elements!.FirstParagraph, token);
            if (recipe == "role-set")
                builder.SetStructureElementRole(elements!.Document, "Part", token);
            if (recipe == "role-set-content")
                builder.SetStructureElementRole(elements!.FirstParagraph, "Span", token);
            if (recipe == "custom-roles")
            {
                builder.SetStructureRoleMap(new Dictionary<string, string> { ["AMParagraph"] = "P" }, token);
                builder.SetStructureElementRole(elements!.FirstParagraph, "AMParagraph", token);
                var customParagraph = builder.AddStructureElement(
                    new("AMParagraph") { Title = "New custom-role paragraph" }, elements.Document, token);
                elements.FirstPage.BeginStructure(customParagraph, token);
                elements.FirstPage.DrawText(elements.Font, "Authored with a custom role name.", 36, 480, 12, token);
                elements.FirstPage.EndStructure(token);
            }
            if (recipe == "element-reparent")
                builder.MoveStructureElementToParent(elements!.FirstParagraph, elements.ReparentTarget, token);
            if (recipe == "element-id-set")
                builder.SetStructureElementId(elements!.FirstParagraph, new byte[] { 65, 77, 45, 80, 49 }, token);
            if (recipe == "element-id-clear")
                builder.ClearStructureElementId(elements!.FirstParagraph, token);
            if (recipe == "table-summary-edit") {
                builder.SetStructureElementTableSummary(tableElements!.Table,
                    "Updated summary: Name and City headings with Alice and London entries.", token);
                tableSummarySet = Project(builder.GetStructure(token));
                builder.ClearStructureElementTableSummary(tableElements.Table, token);
            }
            if (recipe == "figure-description")
                builder.SetStructureElementAlternateDescription(elements!.Figure!, "A solid blue triangle with its apex centered above a horizontal base.", token);
            if (recipe == "figure-description-clear")
                builder.ClearStructureElementAlternateDescription(elements!.Figure!, token);
            if (recipe == "document-language") builder.SetStructureDocumentLanguage("fr-CA", token);
            if (recipe == "document-language-clear") {
                builder.SetStructureDocumentLanguage("fr-CA", token);
                builder.ClearStructureDocumentLanguage(token);
            }
            if (recipe == "page-transform") {
                builder.ReorderPages([1, 0], token); builder.SetPageRotation(0, 90, token);
                builder.SetPageCropBox(1, new(10, 20, 590, 770), token);
                builder.ResizePage(0, new(620, 800), PdfPageResizeMode.BoxOnly, token);
            }
            after = Project(builder.GetStructure(token));
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        var reopenedForm = recipe is "tagged-form-fill" or "tagged-form-create" or "form-remove-unassociated" or "form-remove-associated" or "form-import-associated-remove" or "form-import-associated-fill" or "form-import-associated-appearance" or "form-import-associated-replace" or "form-replace-unassociated" or "form-replace-associated"
            ? await ReopenForm(output, asynchronous, token).ConfigureAwait(false) : null;
        int? reopenedFormWidgetCount = recipe == "form-import-associated-tail-add"
            ? await ReopenFormWidgetCount(output, asynchronous, token).ConfigureAwait(false) : null;
            var reopenedAnnotations = recipe is "annotation-replace" or "annotation-associated-replace" or "annotation-import-associated-replace" or "annotation-remove" or "annotation-associated-remove" or "annotation-link-remove" or "annotation-link-replace" or "annotation-link-associated-replace" or "annotation-link-associated-remove" or "annotation-link-import-associated-remove" or "annotation-link-import-associated-replace" or "annotation-import-associated-remove" or "annotation-page-links" or "annotation-page-links-associated" or "annotation-page-links-associated-resize" or "annotation-add" or "annotation-link-add" or "form-remove-unassociated" or "form-remove-associated" or "form-import-associated-remove" or "form-import-associated-fill" or "form-import-associated-appearance" or "form-import-associated-replace" or "form-import-associated-tail-add" or "form-replace-unassociated" or "form-replace-associated"
            ? recipe == "form-import-associated-tail-add"
                ? await ReopenFormWidgetAnnotations(output, asynchronous, token).ConfigureAwait(false)
                : await ReopenAnnotations(output, asynchronous, token).ConfigureAwait(false)
            : null;
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, original, before,
            listNumberingSet, listNumberingCleared, textFlowSet, textFlowCleared, tableSummarySet,
            tableHeadersSet, tableHeadersReplaced, tableHeadersCleared, tablePropertiesSet, tablePropertiesCleared,
            formBefore, formAfter, formAfterRegeneration, reopenedForm, reopenedFormWidgetCount,
            formWidgetCounts = recipe == "form-import-associated-tail-add"
                ? new { before = (int?)formBefore, after = (int?)formAfter, reopened = reopenedFormWidgetCount }
                : null,
            annotationsBefore, annotationsAfter, reopenedAnnotations,
            artifact = recipe == "artifact-content" ? new { generic = true, type = PdfArtifactType.Pagination.ToString(), subtype = PdfArtifactSubtype.Header.ToString(), attached = new[] { PdfArtifactAttachment.Top.ToString(), PdfArtifactAttachment.Bottom.ToString() }, boundingBox = new[] { 32d, 650d, 244d, 670d } } : null,
            after, reopened, repeatedReopened,
            repeatedSaveBytes = repeated.Length,
            qualification = "Detached observations after source/builder closure, without assertions or output checks. Logical K order is caller authored and independent of page positions. Language/Alt are supplied semantics; MarkInfo flags are stored claims. No reading-order extraction, accessibility remediation or PDF/UA conformance result. Page-only MCIDs; partial component cuts and repeated-ID collisions remain explicit refusals." });
    }

    private static async Task<object?> Reopen(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0; var source = await Open(stream, asynchronous, token).ConfigureAwait(false);
        try { return Project(await Read(source, asynchronous, token).ConfigureAwait(false)); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<object?> ReopenForm(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0; var source = await Open(stream, asynchronous, token).ConfigureAwait(false);
        try
        {
            var form = asynchronous ? await source.GetFormAsync(token).ConfigureAwait(false) : source.GetForm(token);
            return FormInventorySample.Project(form);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<int> ReopenFormWidgetCount(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0; var source = await Open(stream, asynchronous, token).ConfigureAwait(false);
        try { return WidgetCount(asynchronous ? await source.GetFormAsync(token).ConfigureAwait(false) : source.GetForm(token)); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<object> ReopenFormWidgetAnnotations(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0; var source = await Open(stream, asynchronous, token).ConfigureAwait(false);
        try
        {
            var annotations = asynchronous
                ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false)
                : source.GetAnnotations(0, token);
            return ProjectFormWidgetAnnotations(annotations);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static async Task<object?> ReopenAnnotations(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0; var source = await Open(stream, asynchronous, token).ConfigureAwait(false);
        try
        {
            var annotations = asynchronous
                ? await source.GetAnnotationsAsync(0, token).ConfigureAwait(false)
                : source.GetAnnotations(0, token);
            var structure = await Read(source, asynchronous, token).ConfigureAwait(false);
            return new { annotations = AnnotationNotesSample.Project(annotations), structure = Project(structure) };
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    // Original fixed ASCII source. Offsets/lengths are authored, not checked by a second parser.
    private static byte[] NativeInput(string control)
    {
        string stream0 = "/AMParagraph <</MCID 0>> BDC 30 40 m 80 40 l S EMC\n";
        string stream1 = "/AMParagraph <</MCID 1>> BDC 30 70 m 80 70 l S EMC\n";
        string stream2 = "/P <</MCID 0>> BDC 30 100 m 80 100 l S EMC\n";
        string Stream(string text) => "<< /Length " + Encoding.ASCII.GetByteCount(text).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + text + "endstream";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /Lang (en-GB) /StructTreeRoot 8 0 R /MarkInfo << /Marked false /Suspects true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents [5 0 R 6 0 R] /StructParents 7 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 7 0 R /StructParents 11 >>",
            Stream(stream0), Stream(stream1), Stream(stream2),
            "<< /Type /StructTreeRoot /K 9 0 R /ParentTree 12 0 R /ParentTreeNextKey 12 /IDTree 13 0 R /RoleMap << /AMParagraph /AMBody /AMBody /P >> >>",
            "<< /Type /StructElem /S /Document /P 8 0 R /Lang (en-GB) /ID (AM-native) /K [10 0 R 11 0 R] >>",
            "<< /Type /StructElem /S /AMParagraph /P 9 0 R /Pg 3 0 R /T (Contents array shares one MCID domain) /K [0 1] >>",
            "<< /Type /StructElem /S /P /P 9 0 R /Pg 4 0 R /K << /Type /MCR /Pg 4 0 R /MCID 0 >> >>",
            "<< /Nums [7 [10 0 R 10 0 R] 11 [11 0 R]] >>",
            "<< /Names [(AM-native) 9 0 R] >>"
        ];
        if (control == "orphan") objects[5] = Stream(stream1.Replace("/MCID 1", "/MCID 2", StringComparison.Ordinal));
        if (control == "orphan") objects[9] = objects[9].Replace("/K [0 1]", "/K [0]", StringComparison.Ordinal);
        if (control == "orphan") objects[11] = "<< /Nums [7 [10 0 R] 11 [11 0 R]] >>";
        if (control == "inverse") objects[11] = "<< /Nums [7 [11 0 R 10 0 R] 11 [11 0 R]] >>";
        if (control == "cycle") objects[9] = objects[9].Replace("/K [0 1]", "/K [0 1 9 0 R]", StringComparison.Ordinal);
        if (control == "id-tree") objects[12] = "<< /Names [(wrong-id) 9 0 R] >>";
        if (control == "role-cycle") objects[7] = objects[7].Replace("/AMBody /P", "/AMBody /AMParagraph", StringComparison.Ordinal);
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) { offsets[i + 1] = text.Length; text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        if (control == "list-numbering-role")
        {
            using var listBuilder = Builder();
            listBuilder.AddPage(PdfPageSize.Letter);
            var document = listBuilder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var paragraph = listBuilder.AddStructureElement(new("P"), document, token);
            var listBefore = Project(listBuilder.GetStructure(token));
            string? listDiagnostic = null;
            try { listBuilder.SetStructureElementListNumbering(paragraph, PdfStructureAttributeListNumbering.Decimal, token); }
            catch (InvalidOperationException error) when (error.Message == "List numbering can be edited only on an L element.")
            { listDiagnostic = "ListNumberingRequiresListRole"; }
            if (listDiagnostic is null) throw new InvalidOperationException("List numbering unexpectedly accepted a non-List role.");
            return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic = listDiagnostic, before = listBefore,
                after = Project(listBuilder.GetStructure(token)),
                qualification = "A live authored P element is rejected before mutation; the fixed diagnostic omits caller metadata. No handler or verification has run." };
        }
        if (control == "text-flow-layout-role")
        {
            using var layoutBuilder = Builder();
            layoutBuilder.AddPage(PdfPageSize.Letter);
            var document = layoutBuilder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var paragraph = layoutBuilder.AddStructureElement(new("P"), document, token);
            var layoutBefore = Project(layoutBuilder.GetStructure(token));
            string? layoutDiagnostic = null;
            try
            {
                layoutBuilder.SetStructureElementTextFlowAttributes(paragraph,
                    new() { BlockAlign = PdfStructureAttributeBlockAlign.Middle }, token);
            }
            catch (InvalidOperationException error) when (error.Message ==
                "Block and inline alignment can be edited only on TH or TD elements.")
            { layoutDiagnostic = "TextFlowAlignmentRequiresCellRole"; }
            if (layoutDiagnostic is null) throw new InvalidOperationException("Text-flow alignment unexpectedly accepted a paragraph.");
            return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic = layoutDiagnostic, before = layoutBefore,
                after = Project(layoutBuilder.GetStructure(token)),
                qualification = "A live authored P element is rejected before mutation; no partial Layout attribute is published. No handler or verification has run." };
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        bool importing = control is "component-cut" or "repeated-id";
        using var input = new MemoryStream(NativeInput(importing || control == "elements-cap" ? "valid" : control), false);
        PdfDocument? source = null;
        using var builder = Builder(); object? before = null, after = null, diagnostic = null;
        try {
            if (importing) {
                source = await Open(input, asynchronous, token).ConfigureAwait(false);
                _ = await Read(source, asynchronous, token).ConfigureAwait(false);
                before = Project(builder.GetStructure(token));
            }
            string operation = importing ? (asynchronous ? "ImportPagesAsync" : "ImportPages") : (asynchronous ? "OpenAsync" : "Open");
            string code = control == "elements-cap" ? "ResourceLimitExceeded" : control is "orphan" or "role-cycle" or "component-cut" or "repeated-id" ? "UnsupportedFeature" : "MalformedInput";
            try {
                if (importing) await Import(builder, source!, control == "component-cut" ? [0] : [0, 1, 0, 1], asynchronous, token).ConfigureAwait(false);
                else source = await Open(input, asynchronous, token, control == "elements-cap").ConfigureAwait(false);
            }
            catch (PdfException error) when (error.Operation == operation && error.Code == code &&
                (control == "elements-cap" ? error.FeatureId == "PDF-080" && error.LimitName == "MaxStructureElements" : error.FeatureId == "PDF-055" && error.LimitName is null))
            { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            if (diagnostic is null) throw new InvalidOperationException("The structure refusal unexpectedly succeeded.");
            if (importing) after = Project(builder.GetStructure(token));
        }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, before, after,
            qualification = "Original fixed inputs; narrow expected diagnostic catch only. Valid import setup is outside the catch. Snapshots are observations, not atomicity assertions; unexpected failures and cancellation propagate." };
    }
}
