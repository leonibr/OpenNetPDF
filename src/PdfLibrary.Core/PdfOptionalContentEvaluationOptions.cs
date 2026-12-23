namespace PdfLibrary;

/// <summary>An explicit programmatic group override, addressed in the current graph.</summary>
public sealed record PdfOptionalContentOverride(string GroupId, bool Enabled);

/// <summary>Facts and finite budgets for detached optional-content evaluation.</summary>
/// <remarks>No machine language, user, printer or zoom settings are inferred.</remarks>
public sealed class PdfOptionalContentEvaluationOptions
{
    public string? ConfigurationId { get; init; }
    public PdfOptionalContentEvaluationMode Mode { get; init; } = PdfOptionalContentEvaluationMode.Initial;
    public PdfOptionalContentEvent Event { get; init; } = PdfOptionalContentEvent.View;
    public PdfOptionalContentState? PreviousState { get; init; }
    public IReadOnlyList<PdfOptionalContentOverride> Overrides { get; init; } = Array.Empty<PdfOptionalContentOverride>();
    public double? Magnification { get; init; }
    public string? Language { get; init; }
    public PdfOptionalContentUserType? UserType { get; init; }
    public string? UserName { get; init; }
    public long MaxWork { get; init; } = 1_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
