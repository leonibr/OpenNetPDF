namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormFlattenMapping(PathEditMatrix Placement, PathEditMatrix Effective,
        double Left, double Bottom, double Right, double Top);
    private sealed record FormFlattenPaint(OwnedFormWidget Widget, CopiedPdfObject Appearance,
        CopiedPdfValue? Membership, FormFlattenMapping Mapping);

    private FormFlattenPaint PlanFormFlattenPaint(FormAppearanceCandidate c, OwnedFormPart part, OwnedFormWidget widget,
        Func<CopiedPdfObject, CopiedPdfValue> value)
    {
        var dictionary = value(widget.Native);
        var ap = FormAppearanceEntry(c, dictionary, "AP") ?? throw c.Unsupported();
        if (FormAppearanceResolve(c, ap).Kind == CopiedPdfKind.Null) throw c.Unsupported();
        var normal = FormAppearanceEntry(c, ap, "N") ?? throw c.Unsupported();
        if (FormAppearanceResolve(c, normal).Kind == CopiedPdfKind.Null) throw c.Unsupported();
        CopiedPdfObject? appearance = normal.Kind == CopiedPdfKind.Reference && normal.Target?.Stream is not null ? normal.Target : null;
        if (appearance is null)
        {
            var states = FormAppearanceResolve(c, normal);
            if (states.Kind != CopiedPdfKind.Dictionary) throw c.Malformed();
            var state = FormAppearanceEntry(c, dictionary, "AS");
            if (state is null || FormAppearanceResolve(c, state).Kind != CopiedPdfKind.Name) throw c.Unsupported();
            state = FormAppearanceResolve(c, state); int matches = 0;
            foreach (var entry in states.Entries)
            {
                c.Node(); if (!Same(entry.Name, state.Bytes)) continue; matches++;
                if (entry.Value.Kind != CopiedPdfKind.Reference || entry.Value.Target is not { Stream: not null } target) throw c.Malformed();
                appearance = target;
            }
            if (matches != 1 || appearance is null) throw c.Unsupported();
        }
        if (part.Batch.AuthoredForm && part.Snapshot.Fields[widget.Field] is PdfCheckBoxFieldInfo or PdfRadioFieldInfo
            && !appearance.FormAppearanceCurrent && appearance.Stream!.Length == 0) throw c.Unsupported();
        var mapping = FormFlattenAppearanceMapping(c, value(appearance), widget.Info.Rectangle);
        var membership = FormAppearanceEntry(c, dictionary, "OC");
        if (membership is not null && FormAppearanceResolve(c, membership).Kind == CopiedPdfKind.Null) membership = null;
        c.Reserve(256); c.Operation.Check(); return new(widget, appearance, membership, mapping);

        bool Same(byte[] a, byte[] b)
        { c.Work(); if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) { c.Work(); if (a[i] != b[i]) return false; } return true; }
    }

    private FormFlattenMapping FormFlattenAppearanceMapping(FormAppearanceCandidate c, CopiedPdfValue appearance, PdfPageBox rectangle)
    {
        var box = FormAppearanceResolve(c, FormAppearanceEntry(c, appearance, "BBox") ?? throw c.Malformed());
        if (box.Kind != CopiedPdfKind.Array || box.Items.Length != 4) throw c.Malformed();
        double x0 = Number(box.Items[0]), y0 = Number(box.Items[1]), x1 = Number(box.Items[2]), y1 = Number(box.Items[3]);
        if (x0 >= x1 || y0 >= y1) throw c.Unsupported();
        PathEditMatrix matrix = PathEditMatrix.Identity;
        if (FormAppearanceEntry(c, appearance, "Matrix") is { } raw)
        {
            raw = FormAppearanceResolve(c, raw); if (raw.Kind != CopiedPdfKind.Array || raw.Items.Length != 6) throw c.Malformed();
            matrix = new(Number(raw.Items[0]), Number(raw.Items[1]), Number(raw.Items[2]), Number(raw.Items[3]), Number(raw.Items[4]), Number(raw.Items[5]));
        }
        double determinant = matrix.A * matrix.D - matrix.B * matrix.C;
        if (!double.IsFinite(determinant) || determinant == 0) throw c.Unsupported();
        var p0 = matrix.Point(x0, y0); var p1 = matrix.Point(x1, y0); var p2 = matrix.Point(x1, y1); var p3 = matrix.Point(x0, y1);
        double left = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)), right = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
        double bottom = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y)), top = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(bottom) || !double.IsFinite(top) || right <= left || top <= bottom) throw c.Unsupported();
        double width = rectangle.Right - rectangle.Left, height = rectangle.Top - rectangle.Bottom;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) throw c.Unsupported();
        double sx = width / (right - left), sy = height / (top - bottom);
        var placement = new PathEditMatrix(sx, 0, 0, sy, rectangle.Left - left * sx, rectangle.Bottom - bottom * sy);
        var effective = matrix.Then(placement);
        if (!Finite(placement) || !Finite(effective) || placement.A == 0 || placement.D == 0
            || effective.A * effective.D - effective.B * effective.C == 0) throw c.Unsupported();
        c.Work(64);
        // Emit Placement only: Do applies the retained AP Matrix itself, once.
        // The AP already owns its MK rotation; page Rotate/CropBox add no second
        // widget transform. Its BBox/Group/masks/OC/resources remain unchanged.
        return new(placement, effective, rectangle.Left, rectangle.Bottom, rectangle.Right, rectangle.Top);

        double Number(CopiedPdfValue raw)
        { c.Node(); raw = FormAppearanceResolve(c, raw); if (raw.Kind != CopiedPdfKind.Number) throw c.Malformed(); double n = raw.Integer is { } integer ? integer : raw.Real; return double.IsFinite(n) ? n : throw c.Malformed(); }
        bool Finite(PathEditMatrix m) => double.IsFinite(m.A) && double.IsFinite(m.B) && double.IsFinite(m.C) && double.IsFinite(m.D) && double.IsFinite(m.E) && double.IsFinite(m.F);
    }
}
