using OpenNetPdf;

namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAppearanceSample
{
    private static async Task<Result> RunGeneratedWidgetAlternateAppearance(bool asynchronous, CancellationToken token)
    {
        using var builder = Builder();
        builder.AddPage(PdfPageSize.Letter);
        const string fieldName = "fixed.pushbutton";
        builder.SetForm(new([new PdfPushButtonFieldDefinition(fieldName)
        {
            Widgets = [new(0, new(40, 650, 320, 690))
            {
                Caption = "",
                RolloverCaption = "",
                DownCaption = ""
            }]
        }]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var widget = builder.GetAnnotations(0, token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var form = builder.AddStructureElement(new("Form"), root, token);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, token);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, token);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widget.Index, PdfStructureAppearanceKind.Rollover, token);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widget.Index, PdfStructureAppearanceKind.Down, token);
        var before = Project(builder.GetStructure(token));
        string? duplicateIssue = null;
        try { builder.AssociateStructureWidgetAlternateAppearance(form, 0, widget.Index, PdfStructureAppearanceKind.Rollover, token); }
        catch (InvalidOperationException) { duplicateIssue = "DuplicateAssociation"; }
        builder.RegenerateFormAppearances(cancellationToken: token);
        var regenerated = Project(builder.GetStructure(token));
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, token);
        var afterScale = Snapshot(builder, 1, token);

        builder.SetForm(new([new PdfPushButtonFieldDefinition(fieldName)
        {Widgets=[new(0,new(20,325,160,345)){Caption="",RolloverCaption="",DownCaption=""}]}]),token);
        var afterReplacement=Snapshot(builder,1,token);
        builder.RegenerateFormAppearances(cancellationToken:token);
        var replacementWidget=builder.GetAnnotations(0,token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
        builder.AssociateStructureWidgetNormalAppearance(form,0,replacementWidget.Index,token);
        builder.AssociateStructureWidgetAlternateAppearance(form,0,replacementWidget.Index,
            PdfStructureAppearanceKind.Rollover,token);
        builder.AssociateStructureWidgetAlternateAppearance(form,0,replacementWidget.Index,
            PdfStructureAppearanceKind.Down,token);
        var afterReplacementAssociation=Snapshot(builder,1,token);

        using var first = new MemoryStream();
        using var second = new MemoryStream();
        using var removed = new MemoryStream();
        await ContentInventorySample.Save(builder, first, asynchronous, token).ConfigureAwait(false);
        await ContentInventorySample.Save(builder, second, asynchronous, token).ConfigureAwait(false);
        second.Position = 0;
        var source = await Open(second, asynchronous, token).ConfigureAwait(false);
        object reopened;
        try { reopened = await Snapshot(source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        builder.SetForm(null,token);
        var afterRemoval=Snapshot(builder,1,token);
        await ContentInventorySample.Save(builder,removed,asynchronous,token).ConfigureAwait(false);
        object removedReopened;
        var removedSource=await Open(removed,asynchronous,token).ConfigureAwait(false);
        try{removedReopened=await Snapshot(removedSource,asynchronous,token).ConfigureAwait(false);}
        finally{await ContentInventorySample.Close(removedSource,asynchronous).ConfigureAwait(false);}
        var refusal=RunUnassociatedAlternateRemovalRefusal(token);
        token.ThrowIfCancellationRequested();
        return new(removed.ToArray(), new
        {
            status = "Implemented — verification deferred",
            recipe = "generated-widget-alternate",
            associationOrder = new[] { "Normal", "Rollover", "Down" },
            beforeRegeneration = before,
            afterRegeneration = regenerated,
            afterScale,
            afterReplacement,
            afterReplacementAssociation,
            reopened,
            afterRemoval,
            removedReopened,
            duplicateIssue,
            removalRefusal=refusal,
            limitations = "Only the exact single-field, single-widget authored pushbutton with direct current generated Normal, Rollover and Down Form streams is supported. Each kind has an independent StructParents domain. ScaleContent preserves the tagged domains; SetForm(replacement) retires old AP domains and remaps the Form OBJR, after which the caller regenerates and explicitly associates the replacement streams. SetForm(null) removes the widget OBJR and every associated AP domain while retaining the Form structure element. Authored Form elements cannot have child structure elements in the current public builder API. Captions and form values are not included. Missing associations, state maps, aliased or copied streams remain fail-closed. No viewer-state, visual or accessibility result is implied."
        });
    }

    private static object RunUnassociatedAlternateRemovalRefusal(CancellationToken token)
    {
        using var builder=Builder();builder.AddPage(PdfPageSize.Letter);
        builder.SetForm(new([new PdfPushButtonFieldDefinition("fixed.refusal-pushbutton")
        {Widgets=[new(0,new(40,650,320,690)){Caption="",RolloverCaption="",DownCaption=""}]}]),token);
        builder.RegenerateFormAppearances(cancellationToken:token);
        var widget=builder.GetAnnotations(0,token).Items.OfType<PdfWidgetAnnotationInfo>().Single();
        var root=builder.AddStructureElement(new("Document"){Language="en-GB"},null,token);
        var form=builder.AddStructureElement(new("Form"),root,token);
        builder.AssociateStructureAnnotation(form,0,widget.Index,token);
        builder.AssociateStructureWidgetNormalAppearance(form,0,widget.Index,token);
        builder.AssociateStructureWidgetAlternateAppearance(form,0,widget.Index,PdfStructureAppearanceKind.Rollover,token);
        var before=Snapshot(builder,1,token);string outcome="unexpectedly removed";
        try{builder.SetForm(null,token);}
        catch(PdfException error) when(error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-041")
        {outcome="PDF-041";}
        return new{outcome,before,after=Snapshot(builder,1,token)};
    }
}
