namespace OpenNetPdf;

internal sealed record FormResourceLimits(int MaxFormFields, int MaxFormWidgets, int MaxFormDepth,
    int MaxFormOptions, long MaxFormTextBytes, long MaxFormAppearanceBytes, int MaxFormNodes)
{
    internal static FormResourceLimits From(PdfOpenOptions o) => new(o.MaxFormFields,o.MaxFormWidgets,o.MaxFormDepth,
        o.MaxFormOptions,o.MaxFormTextBytes,o.MaxFormAppearanceBytes,o.MaxFormNodes);
    internal static FormResourceLimits From(PdfBuildOptions o) => new(o.MaxFormFields,o.MaxFormWidgets,o.MaxFormDepth,
        o.MaxFormOptions,o.MaxFormTextBytes,o.MaxFormAppearanceBytes,o.MaxFormNodes);
    internal FormResourceLimits Min(FormResourceLimits? other) => other is null?this:new(
        Math.Min(MaxFormFields,other.MaxFormFields),Math.Min(MaxFormWidgets,other.MaxFormWidgets),Math.Min(MaxFormDepth,other.MaxFormDepth),
        Math.Min(MaxFormOptions,other.MaxFormOptions),Math.Min(MaxFormTextBytes,other.MaxFormTextBytes),Math.Min(MaxFormAppearanceBytes,other.MaxFormAppearanceBytes),Math.Min(MaxFormNodes,other.MaxFormNodes));
}
