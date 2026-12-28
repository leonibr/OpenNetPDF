using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormAppearanceMapping(PathEditMatrix Inverse, double Left, double Bottom, double Right, double Top);

    private FormAppearanceMapping FormNativeAppearanceMapping(FormAppearanceCandidate c, CopiedPdfValue dictionary,
        decimal width, decimal height)
    {
        var rawBox = FormAppearanceEntry(c, dictionary, "BBox") ?? throw c.Malformed();
        var box = FormAppearanceResolve(c, rawBox);
        if (box.Kind != CopiedPdfKind.Array || box.Items.Length != 4) throw c.Malformed();
        double x0 = Number(box.Items[0]), y0 = Number(box.Items[1]), x1 = Number(box.Items[2]), y1 = Number(box.Items[3]);
        if (x0 >= x1 || y0 >= y1) throw c.Unsupported();
        PathEditMatrix matrix = PathEditMatrix.Identity;
        if (FormAppearanceEntry(c, dictionary, "Matrix") is { } rawMatrix)
        {
            var m = FormAppearanceResolve(c, rawMatrix);
            if (m.Kind != CopiedPdfKind.Array || m.Items.Length != 6) throw c.Malformed();
            matrix = new(Number(m.Items[0]), Number(m.Items[1]), Number(m.Items[2]), Number(m.Items[3]), Number(m.Items[4]), Number(m.Items[5]));
        }
        var p0 = matrix.Point(x0, y0); var p1 = matrix.Point(x1, y0);
        var p2 = matrix.Point(x1, y1); var p3 = matrix.Point(x0, y1);
        double left = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
        double right = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
        double bottom = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
        double top = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(bottom) || !double.IsFinite(top)
            || right <= left || top <= bottom) throw c.Unsupported();
        double sx = (double)width / (right - left), sy = (double)height / (top - bottom);
        var combined = matrix.Then(new(sx, 0, 0, sy, -left * sx, -bottom * sy));
        double det = combined.A * combined.D - combined.B * combined.C;
        if (!double.IsFinite(det) || det == 0) throw c.Unsupported();
        var inverse = new PathEditMatrix(Safe(combined.D / det), Safe(-combined.B / det), Safe(-combined.C / det),
            Safe(combined.A / det), Safe((combined.C * combined.F - combined.D * combined.E) / det),
            Safe((combined.B * combined.E - combined.A * combined.F) / det));
        if (inverse.A * inverse.D - inverse.B * inverse.C == 0) throw c.Unsupported();
        return new(inverse, x0, y0, x1, y1);

        double Number(CopiedPdfValue value)
        {
            c.Node(); value = FormAppearanceResolve(c, value);
            if (value.Kind != CopiedPdfKind.Number) throw c.Malformed();
            double result = value.Integer is { } integer ? integer : value.Real;
            return double.IsFinite(result) ? result : throw c.Malformed();
        }
        double Safe(double value)
        {
            c.Work(); if (!double.IsFinite(value) || Math.Abs(value) > 1_000_000) throw c.Unsupported();
            // Geometry checks below use these actual emitted coefficients.
            return (double)SerializedMetric((decimal)value);
        }
    }

    private string FormAppearanceInverseOperator(FormAppearanceCandidate c, FormAppearanceMapping mapping)
    {
        c.Reserve(1024); var m = mapping.Inverse;
        return F(m.A) + " " + F(m.B) + " " + F(m.C) + " " + F(m.D) + " " + F(m.E) + " " + F(m.F) + " cm\n";
        string F(double value) { c.Work(64); return ((decimal)value).ToString("0.######", CultureInfo.InvariantCulture); }
    }

    private void RequireFormGlyphInkFit(FormAppearanceCandidate c, PdfFont font, ushort[] codes, decimal size,
        decimal x, decimal y, int rotation, decimal width, decimal height, FormAppearanceMapping? native, CancellationToken token)
    {
        if (codes.Length == 0) return;
        var metrics = font.Metrics!;
        var cff = metrics.IsCff ? FormCffInkBounds(c, font, token) : null;
        decimal pen = x;
        foreach (ushort code in codes)
        {
            var bounds = cff is not null ? cff[code - 32] : FormTextGlyphInk.Read(font.ProgramBytes, 0, metrics.Glyphs[code - 32], c.ReferenceDepthLimit,
                c.Work, c.Reserve, c.Release, c.Unsupported, name => ContentLimit(name, c.Operation.Name));
            if (!bounds.Empty)
            {
                var box = bounds.Box; decimal scale = size / 1000m;
                Point(pen + box.Left * scale, y + box.Bottom * scale); Point(pen + box.Right * scale, y + box.Bottom * scale);
                Point(pen + box.Right * scale, y + box.Top * scale); Point(pen + box.Left * scale, y + box.Top * scale);
            }
            pen += SerializedMetric(metrics.Widths[code - 32]) * size / 1000m;
        }
        void Point(decimal px, decimal py)
        {
            c.Work(8);
            decimal logicalWidth = rotation is 90 or 270 ? height : width, logicalHeight = rotation is 90 or 270 ? width : height;
            if (px < 3 || py < 3 || px > logicalWidth - 3 || py > logicalHeight - 3) throw c.Unsupported();
            (double rx, double ry) = rotation switch
            {
                90 => ((double)(width - py), (double)px), 180 => ((double)(width - px), (double)(height - py)),
                270 => ((double)py, (double)(height - px)), _ => ((double)px, (double)py)
            };
            if (native is { } frame)
            {
                var p = frame.Inverse.Point(rx, ry);
                if (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || p.X < frame.Left || p.X > frame.Right || p.Y < frame.Bottom || p.Y > frame.Top)
                    throw c.Unsupported();
            }
        }
    }
    private FormTextGlyphBounds[] FormCffInkBounds(FormAppearanceCandidate c, PdfFont font, CancellationToken token)
    {
        foreach (var cached in c.CffInk) { c.Work(); if (ReferenceEquals(cached.Font, font)) return cached.Bounds; }
        c.Reserve(256); FormTextGlyphBounds[] bounds;
        try
        {
            bounds = ReadFormCffGlyphInk(font, font.Metrics!.Glyphs, new CffType2Budget {
                Charge = c.Work, Reserve = c.Reserve, Release = c.Release, Boundary = c.Operation.Check,
                Operation = c.Operation.Name, MaxStepsPerGlyph = font.Options.MaxCffStepsPerGlyph, CancellationToken = token
            });
        }
        finally { c.Release(256); }
        long resultStorage = checked(96L + 72L * bounds.Length);
        if (c.CffInk.Count == c.CffInk.Capacity)
        {
            int capacity = checked(Math.Max(4, c.CffInk.Capacity * 2));
            long previous = c.CffInk.Capacity == 0 ? 0 : ImportArrayStorage(c.CffInk.Capacity, 24);
            long next = ImportArrayStorage(capacity, 24); c.Reserve(next); c.Work(capacity); c.CffInk.Capacity = capacity;
            c.Release(previous); c.CffInkStorage = checked(c.CffInkStorage + next - previous);
        }
        c.CffInk.Add((font, bounds)); c.CffInkStorage = checked(c.CffInkStorage + resultStorage); return bounds;
    }
}
