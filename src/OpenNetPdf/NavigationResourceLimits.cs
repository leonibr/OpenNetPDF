namespace OpenNetPdf;

internal sealed record NavigationResourceLimits
{
    internal long MaxXmpBytes { get; init; }
    internal long MaxXmpCharacters { get; init; }
    internal int MaxXmpDepth { get; init; }
    internal int MaxXmpNodes { get; init; }
    internal int MaxXmpAttributes { get; init; }
    internal int MaxNavigationNodes { get; init; }
    internal int MaxNavigationDepth { get; init; }
    internal long MaxNavigationTextBytes { get; init; }
    internal int MaxLinksPerPage { get; init; }
    internal AnnotationResourceLimits Annotations { get; init; } = null!;

    internal static NavigationResourceLimits From(PdfBuildOptions options) => new()
    {
        MaxXmpBytes = options.MaxXmpBytes, MaxXmpCharacters = options.MaxXmpCharacters,
        MaxXmpDepth = options.MaxXmpDepth, MaxXmpNodes = options.MaxXmpNodes, MaxXmpAttributes = options.MaxXmpAttributes,
        MaxNavigationNodes = options.MaxNavigationNodes, MaxNavigationDepth = options.MaxNavigationDepth,
        MaxNavigationTextBytes = options.MaxNavigationTextBytes, MaxLinksPerPage = options.MaxLinksPerPage,
        Annotations = AnnotationResourceLimits.From(options)
    };

    internal static NavigationResourceLimits From(PdfOpenOptions options, NavigationResourceLimits? ceiling = null) => new()
    {
        MaxXmpBytes = Math.Min(options.MaxXmpBytes, ceiling?.MaxXmpBytes ?? long.MaxValue),
        MaxXmpCharacters = Math.Min(options.MaxXmpCharacters, ceiling?.MaxXmpCharacters ?? long.MaxValue),
        MaxXmpDepth = Math.Min(options.MaxXmpDepth, ceiling?.MaxXmpDepth ?? int.MaxValue),
        MaxXmpNodes = Math.Min(options.MaxXmpNodes, ceiling?.MaxXmpNodes ?? int.MaxValue),
        MaxXmpAttributes = Math.Min(options.MaxXmpAttributes, ceiling?.MaxXmpAttributes ?? int.MaxValue),
        MaxNavigationNodes = Math.Min(options.MaxNavigationNodes, ceiling?.MaxNavigationNodes ?? int.MaxValue),
        MaxNavigationDepth = Math.Min(options.MaxNavigationDepth, ceiling?.MaxNavigationDepth ?? int.MaxValue),
        MaxNavigationTextBytes = Math.Min(options.MaxNavigationTextBytes, ceiling?.MaxNavigationTextBytes ?? long.MaxValue),
        MaxLinksPerPage = Math.Min(options.MaxLinksPerPage, ceiling?.MaxLinksPerPage ?? int.MaxValue),
        Annotations = AnnotationResourceLimits.From(options).Intersect(ceiling?.Annotations)
    };
}
