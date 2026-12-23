namespace PdfLibrary;

internal sealed record OptionalContentResourceLimits
{
    internal int MaxOptionalContentGroups { get; init; }
    internal int MaxOptionalContentMemberships { get; init; }
    internal int MaxOptionalContentConfigurations { get; init; }
    internal int MaxOptionalContentNodes { get; init; }
    internal int MaxOptionalContentDepth { get; init; }
    internal long MaxOptionalContentTextBytes { get; init; }

    internal static OptionalContentResourceLimits From(PdfBuildOptions options) => new()
    {
        MaxOptionalContentGroups = options.MaxOptionalContentGroups,
        MaxOptionalContentMemberships = options.MaxOptionalContentMemberships,
        MaxOptionalContentConfigurations = options.MaxOptionalContentConfigurations,
        MaxOptionalContentNodes = options.MaxOptionalContentNodes,
        MaxOptionalContentDepth = options.MaxOptionalContentDepth,
        MaxOptionalContentTextBytes = options.MaxOptionalContentTextBytes
    };

    internal static OptionalContentResourceLimits From(PdfOpenOptions options,
        OptionalContentResourceLimits? ceiling = null) => new()
    {
        MaxOptionalContentGroups = Math.Min(options.MaxOptionalContentGroups,
            ceiling?.MaxOptionalContentGroups ?? int.MaxValue),
        MaxOptionalContentMemberships = Math.Min(options.MaxOptionalContentMemberships,
            ceiling?.MaxOptionalContentMemberships ?? int.MaxValue),
        MaxOptionalContentConfigurations = Math.Min(options.MaxOptionalContentConfigurations,
            ceiling?.MaxOptionalContentConfigurations ?? int.MaxValue),
        MaxOptionalContentNodes = Math.Min(options.MaxOptionalContentNodes,
            ceiling?.MaxOptionalContentNodes ?? int.MaxValue),
        MaxOptionalContentDepth = Math.Min(options.MaxOptionalContentDepth,
            ceiling?.MaxOptionalContentDepth ?? int.MaxValue),
        MaxOptionalContentTextBytes = Math.Min(options.MaxOptionalContentTextBytes,
            ceiling?.MaxOptionalContentTextBytes ?? long.MaxValue)
    };
}
