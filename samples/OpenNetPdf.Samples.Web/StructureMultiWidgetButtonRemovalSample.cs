namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetButtonRemovalSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;
        var checkbox = await RunCompleteCase(radio: false, asynchronous, token).ConfigureAwait(false);
        var radio = await RunCompleteCase(radio: true, asynchronous, token).ConfigureAwait(false);
        var incompleteRefusal = IncompleteRefusal(token);
        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            checkbox,
            radio,
            incompleteRefusal,
            limitations = "Supports one builder-authored multi-widget checkbox or radio field with exactly Off and one distinct generated on-state appearance per widget, each associated under the same Form element. Incomplete, mixed-owner, aliased, copied, filtered, noncanonical, extra-state, rollover and down-appearance profiles remain refused. The empty Form element and unrelated annotations remain; this does not claim visual, viewer or PDF/UA behavior."
        };
    }

    private static async Task<object> RunCompleteCase(bool radio, bool asynchronous, CancellationToken token)
    {
        using var builder = CreateBuilder(radio, appearanceWidgetCount: 2, token);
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
        return new { before, after, reopened = reopenedSummary };
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, int appearanceWidgetCount, CancellationToken token)
    {
        var builder = FormAuthoringSample.Builder();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            PdfFormFieldDefinition field = radio
                ? new PdfRadioFieldDefinition("sample.remove.radio", [
                    new(new(0, new(40, 650, 80, 690)), "First"),
                    new(new(1, new(40, 650, 80, 690)), "Second")]) { Value = "Off" }
                : new PdfCheckBoxFieldDefinition("sample.remove.checkbox", [
                    new(new(0, new(40, 650, 80, 690)), "Enabled"),
                    new(new(1, new(40, 650, 80, 690)), "Enabled")]) { Value = "Off" };
            builder.SetForm(new([field]), token);
            builder.RegenerateFormAppearances(cancellationToken: token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.remove.surviving-note", Contents = "This unrelated note stays" }, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var form = builder.AddStructureElement(new("Form"), root, token);
            var note = builder.AddStructureElement(new("Annot"), root, token);
            for (int page = 0; page < 2; page++)
            {
                var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
                builder.AssociateStructureAnnotation(form, page, widget.Index, token);
                if (page < appearanceWidgetCount)
                    builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index, token);
            }
            var annotation = builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>().Single();
            builder.AssociateStructureAnnotation(note, 0, annotation.Index, token);
            return builder;
        }
        catch
        {
            builder.Dispose();
            throw;
        }
    }

    private static object IncompleteRefusal(CancellationToken token)
    {
        using var builder = CreateBuilder(radio: false, appearanceWidgetCount: 1, token);
        var before = StructureKey(builder.GetStructure(token));
        var beforeBounds = WidgetBounds(builder, token);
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
                widgetBoundsUnchanged = beforeBounds.SequenceEqual(WidgetBounds(builder, token))
            };
        }
    }

    private static object Summary(PdfDocumentBuilder builder, CancellationToken token)
    {
        var structure = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The authored structure was not available.");
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        var widgets = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>()).ToArray();
        return RelationshipSummary(builder.GetForm(token)?.Fields.Count ?? 0, widgets.Length, form, note,
            builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>().Count(), null);
    }

    private static async Task<object> Summary(PdfDocument document, bool asynchronous, CancellationToken token)
    {
        var structure = asynchronous
            ? await document.GetStructureAsync(token).ConfigureAwait(false)
            : document.GetStructure(token);
        var formData = asynchronous
            ? await document.GetFormAsync(token).ConfigureAwait(false)
            : document.GetForm(token);
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        int widgets = 0, notes = 0;
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            widgets += annotations.Items.OfType<PdfWidgetAnnotationInfo>().Count();
            notes += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
        }
        var validation = asynchronous
            ? await document.ValidateStructureAsync(token).ConfigureAwait(false)
            : document.ValidateStructure(token);
        return RelationshipSummary(formData?.Fields.Count ?? 0, widgets, form, note, notes,
            validation.TotalIssueCount);
    }

    private static object RelationshipSummary(int fieldCount, int widgetCount, PdfStructureElementInfo form,
        PdfStructureElementInfo note, int noteCount, long? validationIssues)
    {
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount,
            widgetCount,
            formObjectReferenceCount = objects.Length,
            normalAppearanceMcrCount = appearances.Length,
            states = appearances.OrderBy(item => item.PageIndex).ThenBy(item => item.AnnotationIndex)
                .Select(item => new
                {
                    item.PageIndex,
                    item.AnnotationIndex,
                    state = item.AppearanceStateName is { } name ? System.Text.Encoding.ASCII.GetString(name.ToArray()) : null,
                    item.StreamIndex
                }).ToArray(),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            emptyFormOwnerRetained = form.Children.Count == 0,
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = noteCount,
            validationIssueCount = validationIssues
        };
    }

    private static (int Page, double Left, double Top)[] WidgetBounds(PdfDocumentBuilder builder, CancellationToken token)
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
