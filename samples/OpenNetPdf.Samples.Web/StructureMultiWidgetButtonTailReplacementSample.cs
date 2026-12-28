namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetButtonTailReplacementSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;
        var checkbox = await RunCase(radio: false, asynchronous, token).ConfigureAwait(false);
        var radio = await RunCase(radio: true, asynchronous, token).ConfigureAwait(false);
        var truncationRefusal = TruncationRefusal(token);
        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            checkbox,
            radio,
            truncationRefusal,
            limitations = "Only a complete builder-authored multi-widget checkbox/radio group may retain its tagged prefix. Replacement keeps each old widget at the same field ordinal and page, retires old state MCRs, and leaves appended widgets unassociated. Callers explicitly regenerate and re-associate the retained widgets. Truncation, page/type/cardinality/field changes in the retained prefix, incomplete or mixed-owner groups, copied, shared, filtered, noncanonical, extra-state and alternate appearances remain refused."
        };
    }

    private static async Task<object> RunCase(bool radio, bool asynchronous, CancellationToken token)
    {
        using var builder = CreateBuilder(radio, out var form, token);
        var before = Summary(builder, token);
        builder.SetForm(new([Replacement(radio, widgetCount: 3)]), token);
        var afterReplacement = Summary(builder, token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        foreach (var (page, widget) in RetainedWidgets(builder, token))
            builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index, token);
        var afterAssociation = Summary(builder, token);

        using var output = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        output.Position = 0;
        var reopened = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token).ConfigureAwait(false)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        object reopenedSummary;
        try { reopenedSummary = await Summary(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
        return new { before, afterReplacement, afterAssociation, reopened = reopenedSummary };
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, out PdfStructureElement form, CancellationToken token)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            builder.SetForm(new([Original(radio)]), token);
            builder.RegenerateFormAppearances(cancellationToken: token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.tail.surviving-note", Contents = "This unrelated note stays" }, token);
            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            form = builder.AddStructureElement(new("Form"), root, token);
            var note = builder.AddStructureElement(new("Annot"), root, token);
            foreach (int page in new[] { 0, 1 })
            {
                var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
                builder.AssociateStructureAnnotation(form, page, widget.Index, token);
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

    private static PdfFormFieldDefinition Original(bool radio)
        => radio
            ? new PdfRadioFieldDefinition("sample.tail.radio", [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 610, 80, 650)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("sample.tail.checkbox", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 610, 80, 650)), "Enabled")]) { Value = "Off" };

    private static PdfFormFieldDefinition Replacement(bool radio, int widgetCount)
        => radio
            ? new PdfRadioFieldDefinition("sample.tail.radio", widgetCount == 3
                ? [new(new(0, new(50, 640, 90, 680)), "Primary"),
                   new(new(1, new(50, 600, 90, 640)), "Secondary"),
                   new(new(0, new(250, 640, 290, 680)), "Tertiary")]
                : [new(new(0, new(50, 640, 90, 680)), "Primary")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("sample.tail.checkbox", widgetCount == 3
                ? [new(new(0, new(50, 640, 90, 680)), "Active"),
                   new(new(1, new(50, 600, 90, 640)), "Active"),
                   new(new(0, new(250, 640, 290, 680)), "Active")]
                : [new(new(0, new(50, 640, 90, 680)), "Active")]) { Value = "Off" };

    private static object TruncationRefusal(CancellationToken token)
    {
        using var builder = CreateBuilder(radio: false, out _, token);
        var before = StructureKey(builder.GetStructure(token));
        try
        {
            builder.SetForm(new([Replacement(radio: false, widgetCount: 1)]), token);
            return new { refused = false, stage = "SetForm(replacement)" };
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
                originalWidgetCount = builder.GetForm(token)?.Fields.Single().Widgets.Count ?? 0,
                structureUnchanged = before == StructureKey(builder.GetStructure(token))
            };
        }
    }

    private static object Summary(PdfDocumentBuilder builder, CancellationToken token)
    {
        var structure = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The authored structure was not available.");
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        var widgets = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left, widget.Index))).ToArray();
        var tail = widgets.Where(widget => widget.Left == 250).ToArray();
        return new
        {
            fieldCount = builder.GetForm(token)?.Fields.Count ?? 0,
            widgetCount = widgets.Length,
            formObjectReferenceCount = objects.Length,
            retainedPrefixReferencesMatch = objects.All(reference => widgets.Any(widget =>
                widget.page == reference.PageIndex && widget.Index == reference.AnnotationIndex)),
            tailWidgetCount = tail.Length,
            tailObjectReferenceCount = objects.Count(reference => tail.Any(widget =>
                widget.page == reference.PageIndex && widget.Index == reference.AnnotationIndex)),
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
            tailAppearanceMcrCount = appearances.Count(item => tail.Any(widget =>
                widget.page == item.PageIndex && widget.Index == item.AnnotationIndex)),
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
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        var widgets = new List<(int Page, double Left, int Index)>();
        int notes = 0;
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            widgets.AddRange(annotations.Items.OfType<PdfWidgetAnnotationInfo>()
                .Select(widget => (page, widget.Rectangle.Left, widget.Index)));
            notes += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
        }
        var tail = widgets.Where(widget => widget.Left == 250).ToArray();
        var validation = asynchronous
            ? await document.ValidateStructureAsync(token).ConfigureAwait(false)
            : document.ValidateStructure(token);
        return new
        {
            fieldCount = formData?.Fields.Count ?? 0,
            widgetCount = widgets.Count,
            formObjectReferenceCount = objects.Length,
            retainedPrefixReferencesMatch = objects.All(reference => widgets.Any(widget =>
                widget.Page == reference.PageIndex && widget.Index == reference.AnnotationIndex)),
            tailWidgetCount = tail.Length,
            tailObjectReferenceCount = objects.Count(reference => tail.Any(widget =>
                widget.Page == reference.PageIndex && widget.Index == reference.AnnotationIndex)),
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
            tailAppearanceMcrCount = appearances.Count(item => tail.Any(widget =>
                widget.Page == item.PageIndex && widget.Index == item.AnnotationIndex)),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = notes,
            validationIssueCount = validation.TotalIssueCount
        };
    }

    private static IEnumerable<(int Page, PdfWidgetAnnotationInfo Widget)> RetainedWidgets(
        PdfDocumentBuilder builder, CancellationToken token)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Where(widget => widget.Rectangle.Left == 50)
            .Select(widget => (page, widget))).OrderBy(item => item.page);

    private static object[] StateMappings(PdfStructureMarkedContentInfo[] appearances)
        => appearances.OrderBy(item => item.PageIndex).ThenBy(item => item.AnnotationIndex).ThenBy(item => item.StreamIndex)
            .Select(item => (object)new
            {
                item.PageIndex,
                item.AnnotationIndex,
                state = item.AppearanceStateName is { } name ? System.Text.Encoding.ASCII.GetString(name.ToArray()) : null,
                item.StreamIndex
            }).ToArray();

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
