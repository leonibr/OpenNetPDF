namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetTextRemovalSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var builder = await CreateBuilder(asynchronous, token, associateSecondAppearance: true)
            .ConfigureAwait(false);
        var before = Summary(builder, token);
        builder.SetForm(null, token);
        var after = Summary(builder, token);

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
            after,
            reopened = reopenedSummary,
            incompleteRefusal,
            limitations = "Only one builder-authored text field with multiple widgets is admitted, with one distinct direct generated normal appearance and one widget OBJR per widget under the same Form element. Alternate or named-state, shared, copied, noncanonical, incomplete and mixed-owner profiles remain refused. The empty Form element and unrelated structure remain. No visual or accessibility result is implied."
        };
    }

    private static async Task<PdfDocumentBuilder> CreateBuilder(bool asynchronous, CancellationToken token,
        bool associateSecondAppearance)
    {
        var builder = FormAuthoringSample.Builder();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            var style = new PdfFormTextStyle(font, 12);
            const string fieldName = "sample.remove-cross-page-text";
            var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
            builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
            {
                Value = "Fixed",
                Widgets = [new(0, new(40, 650, 260, 686)), new(1, new(40, 610, 260, 646))]
            }]), token);
            builder.FillForm([new PdfFormTextUpdate(fieldName, "Fixed")], appearance, token);
            builder.RegenerateFormAppearances(appearance, token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.surviving-note", Contents = "This unrelated note stays" }, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var form = builder.AddStructureElement(new("Form"), root, token);
            var note = builder.AddStructureElement(new("Annot"), root, token);
            var first = AssertSingleWidget(builder, 0, token);
            var second = AssertSingleWidget(builder, 1, token);
            var noteAnnotation = builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>().Single();
            builder.AssociateStructureAnnotation(form, 0, first.Index, token);
            builder.AssociateStructureAnnotation(form, 1, second.Index, token);
            builder.AssociateStructureWidgetNormalAppearance(form, 0, first.Index, token);
            if (associateSecondAppearance)
                builder.AssociateStructureWidgetNormalAppearance(form, 1, second.Index, token);
            builder.AssociateStructureAnnotation(note, 0, noteAnnotation.Index, token);
            return builder;
        }
        catch
        {
            builder.Dispose();
            throw;
        }
    }

    private static async Task<object> IncompleteRefusal(bool asynchronous, CancellationToken token)
    {
        using var builder = await CreateBuilder(asynchronous, token, associateSecondAppearance: false)
            .ConfigureAwait(false);
        string before = StructureKey(builder.GetStructure(token));
        var beforeBounds = Bounds(builder, token);
        try
        {
            builder.SetForm(null, token);
            return new { refused = false, stage = "SetForm(null)" };
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
                formRetained = builder.GetForm(token) is not null,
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
        var form = elements.Single(element => element.ResolvedStandardRole == "Form");
        var note = elements.Single(element => element.ResolvedStandardRole == "Annot");
        var widgets = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>()).ToArray();
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = builder.GetForm(token)?.Fields.Count ?? 0,
            widgetCount = widgets.Length,
            formObjectReferenceCount = objects.Length,
            normalAppearanceMcrCount = appearances.Length,
            normalAppearancesDirect = appearances.All(item => item.AppearanceStateName is null),
            eachWidgetHasOneAppearance = objects.All(widget => appearances.Count(item =>
                item.PageIndex == widget.PageIndex && item.AnnotationIndex == widget.AnnotationIndex) == 1),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            emptyFormOwnerRetained = form.Children.Count == 0,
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
        var form = elements.Single(element => element.ResolvedStandardRole == "Form");
        var note = elements.Single(element => element.ResolvedStandardRole == "Annot");
        int widgetCount = 0, noteCount = 0;
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            widgetCount += annotations.Items.OfType<PdfWidgetAnnotationInfo>().Count();
            noteCount += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
        }
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = formData?.Fields.Count ?? 0,
            widgetCount,
            formObjectReferenceCount = objects.Length,
            normalAppearanceMcrCount = appearances.Length,
            normalAppearancesDirect = appearances.All(item => item.AppearanceStateName is null),
            eachWidgetHasOneAppearance = objects.All(widget => appearances.Count(item =>
                item.PageIndex == widget.PageIndex && item.AnnotationIndex == widget.AnnotationIndex) == 1),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            emptyFormOwnerRetained = form.Children.Count == 0,
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = noteCount,
            validationIssueCount = asynchronous
                ? (await document.ValidateStructureAsync(token).ConfigureAwait(false)).TotalIssueCount
                : document.ValidateStructure(token).TotalIssueCount
        };
    }

    private static PdfWidgetAnnotationInfo AssertSingleWidget(PdfDocumentBuilder builder, int page,
        CancellationToken token)
        => builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();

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
