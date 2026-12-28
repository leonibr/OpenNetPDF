namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetButtonScaleSample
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
            limitations = "Supports one builder-authored multi-widget checkbox or radio field with exact Off/on state MCRs and OBJRs under one Form owner. Each resize changes only widget geometry on the selected page; state streams and ParentTree domains remain associated. Incomplete, mixed-owner, aliased/shared, copied, filtered, noncanonical, extra-state, rollover and down-appearance profiles remain refused. No visual, viewer or PDF/UA behavior is claimed."
        };
    }

    private static async Task<object> RunCase(bool radio, bool asynchronous, CancellationToken token)
    {
        using var builder = CreateBuilder(radio, associateAppearanceWidgets: 2, out _, token);
        var before = Summary(builder, token);
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
        var afterFirstPage = Summary(builder, token);
        builder.ResizePage(1, new(306, 396), PdfPageResizeMode.ScaleContent, token);
        var afterBothPages = Summary(builder, token);

        using var output = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        output.Position = 0;
        var reopened = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token).ConfigureAwait(false)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        object reopenedSummary;
        try { reopenedSummary = await Summary(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
        return new { before, afterFirstPage, afterBothPages, reopened = reopenedSummary };
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, int associateAppearanceWidgets,
        out PdfStructureElement form, CancellationToken token)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            PdfFormFieldDefinition field = radio
                ? new PdfRadioFieldDefinition("sample.scale.radio", [
                    new(new(0, new(40, 650, 80, 690)), "First"),
                    new(new(1, new(40, 610, 80, 650)), "Second")]) { Value = "Off" }
                : new PdfCheckBoxFieldDefinition("sample.scale.checkbox", [
                    new(new(0, new(40, 650, 80, 690)), "Enabled"),
                    new(new(1, new(40, 610, 80, 650)), "Enabled")]) { Value = "Off" };
            builder.SetForm(new([field]), token);
            builder.RegenerateFormAppearances(cancellationToken: token);
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
            { Name = "sample.scale.surviving-note", Contents = "This unrelated note stays" }, token);

            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            form = builder.AddStructureElement(new("Form"), root, token);
            var note = builder.AddStructureElement(new("Annot"), root, token);
            for (int page = 0; page < 2; page++)
            {
                var widget = builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
                builder.AssociateStructureAnnotation(form, page, widget.Index, token);
                if (page < associateAppearanceWidgets)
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
        using var builder = CreateBuilder(radio: false, associateAppearanceWidgets: 1, out _, token);
        string before = StructureKey(builder.GetStructure(token));
        var beforeBounds = WidgetBounds(builder, token);
        try
        {
            builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            return new { refused = false, stage = "ResizePage(ScaleContent)" };
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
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
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            widgetRectangles = WidgetBounds(builder, token).Select(rectangle => new
            {
                page = rectangle.Page,
                left = rectangle.Left,
                bottom = rectangle.Bottom,
                right = rectangle.Right,
                top = rectangle.Top
            }).ToArray(),
            formObjectReferenceCount = objects.Length,
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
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
        var form = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var note = Flatten(structure).Single(element => element.ResolvedStandardRole == "Annot");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        var rectangles = new List<object>();
        int notes = 0;
        for (int page = 0; page < document.PageCount; page++)
        {
            token.ThrowIfCancellationRequested();
            var annotations = asynchronous
                ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : document.GetAnnotations(page, token);
            rectangles.AddRange(annotations.Items.OfType<PdfWidgetAnnotationInfo>().Select(widget => (object)new
            {
                page,
                left = widget.Rectangle.Left,
                bottom = widget.Rectangle.Bottom,
                right = widget.Rectangle.Right,
                top = widget.Rectangle.Top
            }));
            notes += annotations.Items.OfType<PdfTextAnnotationInfo>().Count();
        }
        var validation = asynchronous
            ? await document.ValidateStructureAsync(token).ConfigureAwait(false)
            : document.ValidateStructure(token);
        return new
        {
            widgetRectangles = rectangles,
            formObjectReferenceCount = objects.Length,
            normalAppearanceMcrCount = appearances.Length,
            states = StateMappings(appearances),
            distinctAppearanceStreamCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            unrelatedNoteAssociationCount = note.Children.OfType<PdfStructureObjectReferenceInfo>().Count(),
            unrelatedTextAnnotationCount = notes,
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

    private static (int Page, double Left, double Bottom, double Right, double Top)[] WidgetBounds(
        PdfDocumentBuilder builder, CancellationToken token)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget =>
                (page, widget.Rectangle.Left, widget.Rectangle.Bottom, widget.Rectangle.Right, widget.Rectangle.Top)))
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
