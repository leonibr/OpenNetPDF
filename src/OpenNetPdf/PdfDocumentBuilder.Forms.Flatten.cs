namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Converts complete selected fields into ordinary page paint. This is not secure erasure.</summary>
    public PdfFormFlattenResult FlattenForm(PdfFormFlattenOptions? options = null, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(FlattenForm), cancellationToken, AuthorizationAccess.General);
        RequireUntaggedFormEdit(operation);
        var c = new FormAppearanceCandidate(this, operation); c.Reserve(1024);
        var before = FormSnapshotForOperation();
        var selection = PrepareFormFlattenSelection(c, before, options);
        if (before is null || selection.OrderedNames.Length == 0)
        {
            c.Reserve(256);
            var empty = before is null ? new PdfFormFlattenResult([], [], [], 0, 0,
                selection.AppearanceMode == PdfFormFlattenAppearanceMode.PreserveExistingNormal)
                : FormFlattenReport(c, before, selection, 0, 0);
            operation.CommitRetained(c.Storage); return empty;
        }
        if (formLifecycle is null) throw c.Unsupported();
        // Regeneration and final field removal share this operation and remain
        // unpublished. A later geometry/order/quota refusal publishes neither.
        FormFillPlan fill;
        if (selection.AppearanceMode == PdfFormFlattenAppearanceMode.Regenerate)
        {
            c.Reserve(128);
            var appearances = new PdfFormAppearanceOptions { FieldNames = selection.OrderedNames,
                Styles = selection.Appearances?.Styles ?? [], ReplaceNativeAppearance = selection.Appearances?.ReplaceNativeAppearance ?? false };
            fill = StageFormFill(operation, null, appearances, cancellationToken, regenerate: true);
        }
        else
        {
            c.Reserve(256); fill = new FormFillPlan { Lifecycle = formLifecycle, Uses = authoredFormFontUses,
                FontCount = usedFontCount, FontObjects = usedFontObjectCount, ObjectCount = copiedObjectCount, Serial = formImportSerial };
        }
        var sourceParts = fill.Lifecycle.Parts;
        CopiedPdfValue GeneratedValue(CopiedPdfObject obj)
        { foreach (var pair in fill.Values) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Value; } return obj.Value; }
        CopiedPdfValue GeneratedOutput(CopiedPdfObject obj)
        { foreach (var pair in fill.Lifecycle.Outputs) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Output; } return obj.FormOutputValue ?? GeneratedValue(obj); }
        var paints = PlanFormFlattenOrderedPaints(c, sourceParts, selection, GeneratedValue, out int suppressed);
        var pagePlan = StageFormFlattenPages(c, paints, GeneratedValue, cancellationToken);
        var retention = StageFormFlattenRetention(c, sourceParts, selection, GeneratedValue, GeneratedOutput);
        CopiedPdfValue Value(CopiedPdfObject obj)
        { foreach (var pair in retention.Values) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Value; } return GeneratedValue(obj); }
        CopiedPdfValue Output(CopiedPdfObject obj)
        { foreach (var pair in retention.Outputs) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Output; } return GeneratedOutput(obj); }
        var remaining = c.Array<OwnedFormPart>(retention.Parts.Length, IntPtr.Size);
        for (int i = 0; i < remaining.Length; i++) { c.Work(); remaining[i] = retention.Parts[i].Part; }
        var destination = c.Array<Page>(pageCount, IntPtr.Size);
        for (int i = 0; i < destination.Length; i++) { c.Work(); destination[i] = pages[i]; }
        var lifecycle = StageFormLifecycle(remaining, destination, c.Reserve, c.Work, operation.Name,
            candidateValue: Value, candidateOutput: Output, candidateHierarchy: Hierarchy);
        var metrics = c.Array<(CopiedPdfBatch, long, long, int)>(sourceParts.Length, 32);
        var batches = c.Array<(CopiedPdfBatch, CopiedPdfObject[], PdfForm)>(sourceParts.Length, 32);
        var optionCounts = c.Array<int>(sourceParts.Length, 4);
        long text = 0, appearancesBytes = 0, nodes = 0, optionCount = 0;
        for (int p = 0; p < sourceParts.Length; p++)
        {
            c.Work(); var part = sourceParts[p]; PdfForm? snapshot = null;
            foreach (var next in remaining) { c.Work(); if (ReferenceEquals(part.Batch, next.Batch)) snapshot = next.Snapshot; }
            var objects = part.Batch.Objects;
            foreach (var staged in fill.Batches) { c.Work(); if (ReferenceEquals(part.Batch, staged.Batch)) objects = staged.Objects; }
            batches[p] = (part.Batch, objects, snapshot!);
            if (snapshot is null) { metrics[p] = (part.Batch, 0, 0, 0); continue; }
            var totals = MeasureFormFillGraph(c, part.Batch.FormRoot!, Value, _ => c.Work(), cancellationToken);
            text = checked(text + totals.Text); appearancesBytes = checked(appearancesBytes + totals.Appearance); nodes = checked(nodes + totals.Nodes);
            metrics[p] = (part.Batch, totals.Text, totals.Appearance, checked((int)totals.Nodes));
            long optionsInPart = 0;
            foreach (var field in snapshot.Fields)
            {
                c.Work(); optionsInPart = checked(optionsInPart + (field switch {
                    PdfComboBoxFieldInfo combo => combo.Options.Count, PdfListBoxFieldInfo list => list.Options.Count,
                    PdfCheckBoxFieldInfo check => check.Widgets.Count, PdfRadioFieldInfo radio => radio.Widgets.Count, _ => 0 }));
            }
            RequireCapacity(this.options.MaxFormOptions, optionsInPart, "MaxFormOptions", operation.Name);
            optionCounts[p] = checked((int)optionsInPart); optionCount = checked(optionCount + optionsInPart);
        }
        RequireCapacity(this.options.MaxFormTextBytes, text, "MaxFormTextBytes", operation.Name);
        RequireCapacity(this.options.MaxFormAppearanceBytes, appearancesBytes, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(this.options.MaxFormNodes, nodes, "MaxFormNodes", operation.Name);
        RequireCapacity(this.options.MaxFormOptions, optionCount, "MaxFormOptions", operation.Name);
        var changes = c.Array<(CopiedPdfObject, CopiedPdfValue)>(checked(fill.Values.Length + retention.Values.Length), 24);
        int at = 0; foreach (var pair in fill.Values) { c.Work(); changes[at++] = pair; }
        foreach (var pair in retention.Values) { c.Work(); changes[at++] = pair; }
        var report = FormFlattenReport(c, before, selection, paints.Length, suppressed);
        long extraObjects = 0;
        foreach (var page in pagePlan) { c.Work(); extraObjects = checked(extraObjects + (page.Page.HasFrame ? 0 : 2) + AddedStampScopeObjects(page.Page) + (page.Page.StampTransparency is null ? 1 : 0)); }
        RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount
            + fill.FontObjects + usedImageObjectCount + fill.ObjectCount + ScaleObjectCount + extraObjects,
            "MaxIndirectObjects", operation.Name);
        // Conservative overlap funding retains provisional candidate allocations;
        // no generated paint/font storage is refunded merely because its field
        // has disappeared. The ordinary page closure now owns that artwork.
        (Page Page,AnnotationSlot[] Slots)[] annotationBindings;
        using(var annotationOperation=PatternOperation.Borrow(this,operation.Name,c.Work,c.Reserve,c.Release,operation.Check))
        {annotationBindings=StageFormAnnotationSlots(annotationOperation,remaining,cancellationToken);annotationOperation.Commit();}
        var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            annotationsFor:page=>{foreach(var binding in annotationBindings){c.Work();if(ReferenceEquals(binding.Page,page))return binding.Slots;}return [];},
            valueFor:FinalValue,outputFor:FinalOutput,
            formRootFor:batch=>{foreach(var part in remaining){c.Work();if(ReferenceEquals(part.Batch,batch))return batch.FormRoot;}return null;},
            extraRoots:(visit,_)=>{foreach(var row in pagePlan)for(var stamp=row.Head;stamp is not null;stamp=stamp.Next)
                {c.Work();if(stamp.FlattenPaint is { } paint){visit(paint.AppearanceReference);if(paint.Membership is { } membership)visit(membership);}}});
        fill.Storage = checked(fill.Storage + c.Storage);
        fill.Values = changes; fill.Lifecycle = lifecycle; fill.Batches = batches; fill.Metrics = metrics;
        operation.Check(); CommitFormFill(operation, fill,plaintext:plaintext,plaintextPrepared:true,deferPlaintextRetirement:true);
        // Everything below is assignment-only publication under the same guard.
        foreach (var next in retention.Parts) next.Part.Batch.FormHierarchyObjects = next.HierarchyObjects;
        for (int p = 0; p < sourceParts.Length; p++) sourceParts[p].Batch.FormOptions = optionCounts[p];
        foreach (var batch in retention.RemovedRoots)
        { batch.FormRoot = null; batch.FormSnapshot = null; batch.FormWidgets = []; batch.FormWidgetFields = []; batch.FormHierarchyObjects = []; batch.FormOptions = 0; }
        CommitFormFlattenPages(pagePlan);
        // A later SetForm may release the form-scoped authoring pool. Painted
        // APs can still borrow its owned objects, so transfer the entire pool
        // conservatively to ordinary lifetime storage without refunding it.
        if (paints.Length != 0) authoredFormStorage = 0;
        if (remaining.Length == 0) PublishFormLifecycle(null);
        PublishAnnotationSlots(annotationBindings);
        plaintext?.Apply();
        return report;

        CopiedPdfValue? FinalValue(CopiedPdfObject obj)
        {foreach(var pair in lifecycle.Values){c.Work();if(ReferenceEquals(pair.Object,obj))return pair.Value;}return Value(obj);}
        CopiedPdfValue? FinalOutput(CopiedPdfObject obj)
        {foreach(var pair in lifecycle.Outputs){c.Work();if(ReferenceEquals(pair.Object,obj))return pair.Output;}return Output(obj);}

        CopiedPdfObject[] Hierarchy(CopiedPdfBatch batch)
        { foreach (var next in retention.Parts) { c.Work(); if (ReferenceEquals(next.Part.Batch, batch)) return next.HierarchyObjects; } throw new InvalidOperationException("A retained form part has no hierarchy."); }
    }
}
