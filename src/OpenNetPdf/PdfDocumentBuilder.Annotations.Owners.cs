namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private AnnotationSlot[] StageAnnotationOwnerSlots(AnnotationCandidate c, Page page,
        NavigationLink[]? links = null, CopiedPdfObject[]? widgets = null)
    {
        var old = CurrentAnnotationSlots(c, page); int oldCount = 0;
        foreach (var slot in old) { c.Work(); if (links is not null ? slot.Link is not null : slot.Widget is not null) oldCount++; }
        int added = links?.Length ?? widgets?.Length ?? 0;
        int count = checked(old.Length - oldCount + added);
        RequireCapacity(options.MaxAnnotationsPerPage, count, "MaxAnnotationsPerPage", c.Operation.Name);
        var result = c.Array<AnnotationSlot>(count, IntPtr.Size); int at = 0, ownerAt = 0;
        foreach (var slot in old)
        {
            c.Work(); bool replace = links is not null ? slot.Link is not null : slot.Widget is not null;
            if (!replace) result[at++] = slot;
            else if (ownerAt < added) result[at++] = OwnedSlot(ownerAt++);
        }
        while (ownerAt < added) result[at++] = OwnedSlot(ownerAt++);
        return result;
        AnnotationSlot OwnedSlot(int index) { c.Reserve(128); return links is not null ? new(links[index], null, null) : new(null, widgets![index], null); }
    }

    private (Page Page, AnnotationSlot[] Slots)[] StageFormAnnotationSlots(PatternOperation operation, OwnedFormPart[] parts, CancellationToken token)
    {
        var c = new AnnotationCandidate(this, operation); var result = c.Array<(Page, AnnotationSlot[])>(pageCount, 24);
        for (int p = 0; p < pageCount; p++)
        {
            int count = 0; foreach (var part in parts) foreach (var widget in part.Widgets) { c.Work(); if (ReferenceEquals(widget.Page, pages[p])) count++; }
            var widgets = c.Array<CopiedPdfObject>(count, IntPtr.Size); int at = 0;
            foreach (var part in parts) foreach (var widget in part.Widgets) { c.Work(); if (ReferenceEquals(widget.Page, pages[p])) widgets[at++] = widget.Native; }
            result[p] = (pages[p], StageAnnotationOwnerSlots(c, pages[p], widgets: widgets));
        }
        using (var quota = PatternOperation.Borrow(this, operation.Name, operation.Charge, operation.Reserve, operation.Release, operation.Check))
            MeasureAnnotationCandidate(new(this, quota), imported: result, token: token);
        return result;
    }

    private void PublishAnnotationSlots((Page Page, AnnotationSlot[] Slots)[] bindings)
    { foreach (var binding in bindings) { binding.Page.AnnotationOrder = binding.Slots; if (binding.Slots.Length != 0) annotationOwnerActive = true; } }
}
