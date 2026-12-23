namespace PdfLibrary;

// The annotation owner supplies the bounded Form and clipping; targets, hit
// regions and viewer highlight metadata are independent of this border painter.
internal static class AnnotationLinkAppearance
{
    internal const long ScratchStorage = AnnotationShapeAppearance.ScratchStorage;

    internal static long GeometryPoints(AnnotationLinkGeometryPlan plan) => plan.Border.Style switch
    {
        PdfAnnotationBorderStyle.Underline => 2,
        PdfAnnotationBorderStyle.Beveled or PdfAnnotationBorderStyle.Inset => plan.Border.Width == 0 ? 0 : 20,
        _ => AnnotationShapeAppearance.GeometryPoints(plan.Shape)
    };

    internal static void Write(AnnotationLinkGeometryPlan plan, PdfAnnotationColor color,
        Action<string> emit, Action<long> work)
    {
        if (color.Components.Count is not(0 or 1 or 3 or 4)) throw Bad();
        foreach (double value in color.Components)
        {
            work(1); if (!double.IsFinite(value) || value is < 0 or > 1) throw Bad();
        }
        if (plan.Border.Style is PdfAnnotationBorderStyle.Solid or PdfAnnotationBorderStyle.Dashed)
        {
            AnnotationShapeAppearance.Write(plan.Shape, color, null, 1, emit, work);
            return;
        }
        Output("q\n");
        if (plan.Border.Width == 0 || color.Components.Count == 0) { Output("Q\n"); return; }
        if (plan.Border.Style == PdfAnnotationBorderStyle.Underline)
        {
            Color(true, null); Number((double)plan.Border.Width);
            Output(" w\n0 J\n0 j\n10 M\n[] 0 d\n");
            Point(plan.Shape.Points[0]); Output(" m\n");
            Point(plan.Shape.Points[1]); Output(" l\nS\n");
        }
        else if (plan.Border.Style is PdfAnnotationBorderStyle.Beveled or PdfAnnotationBorderStyle.Inset)
        {
            // Corner ordering is bottom-left, bottom-right, top-right, top-left.
            // Each face uses the same shared corner values, leaving no gap.
            for (int face = 0; face < 4; face++)
            {
                work(1); int next = (face + 1) % 4;
                bool light = face >= 2;
                if (plan.Border.Style == PdfAnnotationBorderStyle.Inset) light = !light;
                Color(false, light);
                Point(plan.Outer[face]); Output(" m\n");
                Point(plan.Outer[next]); Output(" l\n");
                Point(plan.Inner[next]); Output(" l\n");
                Point(plan.Inner[face]); Output(" l\nh f\n");
            }
        }
        else throw Bad();
        Output("Q\n");

        void Color(bool stroke, bool? light)
        {
            int count = color.Components.Count;
            for (int i = 0; i < count; i++)
            {
                work(1); if (i != 0) Output(" ");
                double value = color.Components[i];
                if (light is { } highlight)
                {
                    double target = count == 4 ? (!highlight && i == 3 ? 1 : 0) : highlight ? 1 : 0;
                    value = value * .5 + target * .5;
                }
                Number(value);
            }
            Output((count, stroke) switch
            {
                (1, false) => " g\n", (1, true) => " G\n",
                (3, false) => " rg\n", (3, true) => " RG\n",
                (4, false) => " k\n", (4, true) => " K\n", _ => throw Bad()
            });
        }
        void Point(PdfAnnotationPoint point) { Number(point.X); Output(" "); Number(point.Y); }
        void Number(double value)
        {
            Span<char> buffer = stackalloc char[350];
            int length = NavigationNumberData.Format(value, buffer, work);
            Output(new string(buffer[..length]));
        }
        void Output(string value) { work(value.Length); emit(value); }
    }

    private static ArgumentException Bad() => new("A valid annotation color and link border are required.", "annotation");
}
