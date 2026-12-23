namespace PdfLibrary;

/// <summary>A detached graph-version-bound visibility snapshot. Hiding is not redaction.</summary>
public sealed class PdfOptionalContentState
{
    public string ConfigurationId { get; }
    public PdfOptionalContentEvaluationMode Mode { get; }
    public PdfOptionalContentEvent Event { get; }
    public IReadOnlyList<string> Intents { get; }
    public IReadOnlyList<PdfOptionalContentOverride> GroupStates { get; }
    public IReadOnlyList<PdfOptionalContentOverride> ManualOverrides { get; }
    public IReadOnlyList<PdfOptionalContentOverride> Recommendations { get; }
    internal object IdentityToken { get; }
    internal long MaxWork { get; }
    internal long MaxAccountedStorageBytes { get; }
    internal TimeSpan Deadline { get; }

    // All arrays are private, already-paid candidates. They are never published elsewhere.
    internal PdfOptionalContentState(object identityToken, string configurationId,
        PdfOptionalContentEvaluationMode mode, PdfOptionalContentEvent @event,
        string[] intents, PdfOptionalContentOverride[] groupStates,
        PdfOptionalContentOverride[] manualOverrides, PdfOptionalContentOverride[] recommendations,
        long maxWork, long maxAccountedStorageBytes, TimeSpan deadline)
    {
        IdentityToken = identityToken; ConfigurationId = configurationId; Mode = mode; Event = @event;
        Intents = Array.AsReadOnly(intents); GroupStates = Array.AsReadOnly(groupStates);
        ManualOverrides = Array.AsReadOnly(manualOverrides); Recommendations = Array.AsReadOnly(recommendations);
        MaxWork = maxWork; MaxAccountedStorageBytes = maxAccountedStorageBytes; Deadline = deadline;
    }
}
