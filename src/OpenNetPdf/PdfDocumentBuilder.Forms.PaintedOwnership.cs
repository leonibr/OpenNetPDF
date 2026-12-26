namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private bool FormFlattenReachesBatch(CopiedPdfBatch? batch, PatternOperation operation, CancellationToken token)
    {
        if (batch is null) return false;
        using var scratch = PatternOperation.Borrow(this, operation.Name, operation.Charge, operation.Reserve, operation.Release, operation.Check);
        var c = new FormAppearanceCandidate(this, scratch); bool found = false;
        if (annotationOwnerActive)
        {
            var livePages = c.Array<Page>(pageCount, IntPtr.Size); for (int p = 0; p < pageCount; p++) { c.Work(); livePages[p] = pages[p]; }
            var ordinary = CollectRemovalPaintedClosure(livePages, c.Work, c.Reserve, c.Release);
            for (int i = 0; i < ordinary.Count; i++) { c.Work(); Visit(ordinary.Objects[i]); }
        }
        for (int p = 0; p < pageCount; p++)
            for (var stamp = pages[p].Stamps; stamp is not null; stamp = stamp.Next)
            {
                c.Work(); if (stamp.FlattenPaint is not { } paint) continue;
                _ = MeasureFormFillGraph(c, paint.AppearanceReference, obj => obj.Value, Visit, token);
                if (paint.Membership is { } membership) _ = MeasureFormFillGraph(c, membership, obj => obj.Value, Visit, token);
            }
        return found;
        void Visit(CopiedPdfObject obj) { foreach (var owned in batch.Objects) { c.Work(); if (ReferenceEquals(owned, obj)) { found = true; break; } } }
    }

    private void MarkCopiedFormFontUses(Action<long> charge)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                charge(1); if (!obj.SaveReachable || obj.FormFont is not { } font) continue;
                for (var use = usedFonts; use is not null; use = use.Next)
                { charge(1); if (use.Shaped == obj.FormFontShaped && ReferenceEquals(use.Font, font)) { use.Id = -1; break; } }
            }
    }

    private bool HasReachableFormFontUse(FontUse use, Action<long> charge)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                charge(1);
                if (obj.SaveReachable && obj.FormFontShaped == use.Shaped
                    && ReferenceEquals(obj.FormFont, use.Font)) return true;
            }
        return false;
    }
}
