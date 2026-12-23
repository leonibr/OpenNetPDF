namespace PdfLibrary;

// The owner supplies the original-coordinate BBox, polygon clip, /ANgs with
// normal blending/opacity, resources and budgets for emitted bytes/operators.
internal static class AnnotationInkAppearance
{
    internal const long ScratchStorage = 8192;
    internal static long GeometryPoints(AnnotationInkGeometryPlan plan) => plan.PointCount;

    internal static void Write(AnnotationInkGeometryPlan plan, PdfAnnotationColor color,
        decimal opacity, Action<string> emit, Action<long> work)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(color);
        ArgumentNullException.ThrowIfNull(emit); ArgumentNullException.ThrowIfNull(work);
        if (opacity is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        int count = color.Components.Count;
        if (count is not (0 or 1 or 3 or 4)) throw new ArgumentException("Unsupported annotation color.", nameof(color));
        Output("q\n");
        // Annotation BS.W=0 means no border, not a graphics-state hairline.
        if (count == 0 || plan.Border.Width == 0) { Output("Q\n"); return; }
        for (int i = 0; i < count; i++)
        {
            work(1); double component = color.Components[i];
            if (!double.IsFinite(component) || component is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(color));
            if (i != 0) Output(" "); Number(component);
        }
        Output(count switch { 1 => " G\n", 3 => " RG\n", 4 => " K\n", _ => throw new InvalidOperationException() });
        Number((double)plan.Border.Width); Output(" w\n1 J\n1 j\n10 M\n[");
        if (plan.Border.Style == PdfAnnotationBorderStyle.Dashed && plan.Border.DashPattern is { } dash)
        {
            for (int i = 0; i < dash.Count; i++)
            { work(1); if (i != 0) Output(" "); Number((double)dash[i]); }
        }
        Output("] 0 d\n");
        foreach (var stroke in plan.Strokes)
        {
            for (int i = 0; i < stroke.Count; i++)
            {
                work(1); var point = stroke[i];
                Number(point.X); Output(" "); Number(point.Y); Output(i == 0 ? " m\n" : " l\n");
            }
            Output("S\n");
        }
        Output("Q\n");
        void Output(string text) { work(text.Length); emit(text); }
        void Number(double value)
        { Span<char> buffer = stackalloc char[350]; int length = NavigationNumberData.Format(value, buffer, work); Output(new string(buffer[..length])); }
    }
}
