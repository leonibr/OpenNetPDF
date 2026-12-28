namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetTextReplacementSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        var scenario = await CreateBuilder(asynchronous, token, appearanceAssociationCount: 2)
            .ConfigureAwait(false);
        using var builder = scenario.Builder;
        var before = Summary(builder, token);

        builder.SetForm(Replacement(scenario.Style, mismatchPages: false), token);
        var afterReplacement = Summary(builder, token);
        const string replacementValue = "New value";
        builder.FillForm([new PdfFormTextUpdate("sample.replace-cross-page-text", replacementValue)],
            scenario.Appearance, token);
        builder.RegenerateFormAppearances(scenario.Appearance, token);
        for (int page = 0; page < 2; page++)
        {
            token.ThrowIfCancellationRequested();
            var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
            builder.AssociateStructureWidgetNormalAppearance(scenario.Form, page, widget.Index, token);
        }
        var afterReassociation = Summary(builder, token);

        using var output = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        output.Position = 0;
        var reopened = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token).ConfigureAwait(false)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        object reopenedSummary;
        try { reopenedSummary = await Summary(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }

        var incompleteRefusal = await IncompleteRefusal(asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            before,
            afterReplacement,
            afterReassociation,
            reopened = reopenedSummary,
            incompleteRefusal,
            limitations = "Only one builder-authored text field with multiple widgets is admitted. Widget order, field identity, cardinality and page mapping must remain exact; old appearances must be unique direct generated normal streams with one MCR and OBJR per widget under the same Form element. Callers regenerate and explicitly re-associate new normal appearances. Alternate, named-state, shared, copied, noncanonical, incomplete and mixed-owner profiles remain refused. No visual or accessibility result is implied."
        };
    }

    private static async Task<(PdfDocumentBuilder Builder, PdfFormTextStyle Style, PdfStructureElement Form,
        PdfFormAppearanceOptions Appearance)> CreateBuilder(bool asynchronous, CancellationToken token,
        int appearanceAssociationCount)
    {
        var builder = FormAuthoringSample.Builder();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            var style = new PdfFormTextStyle(font, 12);
            const string fieldName = "sample.replace-cross-page-text";
            var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
            builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
            {
                Value = "Original",
                Widgets = [new(0, new(40, 650, 260, 686)), new(1, new(40, 610, 260, 646))]
            }]), token);
            builder.FillForm([new PdfFormTextUpdate(fieldName, "Original")], appearance, token);
            builder.RegenerateFormAppearances(appearance, token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.replacement-note", Contents = "This unrelated note stays" }, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var form = builder.AddStructureElement(new("Form"), root, token);
            var note = builder.AddStructureElement(new("Annot"), root, token);
            for (int page = 0; page < 2; page++)
            {
                var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
                builder.AssociateStructureAnnotation(form, page, widget.Index, token);
                if (appearanceAssociationCount > page)
                    builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index, token);
            }
            var noteAnnotation = builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>().Single();
            builder.AssociateStructureAnnotation(note, 0, noteAnnotation.Index, token);
            return (builder, style, form, appearance);
        }
        catch
        {
            builder.Dispose();
            throw;
        }
    }

    private static PdfFormDefinition Replacement(PdfFormTextStyle style, bool mismatchPages)
    {
        const string fieldName = "sample.replace-cross-page-text";
        return new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "New value",
            Widgets = mismatchPages
                ? [new(0, new(42, 648, 262, 684)), new(0, new(42, 608, 262, 644))]
                : [new(0, new(42, 648, 262, 684)), new(1, new(42, 608, 262, 644))]
        }]);
    }

    private static async Task<object> IncompleteRefusal(bool asynchronous, CancellationToken token)
    {
        var scenario = await CreateBuilder(asynchronous, token, appearanceAssociationCount: 1)
            .ConfigureAwait(false);
        using var builder = scenario.Builder;
        string before = StructureKey(builder.GetStructure(token));
        var beforeBounds = Bounds(builder, token);
        try
        {
            builder.SetForm(Replacement(scenario.Style, mismatchPages: false), token);
            return new { refused = false, stage = "SetForm(replacement)" };
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
                originalFormRetained = builder.GetForm(token) is not null,
                structureUnchanged = before == StructureKey(builder.GetStructure(token)),
                widgetBoundsUnchanged = beforeBounds.SequenceEqual(Bounds(builder, token))
            };
        }
    }

    private static object Summary(PdfDocumentBuilder builder, CancellationToken token)
    {
        var structure = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The authored structure was not available.");
        var elements = Flatten(structure).ToArray();
        var form = elements.Single(element => element.Role == "Form");
        var note = elements.Single(element => element.Role == "Annot");
        var widgets = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (Page: page, Widget: widget))).ToArray();
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = builder.GetForm(token)?.Fields.Count ?? 0,
            widgetCount = widgets.Length,
            formObjectReferenceCount = objects.Length,
            objectReferencesMatchCurrentWidgets = widgets.All(item => objects.Count(reference =>
                reference.PageIndex == item.Page && reference.AnnotationIndex == item.Widget.Index) == 1),
            normalAppearanceMcrCount = appearances.Length,
            eachWidgetHasOneAppearance = widgets.All(item => appearances.Count(appearance =>
                appearance.PageIndex == item.Page && appearance.AnnotationIndex == item.Widget.Index) == 1),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>().Count()
        };
    }

    private static async Task<object> Summary(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var structure = asynchronous
            ? await document.GetStructureAsync(token).ConfigureAwait(false)
            : document.GetStructure(token);
        var formData = asynchronous
            ? await document.GetFormAsync(token).ConfigureAwait(false)
            : document.GetForm(token);
        var elements = Flatten(structure).ToArray();
        var form = elements.Single(element => element.Role == "Form");
        var note = elements.Single(element => element.Role == "Annot");
        int noteCount = 0;
        var widgets = new List<(int Page, PdfWidgetAnnotationInfo Widget)>();
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            noteCount += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
            widgets.AddRange(annotations.Items.OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget)));
        }
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = formData?.Fields.Count ?? 0,
            widgetCount = widgets.Count,
            formObjectReferenceCount = objects.Length,
            objectReferencesMatchCurrentWidgets = widgets.All(item => objects.Count(reference =>
                reference.PageIndex == item.Page && reference.AnnotationIndex == item.Widget.Index) == 1),
            normalAppearanceMcrCount = appearances.Length,
            eachWidgetHasOneAppearance = widgets.All(item => appearances.Count(appearance =>
                appearance.PageIndex == item.Page && appearance.AnnotationIndex == item.Widget.Index) == 1),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = noteCount,
            validationIssueCount = asynchronous
                ? (await document.ValidateStructureAsync(token).ConfigureAwait(false)).TotalIssueCount
                : document.ValidateStructure(token).TotalIssueCount
        };
    }

    private static (int Page, double Left, double Top)[] Bounds(PdfDocumentBuilder builder, CancellationToken token)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left, widget.Rectangle.Top)))
            .ToArray();

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{marked.PageIndex}:{marked.AnnotationIndex}:{marked.StreamIndex}",
                _ => child.GetType().Name
            }))));

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructure? structure)
    {
        if (structure is null) yield break;
        foreach (var root in structure.RootElements)
            foreach (var element in Flatten(root)) yield return element;
    }

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructureElementInfo element)
    {
        yield return element;
        foreach (var child in element.Children.OfType<PdfStructureElementInfo>())
            foreach (var descendant in Flatten(child)) yield return descendant;
    }
}
