namespace OpenNetPdf;

// Pure syntax for one canonical icon. The owner funds this fixed scratch floor,
// emitted storage/points/operators and its opacity state/clip/resources separately.
// Contents, rich text, author and dates never enter this painting program.
internal static class AnnotationNoteAppearance
{
    internal const long ScratchStorage = 8192;
    // Explicit path endpoints and Bezier control points emitted below. The
    // enclosing Rect/BBox/clip and any implicit closing edge are owner charges.
    internal static int GeometryPoints(PdfNoteIcon icon) => icon switch {
        PdfNoteIcon.Note => 14, PdfNoteIcon.Comment => 23, PdfNoteIcon.Key => 36,
        PdfNoteIcon.Help => 22, PdfNoteIcon.NewParagraph => 20, PdfNoteIcon.Paragraph => 16,
        PdfNoteIcon.Insert => 6, _ => throw new ArgumentOutOfRangeException(nameof(icon))
    };
    internal static void Write(PdfNoteIcon icon, decimal width, decimal height, PdfAnnotationColor color,
        decimal opacity, Action<string> emit, Action<long> work)
    {
        if (!Enum.IsDefined(icon)) throw new ArgumentOutOfRangeException(nameof(icon));
        if (width is <= 0 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is <= 0 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(height));
        if (opacity is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        ArgumentNullException.ThrowIfNull(color); ArgumentNullException.ThrowIfNull(emit); ArgumentNullException.ThrowIfNull(work);
        int components = color.Components.Count;
        if (components is not (0 or 1 or 3 or 4)) throw new ArgumentException("Unsupported annotation color.", nameof(color));
        Output("q\n");
        if (components == 0) { Output("Q\n"); return; }
        Number((double)width / 24); Output(" 0 0 "); Number((double)height / 24); Output(" 0 0 cm\n");
        Output("0 G\n1 w\n1 J\n1 j\n10 M\n[] 0 d\n");
        for (int i = 0; i < components; i++)
        {
            work(1); double component = color.Components[i];
            if (!double.IsFinite(component) || component is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(color));
            if (i != 0) Output(" "); Number(component);
        }
        Output(components switch { 1 => " g\n", 3 => " rg\n", 4 => " k\n", _ => throw new ArgumentException("Unsupported annotation color.", nameof(color)) });
        switch (icon)
        {
            case PdfNoteIcon.Note:
                Output("4 2 m 20 2 l 20 16 l 14 22 l 4 22 l h B\n14 22 m 14 16 l 20 16 l S\n7 12 m 17 12 l 7 9 m 17 9 l 7 6 m 14 6 l S\n"); break;
            case PdfNoteIcon.Comment:
                Output("6 20 m 3 20 2 18 2 16 c 2 9 l 2 7 3 6 6 6 c 7 6 l 5 2 l 12 6 l 18 6 l 21 6 22 8 22 10 c 22 16 l 22 19 20 20 18 20 c h B\n6 15 m 18 15 l 6 11 m 15 11 l S\n"); break;
            case PdfNoteIcon.Key:
                Output("15 21 m 18.314 21 21 18.314 21 15 c 21 11.686 18.314 9 15 9 c 13 9 12 10 11 11 c 4 4 l 2 4 l 2 7 l 5 7 l 5 10 l 8 10 l 10 12 l 9 13 9 14 9 15 c 9 18.314 11.686 21 15 21 c h B\n16 17 m 17.105 17 18 16.105 18 15 c 18 13.895 17.105 13 16 13 c 14.895 13 14 13.895 14 15 c 14 16.105 14.895 17 16 17 c h S\n"); break;
            case PdfNoteIcon.Help:
                Output("12 22 m 17.523 22 22 17.523 22 12 c 22 6.477 17.523 2 12 2 c 6.477 2 2 6.477 2 12 c 2 17.523 6.477 22 12 22 c h B\n2 w\n8 16 m 8 20 16 20 16 16 c 16 13 12 13 12 10 c S\n12 6 m 12 6.2 l S\n"); break;
            case PdfNoteIcon.NewParagraph:
                Output("2 2 20 20 re B\n"); Pilcrow(); Output("2 w\n3 5 m 9 5 l 6 2 m 6 8 l S\n"); break;
            case PdfNoteIcon.Paragraph:
                Output("2 2 20 20 re B\n"); Pilcrow(); break;
            case PdfNoteIcon.Insert:
                Output("3 5 m 12 20 l 21 5 l 17 5 l 12 14 l 7 5 l h B\n"); break;
        }
        Output("Q\n");

        void Pilcrow()
        { Output("15 2 m 15 21 l 10 21 l 3 21 3 11 10 11 c 11 11 l 11 2 l S\n15 21 m 20 21 l 18 21 m 18 2 l S\n"); }
        void Output(string text) { work(text.Length); emit(text); }
        void Number(double number)
        { Span<char> buffer = stackalloc char[350]; int length = NavigationNumberData.Format(number, buffer, work); Output(new string(buffer[..length])); }
    }
}
