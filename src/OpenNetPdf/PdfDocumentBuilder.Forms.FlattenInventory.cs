namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int ReadFormFlattenContentInventory(ContentInventoryContext context, TextStamp stamp, int ordinal)
    {
        var paint = stamp.FlattenPaint!;
        context.Storage(2048 + ImportArrayStorage(paint.Content.Length, 1));
        var bytes = new byte[paint.Content.Length];
        for (int i = 0; i < bytes.Length; i++) { context.Work(); bytes[i] = checked((byte)paint.Content[i]); }
        CopiedPdfValue Name(string value)
        {
            context.Storage(128 + ImportArrayStorage(value.Length, 1)); var data = new byte[value.Length];
            for (int i = 0; i < data.Length; i++) { context.Work(); data[i] = checked((byte)value[i]); }
            return new(CopiedPdfKind.Name, bytes: data);
        }
        var key = Name(paint.XObjectKey);
        var xobjects = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: [new(key.Bytes, paint.AppearanceReference)]);
        var resources = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: [new(Name("XObject").Bytes, xobjects)]);
        var program = new CopiedPdfObject(-1, CopiedPdfStreamKind.Content) { Stream = bytes, Value = new(CopiedPdfKind.Dictionary) };
        var root = new CopiedPdfValue(CopiedPdfKind.Reference, target: program);
        var previous = context.CurrentFlattenedStamp; context.CurrentFlattenedStamp = stamp;
        try { return ReadCopiedContentInventory(context, root, resources, ordinal); }
        finally { context.CurrentFlattenedStamp = previous; program.Stream = null; program.Value = null!; }
    }

    private bool TryReadFormOwnedInventoryText(ContentInventoryContext context, NativeInventoryFrame frame,
        CopiedPdfValue raw, string op, long offset, out string text)
    {
        text = "";
        if (frame.Font?.Target is not { FormFont: { } font } proxy) return false;
        // Basic Full fonts use the admitted original ASCII code profile. No
        // provisional Save-local CID assignment is interpreted as Unicode.
        if (!proxy.FormFontShaped)
        {
            var metrics = font.Metrics ?? throw context.Unsupported(); int width = metrics.IsCff ? 1 : 2;
            CopiedPdfValue[] pieces = raw.Kind == CopiedPdfKind.Array && op == "TJ" ? raw.Items : [raw]; int count = 0;
            foreach (var piece in pieces)
            {
                context.Work(); if (piece.Kind == CopiedPdfKind.Number && op == "TJ") continue;
                if (piece.Kind != CopiedPdfKind.String || piece.Bytes.Length % width != 0) throw context.Malformed();
                count = checked(count + piece.Bytes.Length / width);
            }
            RequireCapacity(options.MaxTextCodeUnitsPerRun, count, "MaxTextCodeUnitsPerRun", context.Operation.Name);
            context.Storage(128 + ImportArrayStorage(count, sizeof(char))); var characters = new char[count]; int at = 0;
            foreach (var piece in pieces)
            {
                if (piece.Kind != CopiedPdfKind.String) continue;
                for (int i = 0; i < piece.Bytes.Length; i += width)
                {
                    context.Work(); int code = width == 1 ? piece.Bytes[i] : piece.Bytes[i] * 256 + piece.Bytes[i + 1];
                    if (code is < 32 or > 126 || metrics.Glyphs[code - 32] == 0) throw context.Unsupported();
                    characters[at++] = (char)code;
                }
            }
            context.Storage(64 + 2L * count); context.Work(count); text = new(characters); return true;
        }
        if (op != "Tj" || raw.Kind != CopiedPdfKind.String || raw.Bytes.Length != 2
            || frame.Form?.FormParagraphRecipe is not FormParagraphAppearance recipe) throw context.Unsupported();
        int selected = -1;
        for (int i = 0; i < recipe.CodeOffsets.Length; i++)
        { context.Work(); if (recipe.CodeOffsets[i] + 6L == offset) { if (selected >= 0) throw context.Malformed(); selected = i; } }
        if (selected < 0 || selected >= recipe.Paint.Glyphs.Length) throw context.Unsupported();
        var glyph = recipe.Paint.Glyphs[selected];
        if (!ReferenceEquals(glyph.Use.Font, font)) throw context.Malformed();
        InventoryClusterRange(context, recipe.Paint.LogicalText, glyph.Utf16Start, glyph.Utf16Length);
        if (glyph.Utf16Length == 0) throw context.Unsupported();
        for (int i = 0; i < recipe.Paint.Glyphs.Length; i++)
        {
            context.Work(); if (i == selected) continue; var other = recipe.Paint.Glyphs[i];
            if (Math.Max(glyph.Utf16Start, other.Utf16Start) < Math.Min(glyph.Utf16Start + glyph.Utf16Length, other.Utf16Start + other.Utf16Length))
                throw context.Unsupported(); // Same truthful cluster profile as ordinary shaped inventory.
        }
        context.Storage(64 + 2L * glyph.Utf16Length); context.Work(glyph.Utf16Length);
        text = recipe.Paint.LogicalText.Substring(glyph.Utf16Start, glyph.Utf16Length); return true;
    }
}
