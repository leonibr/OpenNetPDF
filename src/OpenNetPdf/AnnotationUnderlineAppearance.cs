namespace OpenNetPdf;

// The owner supplies /ANgs opacity, clip/BBox/resources and funds emitted bytes,
// operators/points plus this fixed formatting floor. This is not a standalone AP.
internal static class AnnotationUnderlineAppearance
{
    internal const long ScratchStorage = 8192;
    internal static long GeometryPoints(AnnotationUnderlineGeometryPlan plan) => checked(2L * plan.Segments.Count);
    internal static void Write(AnnotationUnderlineGeometryPlan plan, PdfAnnotationColor color,
        decimal opacity, Action<string> emit, Action<long> work)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(color);
        ArgumentNullException.ThrowIfNull(emit); ArgumentNullException.ThrowIfNull(work);
        if (opacity is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        int count = color.Components.Count;
        if (count is not (0 or 1 or 3 or 4)) throw new ArgumentException("Unsupported annotation color.", nameof(color));
        Output("q\n");
        if (count == 0) { Output("Q\n"); return; }
        for (int i = 0; i < count; i++)
        {
            work(1); double component = color.Components[i];
            if (!double.IsFinite(component) || component is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(color));
            if (i != 0) Output(" "); Number(component);
        }
        Output(count switch { 1 => " G\n", 3 => " RG\n", 4 => " K\n", _ => throw new InvalidOperationException() });
        Number(plan.StrokeWidth); Output(" w\n0 J\n0 j\n10 M\n[] 0 d\n");
        foreach (var line in plan.Segments)
        {
            work(1); Number(line.X1); Output(" "); Number(line.Y1); Output(" m\n");
            Number(line.X2); Output(" "); Number(line.Y2); Output(" l\nS\n");
        }
        Output("Q\n");
        void Output(string text) { work(text.Length); emit(text); }
        void Number(double value)
        { Span<char> buffer = stackalloc char[350]; int length = NavigationNumberData.Format(value, buffer, work); Output(new string(buffer[..length])); }
    }
}
