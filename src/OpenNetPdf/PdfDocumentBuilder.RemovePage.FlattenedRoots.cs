namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // One funded typed closure for the surviving page roots. Semantic output
    // backlinks are deliberately excluded, as in the ordinary save inventory.
    private (CopiedPdfObject[] Objects, int Count, long Storage) CollectRemovalPaintedClosure(Page[] candidate,
        Action<long> charge, Action<long> reserve, Action<long> release)
    {
        bool hasPaint = false;
        foreach (var page in candidate) foreach (var slot in page.AnnotationOrder)
        { charge(1); if (slot.Annotation is not null) hasPaint = true; }
        foreach (var page in candidate) for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        { charge(1); if (stamp.FlattenPaint is not null) hasPaint = true; }
        if (!hasPaint) return ([], 0, 0);
        long storage = ImportArrayStorage(copiedObjectCount, IntPtr.Size); reserve(storage); charge(copiedObjectCount);
        var objects = new CopiedPdfObject[copiedObjectCount]; int count = 0;
        long scratch = ImportArrayStorage(CopiedEmitFrameCapacity, 16); reserve(scratch); charge(2L * CopiedEmitFrameCapacity);
        var frames = new RemovalFrame[CopiedEmitFrameCapacity];
        try
        {
            foreach (var page in candidate) foreach (var slot in page.AnnotationOrder)
            { charge(1); if (slot.Annotation is { } annotation) Visit(annotation.Reference); }
            foreach (var page in candidate)
            for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
            {
                charge(1); if (stamp.FlattenPaint is not { } paint) continue;
                Visit(paint.AppearanceReference); if (paint.Membership is { } membership) Visit(membership);
            }
            for (int i = 0; i < count; i++) { charge(1); Visit(objects[i].Value); }
            return (objects, count, storage);
        }
        finally { Array.Clear(frames); release(scratch); }

        void Visit(CopiedPdfValue root)
        {
            int depth = 1; frames[0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var item = frame.Value;
                    if (frame.Next == 0 && item.Kind == CopiedPdfKind.Reference)
                    {
                        var target = item.Target ?? throw new InvalidOperationException("Unbound painted reference.");
                        if (!RemovalPaintContains(objects, count, target, charge))
                        {
                            bool owned = false;
                            for (var batch = copiedBatches; batch is not null && !owned; batch = batch.Next)
                            foreach (var obj in batch.Objects)
                            { charge(1); if (ReferenceEquals(obj, target)) { owned = true; break; } }
                            if (!owned || count == objects.Length) throw new InvalidOperationException("Painted closure crosses its owner.");
                            objects[count++] = target;
                        }
                    }
                    CopiedPdfValue? child = item.Kind switch {
                        CopiedPdfKind.Array => frame.Next < item.Items.Length ? item.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < item.Entries.Length ? item.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw new InvalidOperationException("Painted direct depth exceeds its admitted profile.");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }
    }

    private static bool RemovalPaintContains(CopiedPdfObject[] objects, int count, CopiedPdfObject target, Action<long> charge)
    {
        for (int i = 0; i < count; i++) { charge(1); if (ReferenceEquals(objects[i], target)) return true; }
        return false;
    }

    private static bool RemovalPaintUsesFont(CopiedPdfObject[] objects, int count, FontUse use, Action<long> charge)
    {
        for (int i = 0; i < count; i++)
        {
            charge(1); var obj = objects[i];
            if (ReferenceEquals(obj.FormFont, use.Font) && obj.FormFontShaped == use.Shaped) return true;
            if (obj.FormParagraphRecipe is not FormParagraphAppearance recipe) continue;
            foreach (var glyph in recipe.Paint.Glyphs)
            { charge(1); if (ReferenceEquals(glyph.Use, use)) return true; }
        }
        return false;
    }
}
