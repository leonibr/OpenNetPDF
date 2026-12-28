namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int ReadAuthoredTextInventory(ContentInventoryContext context, TextRun run, object program, int ordinal)
    {
        if (run.Shaped is not { } paint)
        {
            context.CurrentText = run;
            ordinal = AdvanceAuthoredInventory(context, ordinal, "q BT /F 1 Tf 1 0 0 1 0 0 Tm");
            int show = ordinal;
            ordinal = AdvanceAuthoredInventory(context, ordinal, run.EditShow ?? "<> Tj");
            context.Add(PdfContentElementKind.Text, run.EditShow is null ? "Tj" : "TJ", show, program, run.Use,
                text: run.EditedText ?? AuthoredBasicInventoryText(context, run.Codes));
            context.CurrentText = null;
            return AdvanceAuthoredInventory(context, ordinal, "ET Q");
        }
        bool previousActualText = context.AuthoredActualText;
        context.AuthoredActualText = true;
        long storage = checked(2 * ImportArrayStorage(paint.LogicalText.Length + 1, sizeof(int)));
        int[]? difference = null, overlaps = null;
        context.Storage(storage);
        try
        {
            context.Work(checked(2L * (paint.LogicalText.Length + 1)));
            difference = new int[paint.LogicalText.Length + 1]; overlaps = new int[paint.LogicalText.Length + 1];
            foreach (var glyph in paint.Glyphs)
            {
                context.Work();
                InventoryClusterRange(context, paint.LogicalText, glyph.Utf16Start, glyph.Utf16Length);
                difference[glyph.Utf16Start]++; difference[glyph.Utf16Start + glyph.Utf16Length]--;
            }
            FillInventoryOverlaps(context, difference, overlaps);
            ordinal = AdvanceAuthoredInventory(context, ordinal,
                "/Span << /ActualText <> >> BDC q BT /F 1 Tf 0 Tr 0 Tc 0 Tw 100 Tz 0 Ts");
            foreach (var glyph in paint.Glyphs)
            {
                context.Work();
                ordinal = AdvanceAuthoredInventory(context, ordinal, "1 0 0 1 0 0 Tm");
                int show = ordinal;
                ordinal = AdvanceAuthoredInventory(context, ordinal, "<> Tj");
                context.Add(PdfContentElementKind.Text, "Tj", show, program, run.Use,
                    text: InventoryMappedCluster(context, paint.LogicalText, overlaps, glyph.Utf16Start, glyph.Utf16Length));
            }
            return AdvanceAuthoredInventory(context, ordinal, "ET Q EMC");
        }
        finally { difference = overlaps = null; context.Storage(-storage); context.AuthoredActualText = previousActualText; }
    }

    private int ReadAuthoredParagraphInventory(ContentInventoryContext context, ParagraphPaint paint, object program, int ordinal)
    {
        bool previousActualText = context.AuthoredActualText;
        context.AuthoredActualText = true;
        ordinal = AdvanceAuthoredInventory(context, ordinal, "/Span << /ActualText <> >> BDC");
        if (paint.Glyphs.Length == 0)
        { context.AuthoredActualText = previousActualText; return AdvanceAuthoredInventory(context, ordinal, "EMC"); }
        long storage = checked(2 * ImportArrayStorage(paint.LogicalText.Length + 1, sizeof(int)));
        int[]? difference = null, overlaps = null;
        context.Storage(storage);
        try
        {
            context.Work(checked(2L * (paint.LogicalText.Length + 1)));
            difference = new int[paint.LogicalText.Length + 1]; overlaps = new int[paint.LogicalText.Length + 1];
            foreach (var glyph in paint.Glyphs)
            {
                context.Work(); InventoryClusterRange(context, paint.LogicalText, glyph.Utf16Start, glyph.Utf16Length);
                difference[glyph.Utf16Start]++; difference[glyph.Utf16Start + glyph.Utf16Length]--;
            }
            FillInventoryOverlaps(context, difference, overlaps);
            ordinal = AdvanceAuthoredInventory(context, ordinal, "q BT 0 Tr 0 Tc 0 Tw 100 Tz 0 Ts");
            foreach (var glyph in paint.Glyphs)
            {
                context.Work(); ordinal = AdvanceAuthoredInventory(context, ordinal, "/F 1 Tf 1 0 0 1 0 0 Tm");
                int show = ordinal; ordinal = AdvanceAuthoredInventory(context, ordinal, "<> Tj");
                context.Add(PdfContentElementKind.Text, "Tj", show, program, glyph.Use,
                    text: InventoryMappedCluster(context, paint.LogicalText, overlaps, glyph.Utf16Start, glyph.Utf16Length));
            }
            return AdvanceAuthoredInventory(context, ordinal, "ET Q EMC");
        }
        finally { difference = overlaps = null; context.Storage(-storage); context.AuthoredActualText = previousActualText; }
    }

    private static void InventoryClusterRange(ContentInventoryContext context, string text, int start, int length)
    {
        if (start < 0 || length < 0 || start > text.Length || length > text.Length - start) throw context.Malformed();
    }

    private static void FillInventoryOverlaps(ContentInventoryContext context, int[] difference, int[] overlaps)
    {
        int active = 0;
        for (int i = 0; i < difference.Length - 1; i++)
        { context.Work(); active += difference[i]; overlaps[i + 1] = overlaps[i] + (active > 1 ? 1 : 0); }
    }

    private static string InventoryMappedCluster(ContentInventoryContext context, string text, int[] overlaps, int start, int length)
    {
        // Exactly the truthful-sequence rule used by ShapedEncodingPreparation:
        // an overlapping or empty cluster has no ToUnicode mapping for this CID.
        if (length == 0 || overlaps[start + length] != overlaps[start]) throw context.Unsupported();
        context.Storage(ImportArrayStorage(length + 1, sizeof(char))); context.Work(length);
        return new string(text.AsSpan(start, length));
    }

    private static string AuthoredBasicInventoryText(ContentInventoryContext context, ushort[] codes)
    {
        long scratch = ImportArrayStorage(codes.Length, sizeof(char));
        char[]? characters = null;
        context.Storage(scratch);
        try
        {
            context.Work(codes.Length); characters = new char[codes.Length];
            for (int i = 0; i < codes.Length; i++)
            {
                context.Work(); if (codes[i] is < 32 or > 126) throw context.Unsupported();
                characters[i] = (char)codes[i];
            }
            context.Storage(ImportArrayStorage(codes.Length + 1, sizeof(char))); context.Work(codes.Length);
            return new string(characters);
        }
        finally { characters = null; context.Storage(-scratch); }
    }
}
