namespace OpenNetPdf;

internal readonly record struct ColorResourceLimits
{
    internal int MaxColorSpaces { get; init; }
    internal int MaxColorComponents { get; init; }
    internal int MaxColorSpaceDepth { get; init; }
    internal long MaxColorDataBytes { get; init; }
    internal int MaxIccProfiles { get; init; }
    internal long MaxIccProfileBytes { get; init; }
    internal int MaxIccTags { get; init; }
    internal int MaxIccCurveSamples { get; init; }
    internal int MaxIccTableEntries { get; init; }
    internal int MaxColorantNameBytes { get; init; }
    internal int MaxColorantDefinitions { get; init; }
    internal int MaxOutputIntents { get; init; }
    internal long MaxOutputIntentTextBytes { get; init; }
    internal static ColorResourceLimits From(PdfBuildOptions options) => new()
    {
        MaxColorSpaces = options.MaxColorSpaces,
        MaxColorComponents = options.MaxColorComponents,
        MaxColorSpaceDepth = options.MaxColorSpaceDepth,
        MaxColorDataBytes = options.MaxColorDataBytes,
        MaxIccProfiles = options.MaxIccProfiles,
        MaxIccProfileBytes = options.MaxIccProfileBytes,
        MaxIccTags = options.MaxIccTags,
        MaxIccCurveSamples = options.MaxIccCurveSamples,
        MaxIccTableEntries = options.MaxIccTableEntries,
        MaxColorantNameBytes = options.MaxColorantNameBytes,
        MaxColorantDefinitions = options.MaxColorantDefinitions,
        MaxOutputIntents = options.MaxOutputIntents,
        MaxOutputIntentTextBytes = options.MaxOutputIntentTextBytes,
    };
    internal static ColorResourceLimits From(PdfOpenOptions options, ColorResourceLimits? ceiling = null) => new()
    {
        MaxColorSpaces = ceiling.HasValue ? Math.Min(options.MaxColorSpaces, ceiling.Value.MaxColorSpaces) : options.MaxColorSpaces,
        MaxColorComponents = ceiling.HasValue ? Math.Min(options.MaxColorComponents, ceiling.Value.MaxColorComponents) : options.MaxColorComponents,
        MaxColorSpaceDepth = ceiling.HasValue ? Math.Min(options.MaxColorSpaceDepth, ceiling.Value.MaxColorSpaceDepth) : options.MaxColorSpaceDepth,
        MaxColorDataBytes = ceiling.HasValue ? Math.Min(options.MaxColorDataBytes, ceiling.Value.MaxColorDataBytes) : options.MaxColorDataBytes,
        MaxIccProfiles = ceiling.HasValue ? Math.Min(options.MaxIccProfiles, ceiling.Value.MaxIccProfiles) : options.MaxIccProfiles,
        MaxIccProfileBytes = ceiling.HasValue ? Math.Min(options.MaxIccProfileBytes, ceiling.Value.MaxIccProfileBytes) : options.MaxIccProfileBytes,
        MaxIccTags = ceiling.HasValue ? Math.Min(options.MaxIccTags, ceiling.Value.MaxIccTags) : options.MaxIccTags,
        MaxIccCurveSamples = ceiling.HasValue ? Math.Min(options.MaxIccCurveSamples, ceiling.Value.MaxIccCurveSamples) : options.MaxIccCurveSamples,
        MaxIccTableEntries = ceiling.HasValue ? Math.Min(options.MaxIccTableEntries, ceiling.Value.MaxIccTableEntries) : options.MaxIccTableEntries,
        MaxColorantNameBytes = ceiling.HasValue ? Math.Min(options.MaxColorantNameBytes, ceiling.Value.MaxColorantNameBytes) : options.MaxColorantNameBytes,
        MaxColorantDefinitions = ceiling.HasValue ? Math.Min(options.MaxColorantDefinitions, ceiling.Value.MaxColorantDefinitions) : options.MaxColorantDefinitions,
        MaxOutputIntents = ceiling.HasValue ? Math.Min(options.MaxOutputIntents, ceiling.Value.MaxOutputIntents) : options.MaxOutputIntents,
        MaxOutputIntentTextBytes = ceiling.HasValue ? Math.Min(options.MaxOutputIntentTextBytes, ceiling.Value.MaxOutputIntentTextBytes) : options.MaxOutputIntentTextBytes,
    };
}
