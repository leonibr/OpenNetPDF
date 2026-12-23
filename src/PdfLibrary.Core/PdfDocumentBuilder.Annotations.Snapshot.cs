namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private AnnotationSlot[] CurrentAnnotationSlots(AnnotationCandidate c, Page page)
    {
        int count = 0; var parts = formLifecycle?.Parts ?? [];
        VisitPageAnnotations(page, parts, (_, _, _) => { c.Work(); count++; }, c.Operation.Charge);
        RequireCapacity(options.MaxAnnotationsPerPage, count, "MaxAnnotationsPerPage", c.Operation.Name);
        var result = c.Array<AnnotationSlot>(count, IntPtr.Size); int at = 0;
        VisitPageAnnotations(page, parts, (widget, link, annotation) =>
        {
            c.Reserve(128); PdfAnnotationInfo? source = null;
            foreach (var old in page.AnnotationOrder)
            { c.Work(); if (widget is not null && ReferenceEquals(old.Widget, widget.Native) || link is not null && old.Link is { } previousLink&&SameNavigationLinkIdentity(previousLink,link)) { source = old.Source; break; } }
            result[at++] = new(link, widget?.Native, annotation, source);
        }, c.Operation.Charge);
        return result;
    }

    public PdfPageAnnotations GetAnnotations(int pageIndex, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetAnnotations), cancellationToken, AuthorizationAccess.Extract);
        var c = new AnnotationCandidate(this, operation); var page = PageAt(pageIndex);
        var slots = CurrentAnnotationSlots(c, page); var items = c.Array<PdfAnnotationInfo>(slots.Length, IntPtr.Size);
        for (int i = 0; i < items.Length; i++) items[i] = SnapshotAnnotation(c, slots, i);
        c.Reserve(128); operation.Check(); return new(pageIndex, items);
    }

    private PdfAnnotationInfo SnapshotAnnotation(AnnotationCandidate c, AnnotationSlot[] slots, int index)
    {
        var slot = slots[index]; c.Node(); c.Reserve(768);
        if (slot.Annotation is { } owned)
        {
            var common = AnnotationCommon(owned.Info, index);
            if (owned.Info is PdfTextAnnotationInfo text) return new PdfTextAnnotationInfo(common, text.Author, text.Subject,
                text.CreationDate, text.RichTextXml, text.DefaultStyle, text.Opacity, text.Color, text.IconName, text.Open,
                Linked("Popup"), Linked("IRT"), text.ReplyType, text.State, text.StateModel, text.Intent);
            if (owned.Info is PdfPopupAnnotationInfo popup) return new PdfPopupAnnotationInfo(common,
                Linked("Parent") ?? throw new InvalidOperationException("A popup lost its owner."), popup.Open);
            if (owned.Info is PdfHighlightAnnotationInfo highlight) return highlight.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfUnderlineAnnotationInfo line) return line.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfStrikeOutAnnotationInfo strike) return strike.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfSquigglyAnnotationInfo squiggly) return squiggly.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfStampAnnotationInfo stamp) return stamp.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfPolygonAnnotationInfo polygon) return polygon.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfPolyLineAnnotationInfo polyline) return polyline.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfCircleAnnotationInfo circle) return circle.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfSquareAnnotationInfo square) return square.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfLineAnnotationInfo lineInfo) return lineInfo.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            if (owned.Info is PdfInkAnnotationInfo ink) return ink.WithRelationships(common,Linked("Popup"),Linked("IRT"));
            throw new InvalidOperationException("Unknown note owner.");

            int? Linked(string name)
            {
                var target = FormEntry(owned.Native.FormOutputValue ?? owned.Native.Value, name)?.Target;
                if (target is null) return null;
                for (int p = 0; p < slots.Length; p++) { c.Work(); if (ReferenceEquals(slots[p].Annotation?.Native, target)) return p; }
                throw new InvalidOperationException("An annotation relationship lost its page owner.");
            }
        }
        if (slot.Link is { } link)
        {
            PdfNavigationTarget? target;
            if (link.Target.Destination is { } destination)
            { var v = destination.Value; c.Reserve(192); target = new PdfPageDestinationTarget(new(destination.Page.Index, v.Kind, v.Left, v.Bottom, v.Right, v.Top, v.Zoom)); }
            else if (link.Target.Name is { } name) target = new PdfNamedDestinationTarget(name);
            else if (link.Target.Uri is { } uri) target = new PdfUriTarget(uri);
            else target = null;
            var value = new PdfLinkAnnotation(link.Rectangle, target, link.Contents, link.Print) { OptionalContentMembershipId = link.OptionalContent?.Id };
            var common = slot.Source is { } source ? AnnotationCommon(source, index) with { Rectangle = link.Rectangle, Contents = link.Contents, Flags=(source.Flags&~PdfAnnotationFlags.Print)|(link.Print?PdfAnnotationFlags.Print:0) }
                : new PdfAnnotationCommonInfo(index, link.Rectangle, link.Print ? PdfAnnotationFlags.Print : 0, null, link.Contents, null, link.OptionalContent?.Id, new(false, false, false, false, null, []));
            if (slot.Source is PdfLinkAnnotationInfo native)
            {
                var quads = c.Array<PdfAnnotationQuad>(link.QuadPoints?.Length / 8 ?? native.Quads.Count, IntPtr.Size);
                for (int p = 0; p < quads.Length; p++)
                {
                    c.Work(); c.Reserve(256);
                    if (link.QuadPoints is { } q) { int b = p * 8; quads[p] = new(new(q[b], q[b + 1]), new(q[b + 2], q[b + 3]), new(q[b + 4], q[b + 5]), new(q[b + 6], q[b + 7])); }
                    else quads[p] = native.Quads[p];
                }
                return new PdfLinkAnnotationInfo(common, value, native.Color, native.Border, native.HighlightMode, quads);
            }
            return new PdfLinkAnnotationInfo(common, value, null, null, PdfLinkHighlightMode.None, []);
        }
        if (slot.Widget is { } widget)
        {
            var value = widget.FormOutputValue ?? widget.Value;
            var rectangle = FormEntry(value, "Rect") ?? throw new InvalidOperationException();
            double N(int at) { var n = rectangle.Items[at]; return n.Integer is { } integer ? integer : n.Real; }
            var rect = new PdfPageBox(N(0), N(1), N(2), N(3)); var f = FormEntry(value, "F");
            var common = slot.Source is { } source ? AnnotationCommon(source, index) with { Rectangle = rect }
                : new PdfAnnotationCommonInfo(index, rect, (PdfAnnotationFlags)(f?.Integer ?? 0), null, null, null, null, CopiedAnnotationAppearance(c, value));
            return new PdfWidgetAnnotationInfo(common with { Appearance = CopiedAnnotationAppearance(c, value) });
        }
        throw new InvalidOperationException("An annotation slot has no owner.");
    }

    private static PdfAnnotationCommonInfo AnnotationCommon(PdfAnnotationInfo info, int index) =>
        new(index, info.Rectangle, info.Flags, info.Name, info.Contents, info.ModifiedDate, info.OptionalContentId, info.Appearance)
        { BorderStyle = info.BorderStyle, LegacyBorder = info.LegacyBorder };

    private PdfAnnotationAppearanceInfo CopiedAnnotationAppearance(AnnotationCandidate c, CopiedPdfValue dictionary)
    {
        var ap = FormEntry(dictionary, "AP"); if (ap is null) return new(false, false, false, false, null, []);
        var resolved = ap.Target?.Value ?? ap; var n = FormEntry(resolved, "N"); bool states = n is not null && n.Kind == CopiedPdfKind.Dictionary;
        var names = c.Array<string>(states ? n!.Entries.Length : 0, IntPtr.Size);
        for (int i = 0; i < names.Length; i++) names[i] = Decode(n!.Entries[i].Name);
        var state = FormEntry(dictionary, "AS"); c.Reserve(128);
        return new(n is not null, FormEntry(resolved, "R") is not null, FormEntry(resolved, "D") is not null, states,
            state is null ? null : Decode(state.Bytes), names);
        string Decode(byte[] bytes)
        {
            c.Reserve(128L + 2L * bytes.Length);
            return string.Create(bytes.Length, (bytes, c), static (span, s) => { for (int i = 0; i < span.Length; i++) { s.c.Work(); if (!PdfDocEncodingData.TryDecode(s.bytes[i], out span[i])) throw s.c.Unsupported(); } });
        }
    }
}
