using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private FormPlainTextAppearancePlan PlanFormTypographyAppearance(FormAppearanceCandidate c, FormTypographyContext context,
        FormTypographyPlan plan, Page page, PdfFormWidgetInfo widget, PdfFormQuadding quadding, string text,
        PdfFormFieldFlags flags, int? maximumLength, CopiedPdfObject? native, bool replace, CancellationToken token)
    {
        decimal width = FormAppearanceDimension(widget.Rectangle.Right - widget.Rectangle.Left, c);
        decimal height = FormAppearanceDimension(widget.Rectangle.Top - widget.Rectangle.Bottom, c);
        decimal logicalWidth = widget.Rotation is 90 or 270 ? height : width, logicalHeight = widget.Rotation is 90 or 270 ? width : height;
        decimal innerWidth = logicalWidth - 6, innerHeight = logicalHeight - 6;
        if (innerWidth <= 0 || innerHeight <= 0 || widget.Rotation is not (0 or 90 or 180 or 270)) throw c.Unsupported();
        FormAppearanceMapping? mapping = native is not null && !replace ? FormNativeAppearanceMapping(c, native.Value, width, height) : null;
        var planes = mapping is { } frame ? FormNativeClipPlanes(c, frame, widget.Rotation, width, height) : null;
        bool Fits(FormTextInkBox box)
        {
            if (planes is null) return true;
            foreach (var plane in planes)
            { c.Work(16); if (plane.A * box.Left + plane.B * box.Bottom > plane.C || plane.A * box.Right + plane.B * box.Bottom > plane.C
                || plane.A * box.Right + plane.B * box.Top > plane.C || plane.A * box.Left + plane.B * box.Top > plane.C) return false; }
            return true;
        }
        var settings = context.Settings with { Direction = (ParagraphBidiDirection)plan.Appearance.BaseDirection };
        using var layout = FormTextLayout.Plan(text, plan.Descriptors, plan.Spans, settings, innerWidth, innerHeight,
            SerializedMetric(plan.Text.FontSize), quadding, (flags & PdfFormFieldFlags.Multiline) != 0,
            (flags & PdfFormFieldFlags.Comb) != 0, maximumLength, context.Budget, c.Unsupported,
            planes is null ? null : Fits, planes, plan.Appearance.FontSpans is not null);
        CopiedPdfValue? oldResources = native is not null && !replace ? FormAppearanceEntry(c, native.Value, "Resources") : null;
        var keys = c.Array<string>(plan.Fonts.Length, IntPtr.Size); CopiedPdfValue? resources = oldResources;
        for (int i = 0; i < keys.Length; i++)
        { c.Work(); keys[i] = FormAppearanceFontKey(c, resources, plan.References[i]); resources = MergeFormAppearanceFont(c, resources, keys[i], plan.References[i]); }
        var glyphs = c.Array<ParagraphGlyphPaint>(layout.Shaped.Glyphs.Length, 80); int glyphAt = 0;
        foreach (int visual in layout.Shaped.VisualRunIndices)
        {
            c.Work(); var run = layout.Shaped.Runs[visual];
            for (int g = run.FirstGlyph; g < run.FirstGlyph + run.GlyphCount; g++)
            {
                c.Work(8); var glyph = layout.Shaped.Glyphs[g]; var position = layout.Glyphs[g];
                glyphs[glyphAt++] = new(plan.Uses[glyph.FontIndex], keys[glyph.FontIndex], glyph.GlyphId,
                    glyph.Utf16Start, glyph.Utf16Length, SerializedMetric(position.X), SerializedMetric(position.Baseline));
            }
        }
        if (glyphAt != glyphs.Length) throw new InvalidOperationException("The visual glyph plan differs.");
        c.Reserve(512); var paint = new ParagraphPaint(text, glyphs, plan.Uses, SerializedMetric(layout.FontSize), 512L + ImportArrayStorage(glyphs.Length, 80));
        string? inverseOperator = mapping is { } mappedFrame ? FormAppearanceInverseOperator(c, mappedFrame) : null;
        byte[] variable = FormAppearanceProgram(c, Variable, false); int variableStart = 0; byte[] program;
        var offsets = c.Array<int>(glyphs.Length, sizeof(int)); int found = 0;
        try
        {
            for (int at = 0; at <= variable.Length - 9; at++)
            {
                c.Work(); if (variable[at] != '<') continue; c.Work(9);
                if (!variable.AsSpan(at, 9).SequenceEqual("<0001> Tj"u8)) continue;
                if (found == offsets.Length) throw new InvalidOperationException("Appearance glyph offsets differ."); offsets[found++] = at + 1;
            }
            if (found != offsets.Length) throw new InvalidOperationException("Appearance glyph offsets differ.");
            if (native is not null && !replace) program = RewriteFormNativeTextAppearance(c, page, native, variable, token, start => variableStart = start);
            else
            {
                byte[] header = FormAppearanceProgram(c, Header, false);
                try { variableStart = header.Length; program = FormAppearanceProgram(c, Canonical); }
                finally { c.Release(ImportArrayStorage(header.Length, 1)); }
            }
        }
        finally { c.Release(ImportArrayStorage(variable.Length, 1)); }
        for (int i = 0; i < offsets.Length; i++) { c.Work(); offsets[i] = checked(offsets[i] + variableStart); }
        var dictionary = FormPlainAppearanceDictionary(c, native is not null && !replace ? native.Value : null, resources ?? c.Dictionary([]), width, height, program.Length);
        c.Reserve(384); var recipe = new FormParagraphAppearance(paint, offsets);
        var obj = new CopiedPdfObject(-1, CopiedPdfStreamKind.Appearance) { Value = dictionary, Stream = program,
            FormParagraphRecipe = recipe, FormAppearanceCanonical = native is null || replace || native.FormAppearanceCanonical,
            FormAppearanceStorage = 256L + ImportArrayStorage(program.Length, 1) };
        c.Operation.Check(); return new(obj, plan.Uses[0], text.Length);

        IEnumerable<string> Variable()
        {
            yield return "/Tx BMC\nq\n";
            if (inverseOperator is not null) yield return inverseOperator;
            if (widget.Rotation == 90) yield return "0 1 -1 0 " + N(width) + " 0 cm\n";
            else if (widget.Rotation == 180) yield return "-1 0 0 -1 " + N(width) + " " + N(height) + " cm\n";
            else if (widget.Rotation == 270) yield return "0 -1 1 0 0 " + N(height) + " cm\n";
            yield return "1 0 0 1 3 3 cm\n0 0 " + N(innerWidth) + " " + N(innerHeight) + " re W n\n";
            yield return N(plan.Text.Red) + " " + N(plan.Text.Green) + " " + N(plan.Text.Blue) + " rg\n";
            foreach (string fragment in ParagraphCommandFragments(paint, c.Work, true)) yield return fragment;
            yield return "Q\nEMC\n";
        }
        IEnumerable<string> Header()
        {
            yield return "q\n1 1 1 rg\n0 0 " + N(width) + " " + N(height) + " re f\n";
            yield return "0 0 0 RG\n1 w\n0.5 0.5 " + N(width - 1) + " " + N(height - 1) + " re S\n";
        }
        IEnumerable<string> Canonical() { foreach (string part in Header()) yield return part; foreach (string part in Variable()) yield return part; yield return "Q\n"; }
        string N(decimal value) { c.Work(64); return SerializedMetric(value).ToString("0.######", CultureInfo.InvariantCulture); }
    }

    private FormTextClipPlane[] FormNativeClipPlanes(FormAppearanceCandidate c, FormAppearanceMapping frame, int rotation, decimal width, decimal height)
    {
        var m = frame.Inverse;
        decimal a = (decimal)m.A, b = (decimal)m.B, cc = (decimal)m.C, d = (decimal)m.D, tx = (decimal)m.E, ty = (decimal)m.F;
        (decimal A, decimal B, decimal C, decimal D, decimal E, decimal F) r = rotation switch {
            90 => (0, 1, -1, 0, width, 0), 180 => (-1, 0, 0, -1, width, height),
            270 => (0, -1, 1, 0, 0, height), _ => (1, 0, 0, 1, 0, 0) };
        decimal x = r.A * 3 + r.C * 3 + r.E, y = r.B * 3 + r.D * 3 + r.F;
        decimal e = a * x + cc * y + tx, f = b * x + d * y + ty;
        decimal aa = a * r.A + cc * r.B, bb = b * r.A + d * r.B, ccc = a * r.C + cc * r.D, dd = b * r.C + d * r.D;
        var result = c.Array<FormTextClipPlane>(4, 48);
        result[0] = new(-aa, -ccc, e - (decimal)frame.Left); result[1] = new(aa, ccc, (decimal)frame.Right - e);
        result[2] = new(-bb, -dd, f - (decimal)frame.Bottom); result[3] = new(bb, dd, (decimal)frame.Top - f); return result;
    }
}
