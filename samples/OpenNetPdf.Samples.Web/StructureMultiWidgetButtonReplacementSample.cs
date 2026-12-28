namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetButtonReplacementSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;
        var checkbox = await RunCase(radio: false, asynchronous, token).ConfigureAwait(false);
        var radio = await RunCase(radio: true, asynchronous, token).ConfigureAwait(false);
        var incompleteRefusal = IncompleteRefusal(token);
        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            checkbox,
            radio,
            incompleteRefusal,
            limitations = "Replacement requires one complete builder-authored multi-widget checkbox or radio field with exact Off/on state MCRs and OBJRs under one Form owner. It preserves OBJR widget/page ordinals, retires old AP MCRs and ParentTree domains, and requires callers to regenerate and explicitly associate new states. Incomplete, mixed-owner, mismatched page/type/cardinality, aliased/shared, copied, filtered, noncanonical, extra-state, rollover and down-appearance profiles remain refused. No visual, viewer or PDF/UA behavior is claimed."
        };
    }

    private static async Task<object> RunCase(bool radio, bool asynchronous, CancellationToken token)
    {
        using var builder = CreateBuilder(radio, appearanceWidgetCount: 2, out var form, token);
        var before = Summary(builder, token);
        builder.SetForm(new([Replacement(radio)]), token);
        var afterReplacement = Summary(builder, token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        for (int page = 0; page < 2; page++)
        {
            var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
            builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index, token);
        }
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

    private static PdfDocumentBuilder CreateBuilder(bool radio, int appearanceWidgetCount,
        out PdfStructureElement form, CancellationToken token)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            builder.SetForm(new([Original(radio)]), token);
            builder.RegenerateFormAppearances(cancellationToken: token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.replace.surviving-note", Contents = "This unrelated note stays" }, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            form = builder.AddStructureElement(new("Form"), root, token);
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

    private static PdfFormFieldDefinition Original(bool radio)
        => radio
            ? new PdfRadioFieldDefinition("sample.replace.radio", [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 650, 80, 690)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("sample.replace.checkbox", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 650, 80, 690)), "Enabled")]) { Value = "Off" };

    private static PdfFormFieldDefinition Replacement(bool radio)
        => radio
            ? new PdfRadioFieldDefinition("sample.replace.radio", [
                new(new(0, new(50, 640, 90, 680)), "Primary"),
                new(new(1, new(50, 600, 90, 640)), "Secondary")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("sample.replace.checkbox", [
                new(new(0, new(50, 640, 90, 680)), "Active"),
                new(new(1, new(50, 600, 90, 640)), "Active")]) { Value = "Off" };

    private static object IncompleteRefusal(CancellationToken token)
    {
        using var builder = CreateBuilder(radio: false, appearanceWidgetCount: 1, out _, token);
        var before = StructureKey(builder.GetStructure(token));
        var beforeBounds = WidgetBounds(builder, token);
        try
        {
            builder.SetForm(new([Replacement(radio: false)]), token);
            return new { refused = false, stage = "SetForm(replacement)" };
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
                originalFormRetained = builder.GetForm(token)?.Fields.Single().FullName == "sample.replace.checkbox",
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
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (Page: page, widget.Index))).ToArray();
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = builder.GetForm(token)?.Fields.Count ?? 0,
            widgetCount = widgets.Length,
            formObjectReferenceCount = objects.Length,
            objectReferencesMatchCurrentWidgets = objects.Length == widgets.Length && objects.All(reference =>
                widgets.Any(widget => reference.PageIndex == widget.Page && reference.AnnotationIndex == widget.Index)),
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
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
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        int widgetCount = 0, noteCount = 0;
        var widgets = new List<(int Page, int Index)>();
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            foreach (var widget in annotations.Items.OfType<PdfWidgetAnnotationInfo>())
            { widgets.Add((page, widget.Index)); widgetCount++; }
            noteCount += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
        }
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        var validation = asynchronous
            ? await document.ValidateStructureAsync(token).ConfigureAwait(false)
            : document.ValidateStructure(token);
        return new
        {
            fieldCount = formData?.Fields.Count ?? 0,
            widgetCount,
            formObjectReferenceCount = objects.Length,
            objectReferencesMatchCurrentWidgets = objects.Length == widgets.Count && objects.All(reference =>
                widgets.Any(widget => reference.PageIndex == widget.Page && reference.AnnotationIndex == widget.Index)),
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            emptyFormOwnerRetained = form.Children.Count == 0,
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = noteCount,
            validationIssueCount = validation.TotalIssueCount
        };
    }

    private static object[] StateMappings(PdfStructureMarkedContentInfo[] appearances)
        => appearances.OrderBy(item => item.PageIndex).ThenBy(item => item.AnnotationIndex).ThenBy(item => item.StreamIndex)
            .Select(item => (object)new
            {
                item.PageIndex,
                item.AnnotationIndex,
                state = item.AppearanceStateName is { } name ? System.Text.Encoding.ASCII.GetString(name.ToArray()) : null,
                item.StreamIndex
            }).ToArray();

    private static (int Page, double Left, double Top)[] WidgetBounds(PdfDocumentBuilder builder, CancellationToken token)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left, widget.Rectangle.Top)))
            .ToArray();

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{marked.PageIndex}:{marked.AnnotationIndex}:{marked.StreamIndex}:{(marked.AppearanceStateName is { } name ? Convert.ToHexString(name.ToArray()) : "-")}",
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
