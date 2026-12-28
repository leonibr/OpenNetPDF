namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetTextScaleSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter);
        builder.AddPage(PdfPageSize.Letter);
        var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        const string fieldName = "sample.scale-text-group";
        var style = new PdfFormTextStyle(font, 12);
        var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
        builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "Before",
            Widgets = [new(0, new(40, 650, 250, 686)), new(1, new(40, 610, 250, 646))]
        }]), token);
        builder.FillForm([new PdfFormTextUpdate(fieldName, "Before")], appearance, token);
        builder.RegenerateFormAppearances(appearance, token);
        var widgets = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
                .OfType<PdfWidgetAnnotationInfo>().Select(widget => (Page: page, Widget: widget)))
            .OrderBy(item => item.Page).ToArray();
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var form = builder.AddStructureElement(new("Form"), root, token);
        foreach (var widget in widgets)
        {
            token.ThrowIfCancellationRequested();
            builder.AssociateStructureAnnotation(form, widget.Page, widget.Widget.Index, token);
            builder.AssociateStructureWidgetNormalAppearance(form, widget.Page, widget.Widget.Index, token);
        }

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
        try { reopenedSummary = Summary(reopened, token); }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }

        var incompleteAssociationRefusal = await IncompleteAssociationRefusal(asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            before,
            afterFirstPage,
            afterBothPages,
            reopened = reopenedSummary,
            incompleteAssociationRefusal,
            limitations = "ScaleContent supports one builder-authored text field with two or more widgets across pages when each has a distinct direct generated normal appearance and matching OBJR/MCR under the same Form element. Each resize changes widget geometry only on the selected page. Incomplete, shared-stream, alternate and named-state relationships remain refused. Geometry is reported from annotation rectangles; no renderer, viewer or accessibility result is implied."
        };
    }

    private static object Summary(PdfDocumentBuilder builder, CancellationToken token)
    {
        var structure = builder.GetStructure(token)
            ?? throw new InvalidOperationException("The tagged multi-widget structure was not available.");
        var widgetBounds = Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
                .OfType<PdfWidgetAnnotationInfo>().Select(widget => (Page: page, Widget: widget)))
            .OrderBy(item => item.Page).ThenBy(item => item.Widget.Rectangle.Bottom)
            .Select(item => new
            {
                page = item.Page,
                left = item.Widget.Rectangle.Left,
                bottom = item.Widget.Rectangle.Bottom,
                right = item.Widget.Rectangle.Right,
                top = item.Widget.Rectangle.Top
            }).ToArray();
        var formElement = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var objects = formElement.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = formElement.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = builder.GetForm(token)?.Fields.Count ?? 0,
            widgetBounds,
            widgetAssociationCount = objects.Length,
            normalAppearanceAssociationCount = appearances.Length,
            allNormalAppearancesDirect = appearances.All(item => item.AppearanceStateName is null),
            eachWidgetHasOneAppearance = objects.All(widget => appearances.Count(item =>
                item.PageIndex == widget.PageIndex && item.AnnotationIndex == widget.AnnotationIndex) == 1),
            distinctAppearanceDomainCount = appearances.Select(item => item.StreamIndex).Distinct().Count()
        };
    }

    private static object Summary(PdfDocument document, CancellationToken token)
    {
        var structure = document.GetStructure(token)
            ?? throw new InvalidOperationException("The reopened tagged multi-widget structure was not available.");
        var widgets = Enumerable.Range(0, 2).SelectMany(page => document.GetAnnotations(page, token).Items
                .OfType<PdfWidgetAnnotationInfo>().Select(widget => (Page: page, Widget: widget)))
            .OrderBy(item => item.Page).ThenBy(item => item.Widget.Rectangle.Bottom).ToArray();
        var formElement = Flatten(structure).Single(element => element.ResolvedStandardRole == "Form");
        var objects = formElement.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = formElement.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        return new
        {
            fieldCount = document.GetForm(token)?.Fields.Count ?? 0,
            widgetBounds = widgets.Select(item => new
            {
                page = item.Page,
                left = item.Widget.Rectangle.Left,
                bottom = item.Widget.Rectangle.Bottom,
                right = item.Widget.Rectangle.Right,
                top = item.Widget.Rectangle.Top
            }).ToArray(),
            widgetAssociationCount = objects.Length,
            normalAppearanceAssociationCount = appearances.Length,
            allNormalAppearancesDirect = appearances.All(item => item.AppearanceStateName is null),
            eachWidgetHasOneAppearance = objects.All(widget => appearances.Count(item =>
                item.PageIndex == widget.PageIndex && item.AnnotationIndex == widget.AnnotationIndex) == 1),
            distinctAppearanceDomainCount = appearances.Select(item => item.StreamIndex).Distinct().Count(),
            validationIssueCount = document.ValidateStructure(token).TotalIssueCount
        };
    }

    private static async Task<object> IncompleteAssociationRefusal(bool asynchronous, CancellationToken token)
    {
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter);
        builder.AddPage(PdfPageSize.Letter);
        var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        const string fieldName = "sample.incomplete-cross-page-text";
        var style = new PdfFormTextStyle(font, 12);
        var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
        builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "Fixed",
            Widgets = [new(0, new(40, 650, 250, 686)), new(1, new(40, 610, 250, 646))]
        }]), token);
        builder.FillForm([new PdfFormTextUpdate(fieldName, "Fixed")], appearance, token);
        builder.RegenerateFormAppearances(appearance, token);
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var form = builder.AddStructureElement(new("Form"), root, token);
        var widget = AssertSingleWidget(builder, 0, token);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, token);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, token);
        string before = StructureKey(builder.GetStructure(token));
        var beforeBounds = Bounds(builder, token);
        try
        {
            builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
            return new { refused = false, stage = "ResizePage" };
        }
        catch (PdfException error) when (error.FeatureId == "PDF-041")
        {
            return new
            {
                refused = true,
                error.Code,
                error.FeatureId,
                structureUnchanged = before == StructureKey(builder.GetStructure(token)),
                widgetBoundsUnchanged = beforeBounds.SequenceEqual(Bounds(builder, token))
            };
        }
    }

    private static PdfWidgetAnnotationInfo AssertSingleWidget(PdfDocumentBuilder builder, int page, CancellationToken token)
        => builder.GetAnnotations(page, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();

    private static (int Page, double Left, double Bottom, double Right, double Top)[] Bounds(
        PdfDocumentBuilder builder, CancellationToken token)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, token).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left,
                widget.Rectangle.Bottom, widget.Rectangle.Right, widget.Rectangle.Top))).ToArray();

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
        var pending = new Stack<PdfStructureElementInfo>(structure.RootElements.Reverse());
        while (pending.Count != 0)
        {
            var current = pending.Pop();
            yield return current;
            foreach (var child in current.Children.Reverse())
                if (child is PdfStructureElementInfo nested) pending.Push(nested);
        }
    }
}
