namespace OpenNetPdf;

// Owner supplies Normal blend, /ANgs opacity, original-coordinate BBox/clip and
// resources, plus emitted bytes/operators and this fixed formatting scratch.
internal static class AnnotationSquigglyAppearance
{
    internal const long ScratchStorage = 8192;
    // Already charged by CaptureAuthoring before expansion allocations.
    internal static long GeometryPoints(AnnotationSquigglyGeometryPlan plan) => plan.EmittedPoints;
    internal static void Write(AnnotationSquigglyGeometryPlan plan, PdfAnnotationColor color,
        decimal opacity, Action<string> emit, Action<long> work)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(color);
        ArgumentNullException.ThrowIfNull(emit); ArgumentNullException.ThrowIfNull(work);
        if (opacity is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        int count = color.Components.Count;
        if (count is not (0 or 1 or 3 or 4)) throw new ArgumentException("Unsupported annotation color.", nameof(color));
        Output("q\n"); if (count == 0) { Output("Q\n"); return; }
        for (int i = 0; i < count; i++)
        {
            work(1); double component = color.Components[i];
            if (!double.IsFinite(component) || component is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(color));
            if (i != 0) Output(" "); Number(component);
        }
        Output(count switch { 1 => " G\n", 3 => " RG\n", 4 => " K\n", _ => throw new InvalidOperationException() });
        Number(plan.StrokeWidth); Output(" w\n0 J\n2 j\n10 M\n[] 0 d\n");
        foreach (var path in plan.Paths)
        {
            for (int i = 0; i < path.Points.Count; i++)
            { work(1); var point = path.Points[i]; Number(point.X); Output(" "); Number(point.Y); Output(i == 0 ? " m\n" : " l\n"); }
            Output("S\n");
        }
        Output("Q\n");
        void Output(string text) { work(text.Length); emit(text); }
        void Number(double value)
        { Span<char> buffer = stackalloc char[350]; int length = NavigationNumberData.Format(value, buffer, work); Output(new string(buffer[..length])); }
    }
}
