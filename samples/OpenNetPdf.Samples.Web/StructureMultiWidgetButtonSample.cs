using System.Collections.Generic;

namespace OpenNetPdf.Samples.Web;

internal static class StructureMultiWidgetButtonSample
{
    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        token = deadline.Token;
        using var output = ContentInventorySample.Slab();
        using var repeated = ContentInventorySample.Slab();

        object before, afterFill, reopened;
        bool checkboxUpdated, radioUpdated;
        string mixedFieldRefusal = "not observed";
        using (var builder = FormAuthoringSample.Builder())
        {
            builder.AddPage(PdfPageSize.Letter);
            var checkbox = new PdfCheckBoxFieldDefinition("sample.checkbox-group",
                [new(new(0, new(32, 650, 56, 674)), "Enabled"),
                 new(new(0, new(32, 610, 56, 634)), "Enabled")])
            { Value = "Off", DefaultValue = "Off" };
            var radio = new PdfRadioFieldDefinition("sample.radio-group",
                [new(new(0, new(220, 650, 244, 674)), "First"),
                 new(new(0, new(220, 610, 244, 634)), "Second")])
            { Value = "Off", DefaultValue = "Off" };
            var unrelatedPushbutton = new PdfPushButtonFieldDefinition("sample.unrelated-pushbutton")
            { Widgets = [new(0, new(420, 650, 500, 680)) { Caption = "Inert" }] };
            builder.SetForm(new([checkbox, radio, unrelatedPushbutton]), token);

            var widgets = builder.GetAnnotations(0, token).Items
                .OfType<PdfWidgetAnnotationInfo>().OrderBy(item => item.Index).ToArray();
            if (widgets.Length != 5)
                throw new InvalidOperationException("The fixed button fixture did not create five widgets.");

            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var checkboxOwner = builder.AddStructureElement(new("Form"), document, token);
            var radioOwner = builder.AddStructureElement(new("Form"), document, token);
            foreach (var widget in widgets.Take(2))
            {
                builder.AssociateStructureAnnotation(checkboxOwner, 0, widget.Index, token);
                builder.AssociateStructureWidgetNormalAppearance(checkboxOwner, 0, widget.Index, token);
            }
            foreach (var widget in widgets.Skip(2).Take(2))
            {
                builder.AssociateStructureAnnotation(radioOwner, 0, widget.Index, token);
                builder.AssociateStructureWidgetNormalAppearance(radioOwner, 0, widget.Index, token);
            }

            before = Summary(builder.GetStructure(token), builder.GetForm(token));
            var unrelatedWidget = widgets[4];
            try { builder.AssociateStructureAnnotation(checkboxOwner, 0, unrelatedWidget.Index, token); }
            catch (InvalidOperationException) { mixedFieldRefusal = nameof(InvalidOperationException); }
            if (mixedFieldRefusal == "not observed")
                throw new InvalidOperationException("The mixed-field association unexpectedly succeeded.");

            builder.FillForm([
                new PdfFormCheckBoxUpdate("sample.checkbox-group", "Enabled"),
                new PdfFormRadioUpdate("sample.radio-group", 1)
            ], cancellationToken: token);
            builder.RegenerateFormAppearances(cancellationToken: token);
            var afterForm = builder.GetForm(token);
            checkboxUpdated = afterForm?.Fields.OfType<PdfCheckBoxFieldInfo>()
                .Single().Value == "Enabled";
            radioUpdated = afterForm?.Fields.OfType<PdfRadioFieldInfo>()
                .Single().Value == "Second";
            afterFill = Summary(builder.GetStructure(token), afterForm);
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
            checkboxUpdated,
            radioUpdated,
            mixedFieldRefusal,
            secondSaveBytes = repeated.Length,
            note = "One semantic Form owner represents each two-widget button field. The response reports relationship counts only; field values, state names and PDF bytes remain private. It makes no viewer, visual or PDF/UA claim."
        };
    }

    private static object Summary(PdfStructure? structure, PdfForm? form)
    {
        if (structure is null || form is null)
            throw new InvalidOperationException("The fixed multi-widget button structure was not available.");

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
                .Select(reference => reference.AnnotationIndex).Where(index => index.HasValue)
                .Select(index => index!.Value).ToArray();
            var normalStates = element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                    && item.AppearanceKind == PdfStructureAppearanceKind.Normal)
                .ToArray();
            return new
            {
                widgetCount = widgets.Length,
                normalStateStreamCount = normalStates.Length,
                eachWidgetHasTwoNormalStates = widgets.All(widget => normalStates.Count(item => item.AnnotationIndex == widget) == 2)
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
