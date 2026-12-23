using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Choice/rich renderers supply actual painting in the common positive inner
    // frame. This owns native dictionary preservation, Tx replacement and the
    // immutable CID replay template; font encoding stays in the existing writer.
    private FormPlainTextAppearancePlan MaterializeFormGlyphAppearance(FormAppearanceCandidate c, Page page,
        PdfFormWidgetInfo widget, ParagraphPaint paint, CopiedPdfValue resources, CopiedPdfObject? native, bool replace,
        CancellationToken token, Action<Action<string>> inner, bool shapedRecipe = true)
    {
        decimal width = FormAppearanceDimension(widget.Rectangle.Right - widget.Rectangle.Left, c);
        decimal height = FormAppearanceDimension(widget.Rectangle.Top - widget.Rectangle.Bottom, c);
        decimal innerWidth = (widget.Rotation is 90 or 270 ? height : width) - 6;
        decimal innerHeight = (widget.Rotation is 90 or 270 ? width : height) - 6;
        if (innerWidth <= 0 || innerHeight <= 0 || widget.Rotation is not (0 or 90 or 180 or 270)) throw c.Unsupported();
        var mapping = native is not null && !replace ? FormNativeAppearanceMapping(c, native.Value, width, height) : (FormAppearanceMapping?)null;
        string? inverse = mapping is { } m ? FormAppearanceInverseOperator(c, m) : null;
        byte[] variable = Program(Variable, false); int variableStart = 0; byte[] bytes;
        var offsets = c.Array<int>(shapedRecipe ? paint.Glyphs.Length : 0, sizeof(int)); int found = 0;
        try
        {
            for (int at = 0; shapedRecipe && at <= variable.Length - 9; at++)
            {
                c.Work(); if (variable[at] != '<' || !variable.AsSpan(at, 9).SequenceEqual("<0001> Tj"u8)) continue;
                if (found == offsets.Length) throw new InvalidOperationException("Appearance glyph count differs."); offsets[found++] = at + 1;
            }
            if (found != offsets.Length) throw new InvalidOperationException("Appearance glyph count differs.");
            if (native is not null && !replace) bytes = RewriteFormNativeTextAppearance(c, page, native, variable, token, at => variableStart = at);
            else
            {
                byte[] header = Program(Header, false);
                try { variableStart = header.Length; bytes = Program(emit => { Header(emit); Variable(emit); emit("Q\n"); }, true); }
                finally { c.Release(ImportArrayStorage(header.Length, 1)); }
            }
        }
        finally { c.Release(ImportArrayStorage(variable.Length, 1)); }
        for (int i = 0; i < offsets.Length; i++) { c.Work(); offsets[i] = checked(offsets[i] + variableStart); }
        var dictionary = FormPlainAppearanceDictionary(c, native is not null && !replace ? native.Value : null, resources, width, height, bytes.Length);
        c.Reserve(640); return new(new(-1, CopiedPdfStreamKind.Appearance) { Value = dictionary, Stream = bytes,
            FormParagraphRecipe = shapedRecipe ? new FormParagraphAppearance(paint, offsets) : null, FormAppearanceCanonical = native is null || replace || native.FormAppearanceCanonical,
            FormAppearanceStorage = 256L + ImportArrayStorage(bytes.Length, 1) }, paint.Uses[0], paint.LogicalText.Length);

        void Variable(Action<string> emit)
        {
            emit("/Tx BMC\nq\n"); if (inverse is not null) emit(inverse);
            if (widget.Rotation == 90) emit("0 1 -1 0 " + N(width) + " 0 cm\n");
            else if (widget.Rotation == 180) emit("-1 0 0 -1 " + N(width) + " " + N(height) + " cm\n");
            else if (widget.Rotation == 270) emit("0 -1 1 0 0 " + N(height) + " cm\n");
            emit("1 0 0 1 3 3 cm\n0 0 " + N(innerWidth) + " " + N(innerHeight) + " re W n\n"); inner(emit); emit("Q\nEMC\n");
        }
        void Header(Action<string> emit)
        { emit("q\n1 1 1 rg\n0 0 " + N(width) + " " + N(height) + " re f\n0 0 0 RG\n1 w\n0.5 0.5 " + N(width - 1) + " " + N(height - 1) + " re S\n"); }
        byte[] Program(Action<Action<string>> write, bool account)
        {
            c.Reserve(8192);
            try
            {
                long length = 0; write(fragment => { c.Work(fragment.Length); length = checked(length + fragment.Length); });
                RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", c.Operation.Name);
                if (account) c.Appearance(length); if (length > Array.MaxLength) throw ContentLimit("MaxFormAppearanceBytes", c.Operation.Name);
                var result = c.Array<byte>((int)length, 1); int at = 0;
                write(fragment => { foreach (char ch in fragment) { c.Work(); if (ch > 127 || at >= result.Length) throw new InvalidOperationException("Appearance count differs."); result[at++] = (byte)ch; } });
                if (at != result.Length) throw new InvalidOperationException("Appearance count differs."); return result;
            }
            finally { c.Release(8192); }
        }
        string N(decimal value) { c.Work(64); return SerializedMetric(value).ToString("0.######", CultureInfo.InvariantCulture); }
    }

    private (string[] Keys, CopiedPdfValue Resources) FormTypographyResources(FormAppearanceCandidate c, FormTypographyPlan plan, CopiedPdfObject? native, bool replace)
    {
        CopiedPdfValue? resources = native is not null && !replace ? FormAppearanceEntry(c, native.Value, "Resources") : null;
        var keys = c.Array<string>(plan.Fonts.Length, IntPtr.Size);
        for (int i = 0; i < keys.Length; i++)
        { c.Work(); keys[i] = FormAppearanceFontKey(c, resources, plan.References[i]); resources = MergeFormAppearanceFont(c, resources, keys[i], plan.References[i]); }
        return (keys, resources ?? c.Dictionary([]));
    }

    private Func<FormTextInkBox, bool>? FormWidgetNativeFit(FormAppearanceCandidate c, PdfFormWidgetInfo widget, CopiedPdfObject? native, bool replace)
    {
        if (native is null || replace) return null;
        decimal width = FormAppearanceDimension(widget.Rectangle.Right - widget.Rectangle.Left, c), height = FormAppearanceDimension(widget.Rectangle.Top - widget.Rectangle.Bottom, c);
        var planes = FormNativeClipPlanes(c, FormNativeAppearanceMapping(c, native.Value, width, height), widget.Rotation, width, height);
        return box => { foreach (var p in planes) { c.Work(16); if (Math.Max(p.A * box.Left, p.A * box.Right) + Math.Max(p.B * box.Bottom, p.B * box.Top) > p.C) return false; } return true; };
    }
}
