namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormOwnedAnnotationOrder(Page Page, int SourcePage, int Ordinal, CopiedPdfObject? Widget, int LinkIndex);

    private static FormOwnedAnnotationOrder[] BindFormAnnotationOrder(CopiedPdfBatch batch, Page[] destination, int offset,
        Action<long> reserve, Action<long> charge)
    {
        reserve(ImportArrayStorage(batch.FormAnnotationOrder.Length, 40)); var rows = new FormOwnedAnnotationOrder[batch.FormAnnotationOrder.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            charge(1); var row = batch.FormAnnotationOrder[i]; int page = checked(offset + row.OccurrencePage);
            if ((uint)page >= (uint)destination.Length) throw new InvalidOperationException("An annotation order occurrence has no destination page.");
            rows[i] = new(destination[page], row.SourcePage, row.Ordinal, row.Widget, row.LinkIndex);
        }
        return rows;
    }

    // Native source rows come first in their actual Annots order. Newly authored
    // annotations have no source ordinal and are appended in their owned order.
    private void VisitFormAnnotationOrder(Page page, OwnedFormPart[] parts,
        Action<OwnedFormWidget?, NavigationLink?, OwnedAnnotation?> visit, Action<long> charge)
    {
        VisitPageAnnotations(page, parts, visit, charge);
    }

    private FormFlattenPaint[] PlanFormFlattenOrderedPaints(FormAppearanceCandidate c, OwnedFormPart[] parts,
        FormFlattenSelection selection, Func<CopiedPdfObject, CopiedPdfValue> value, out int suppressed)
    {
        c.Reserve(128); var paints = new List<FormFlattenPaint>(); int suppressedCount = 0;
        for (int p = 0; p < pageCount; p++)
        {
            c.Work(); bool retainedVisible = false;
            VisitFormAnnotationOrder(pages[p], parts, (widget, link, annotation) =>
            {
                c.Work();
                if (annotation is not null)
                {
                    var flags = (PdfFormWidgetFlags)(uint)annotation.Info.Flags;
                    if (annotation.Info is not PdfPopupAnnotationInfo && (!Hidden(flags) || (flags & PdfFormWidgetFlags.ToggleNoView) != 0)) retainedVisible = true;
                    return;
                }
                if (widget is null)
                {
                    uint flags = link!.Print ? (uint)PdfFormWidgetFlags.Print : 0;
                    if (link.Native is { } raw && FormAppearanceEntry(c, raw, "F") is { } f)
                    { f = FormAppearanceResolve(c, f); if (f.Kind != CopiedPdfKind.Number || f.Integer is not >= 0 or > uint.MaxValue) throw c.Malformed(); flags = (uint)f.Integer.Value; }
                    if (!Hidden((PdfFormWidgetFlags)flags)) retainedVisible = true;
                    return;
                }
                OwnedFormPart? owner = null;
                foreach (var part in parts) foreach (var binding in part.Widgets)
                { c.Work(); if (ReferenceEquals(binding, widget)) owner = part; }
                if (owner is null) throw new InvalidOperationException("An annotation lost its owned form part.");
                var field = owner.Snapshot.Fields[widget.Field]; bool selected = false;
                foreach (string name in selection.OrderedNames) { c.Work(name.Length + field.FullName.Length + 1L); if (name == field.FullName) selected = true; }
                if (!selected)
                {
                    var rectangle = widget.Info.Rectangle;
                    if (rectangle.Left != rectangle.Right && rectangle.Bottom != rectangle.Top
                        && (!Hidden(widget.Info.Flags) || (widget.Info.Flags & PdfFormWidgetFlags.ToggleNoView) != 0)) retainedVisible = true;
                    return;
                }
                if (SuppressFormFlattenWidget(c, field, widget.Info, selection.View)) { suppressedCount++; return; }
                if (retainedVisible) throw c.Unsupported(); // annotation-paint-order profile
                var paint = PlanFormFlattenPaint(c, owner, widget, value);
                if (paints.Count == paints.Capacity) { int capacity = checked(Math.Max(4, paints.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, IntPtr.Size)); paints.Capacity = capacity; }
                paints.Add(paint);
            }, c.Work);
        }
        var array = c.Array<FormFlattenPaint>(paints.Count, IntPtr.Size);
        for (int i = 0; i < array.Length; i++) { c.Work(); array[i] = paints[i]; }
        suppressed = suppressedCount; return array;
        bool Hidden(PdfFormWidgetFlags flags) => (flags & PdfFormWidgetFlags.Hidden) != 0
            || (selection.View == PdfFormFlattenView.Screen ? (flags & PdfFormWidgetFlags.NoView) != 0 : (flags & PdfFormWidgetFlags.Print) == 0);
    }

    private void EmitOrderedFormAnnotations(Page page, TextFragment emit, Action<long> charge)
    {
        VisitFormAnnotationOrder(page, formLifecycle?.Parts ?? [], (widget, link, annotation) =>
        {
            Span<char> buffer = stackalloc char[64]; charge(64);
            int number = annotation is not null ? CopiedOutputNumber(annotation.Native, 0) : widget is null ? link!.Object : CopiedOutputNumber(widget.Native, 0);
            int n = FormatColorPatternReference(buffer, 0, number, ColorPatternEmissionOrigin(true)); n = Append(buffer, n, " 0 R"); emit(buffer[..n]); emit(" ");
        }, charge);
    }

    private async ValueTask WriteOrderedFormAnnotationsAsync(Page page, BlankAsyncWriter writer)
    {
        // Async destination writes cannot occur inside the synchronous traversal.
        // A funded bounded list snapshots only already-admitted output numbers.
        int total = 0;
        VisitFormAnnotationOrder(page, formLifecycle?.Parts ?? [], (_, _, _) => { writer.ChargeGeometry(1); total = checked(total + 1); }, writer.ChargeGeometry);
        long held = ImportArrayStorage(total, sizeof(int));
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, held, "MaxAccountedStorageBytes", "SaveAsync");
        liveStorage += held;
        try
        {
            var numbers = new int[total]; int count = 0;
            VisitFormAnnotationOrder(page, formLifecycle?.Parts ?? [], (widget, link, annotation) =>
            { writer.ChargeGeometry(1); if (count == numbers.Length) throw new InvalidOperationException("Annotation order changed during save."); numbers[count++] = annotation is not null ? CopiedOutputNumber(annotation.Native, 0) : widget is null ? link!.Object : CopiedOutputNumber(widget.Native, 0); }, writer.ChargeGeometry);
            for (int i = 0; i < count; i++)
            {
                writer.ChargeGeometry(64); int n = FormatColorPatternReference(writer.Characters!, 0, numbers[i], writer.BytesWritten); n = Append(writer.Characters!, n, " 0 R");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            }
        }
        finally { liveStorage -= held; }
    }
}
