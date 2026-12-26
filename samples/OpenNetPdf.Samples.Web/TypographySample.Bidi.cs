namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    private static Recipe Mixed(string preset)
    {
        if (preset == "controls-only")
        {
            const string controlsOnly = "\u202b\u202c\u2067\u2069";
            return new(controlsOnly, [new(0, controlsOnly.Length, "latin", PdfParagraphTextProfile.Latin)],
                PdfParagraphBaseDirection.FirstStrong, [controlsOnly.Length]);
        }
        if (preset == "unsupported")
            return new("\u03a9", [new(0, 1, "latin", PdfParagraphTextProfile.Latin)],
                PdfParagraphBaseDirection.LeftToRight, [1]);
        if (preset == "glyph-quota")
            return new("office 123", [new(0, 10, "latin", PdfParagraphTextProfile.Latin)],
                PdfParagraphBaseDirection.LeftToRight, [10]);
        if (preset == "mixed-controls")
        {
            const string controls = "LTR \u202e(123)\u202c \u2067\u2066[45]\u2069\u2069 end.";
            return new(controls, [new(0, controls.Length, "latin", PdfParagraphTextProfile.Latin)],
                PdfParagraphBaseDirection.FirstStrong, [controls.Length]);
        }
        // The segment boundaries preserve complete Arabic joining contexts. Isolates
        // remain in the original logical text; they are never manually reversed.
        string[] pieces = ["Invoice (123): \u2067", "\u0633\u0644\u0627\u0645 \u0661\u0662\u0663 [\u0664\u0665]",
            "\u2069 total.\r\nNext (456): \u2067", "\u0628\u0633\u0645", "\u2069 end."];
        var text = string.Concat(pieces);
        var spans = new Segment[pieces.Length];
        var offset = 0;
        for (var i = 0; i < pieces.Length; i++)
        {
            var arabic = i is 1 or 3;
            spans[i] = new(offset, pieces[i].Length, arabic ? "arabic" : "latin",
                arabic ? PdfParagraphTextProfile.Arabic : PdfParagraphTextProfile.Latin);
            offset += pieces[i].Length;
        }
        return new(text, spans, preset == "mixed-rtl" ? PdfParagraphBaseDirection.RightToLeft :
            PdfParagraphBaseDirection.FirstStrong, [text.IndexOf('\n') + 1, text.Length]);
    }
}
