using System.Collections.Generic;

namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetTextSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;
        using var output = ContentInventorySample.Slab();
        using var repeated = ContentInventorySample.Slab();

        object before, afterFill, reopened;
        bool valueUpdated;
        string mixedFieldRefusal = "not observed";
        using (var builder = FormAuthoringSample.Builder())
        {
            builder.AddPage(PdfPageSize.Letter);
            builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            const string textFieldName = "sample.tagged-text-group";
            const string otherFieldName = "sample.unrelated-button";
            PdfFormAppearanceOptions appearance = new()
            { Styles = [new(textFieldName) { TextStyle = new(font, 12) }] };
            builder.SetForm(new([
                new PdfTextFieldDefinition(textFieldName, new(font, 12))
                {
                    Value = "Before",
                    Widgets = [new(0, new(32, 650, 280, 686)), new(1, new(32, 610, 280, 646))]
                },
                new PdfPushButtonFieldDefinition(otherFieldName)
                { Widgets = [new(0, new(420, 650, 500, 680)) { Caption = "Inert" }] }
            ]), token);
            builder.FillForm([new PdfFormTextUpdate(textFieldName, "Before")], appearance, token);
            builder.RegenerateFormAppearances(appearance, token);

            var first = builder.GetAnnotations(0, token).Items.OfType<PdfWidgetAnnotationInfo>()
                .Single(item => item.Rectangle.Left == 32);
            var unrelated = builder.GetAnnotations(0, token).Items.OfType<PdfWidgetAnnotationInfo>()
                .Single(item => item.Rectangle.Left == 420);
            var second = builder.GetAnnotations(1, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var form = builder.AddStructureElement(new("Form"), document, token);
            builder.AssociateStructureAnnotation(form, 0, first.Index, token);
            builder.AssociateStructureAnnotation(form, 1, second.Index, token);
            builder.AssociateStructureWidgetNormalAppearance(form, 0, first.Index, token);
            builder.AssociateStructureWidgetNormalAppearance(form, 1, second.Index, token);

            before = Summary(builder.GetStructure(token), builder.GetForm(token));
            try { builder.AssociateStructureAnnotation(form, 0, unrelated.Index, token); }
            catch (InvalidOperationException) { mixedFieldRefusal = nameof(InvalidOperationException); }
            if (mixedFieldRefusal == "not observed")
                throw new InvalidOperationException("The mixed-field association unexpectedly succeeded.");

            builder.FillForm([new PdfFormTextUpdate(textFieldName, "After")], appearance, token);
            builder.RegenerateFormAppearances(appearance, token);
            valueUpdated = builder.GetForm(token)?.Fields.OfType<PdfTextFieldInfo>().Single().Value == "After";
            afterFill = Summary(builder.GetStructure(token), builder.GetForm(token));
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }

        output.Position = 0;
        var reopenedDocument = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token).ConfigureAwait(false)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        try
        {
            var structure = asynchronous
                ? await reopenedDocument.GetStructureAsync(token).ConfigureAwait(false)
                : reopenedDocument.GetStructure(token);
            var form = asynchronous
                ? await reopenedDocument.GetFormAsync(token).ConfigureAwait(false)
                : reopenedDocument.GetForm(token);
            reopened = Summary(structure, form);
        }
        finally
        {
            await ContentInventorySample.Close(reopenedDocument, asynchronous).ConfigureAwait(false);
        }

        token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred",
            asynchronous,
            before,
            afterFill,
            reopened,
            valueUpdated,
            mixedFieldRefusal,
            secondSaveBytes = repeated.Length,
            note = "One caller-authored Form owner represents the two-widget text field. The response reports counts and presence only; field names, values, state names and PDF bytes remain private. It makes no visual, viewer or PDF/UA claim."
        };
    }

    private static object Summary(PdfStructure? structure, PdfForm? form)
    {
        if (structure is null || form is null)
            throw new InvalidOperationException("The fixed multi-widget text structure was not available.");

        var elements = new List<PdfStructureElementInfo>();
        var pending = new Stack<PdfStructureElementInfo>(structure.RootElements.Reverse());
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            elements.Add(element);
            foreach (var child in element.Children.Reverse())
                if (child is PdfStructureElementInfo nested) pending.Push(nested);
        }

        var owners = elements.Where(element => element.ResolvedStandardRole == "Form").Select(element =>
        {
            var widgets = element.Children.OfType<PdfStructureObjectReferenceInfo>()
                .Where(reference => reference.Kind == PdfStructureObjectKind.Annotation)
                .Where(reference => reference.AnnotationIndex.HasValue)
                .Select(reference => (Page: reference.PageIndex, Annotation: reference.AnnotationIndex!.Value)).ToArray();
            var normalStates = element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                    && item.AppearanceKind == PdfStructureAppearanceKind.Normal)
                .ToArray();
            return new
            {
                widgetCount = widgets.Length,
                normalAppearanceCount = normalStates.Length,
                allDirectNormalAppearances = normalStates.All(item => item.AppearanceStateName is null),
                eachWidgetHasOneNormalAppearance = widgets.All(widget => normalStates.Count(item =>
                    item.PageIndex == widget.Page && item.AnnotationIndex == widget.Annotation) == 1)
            };
        }).ToArray();

        return new
        {
            fieldCount = form.Fields.Count,
            widgetCount = form.Fields.Sum(field => field.Widgets.Count),
            formOwners = owners
        };
    }
}
