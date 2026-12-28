namespace OpenNetPdf;

internal sealed record AnnotationResourceLimits(int MaxAnnotationsPerPage, int MaxAnnotationNodes,
    int MaxAnnotationPoints, long MaxAnnotationTextBytes, long MaxAnnotationAppearanceBytes, int MaxAnnotationDepth)
{
    internal static AnnotationResourceLimits From(PdfBuildOptions o) => new(o.MaxAnnotationsPerPage, o.MaxAnnotationNodes,
        o.MaxAnnotationPoints, o.MaxAnnotationTextBytes, o.MaxAnnotationAppearanceBytes, o.MaxAnnotationDepth);
    internal static AnnotationResourceLimits From(PdfOpenOptions o) => new(o.MaxAnnotationsPerPage, o.MaxAnnotationNodes,
        o.MaxAnnotationPoints, o.MaxAnnotationTextBytes, o.MaxAnnotationAppearanceBytes, o.MaxAnnotationDepth);
    internal AnnotationResourceLimits Intersect(AnnotationResourceLimits? o) => o is null ? this : new(
        Math.Min(MaxAnnotationsPerPage, o.MaxAnnotationsPerPage), Math.Min(MaxAnnotationNodes, o.MaxAnnotationNodes),
        Math.Min(MaxAnnotationPoints, o.MaxAnnotationPoints), Math.Min(MaxAnnotationTextBytes, o.MaxAnnotationTextBytes),
        Math.Min(MaxAnnotationAppearanceBytes, o.MaxAnnotationAppearanceBytes), Math.Min(MaxAnnotationDepth, o.MaxAnnotationDepth));
}
