namespace OpenNetPdf;

public enum PdfFormDataMissingValueBehavior { Preserve, ClearNamedFields }

public sealed class PdfFormDataImportOptions
{
    public bool LeaveOpen { get; init; } = true;
    public PdfFormDataMissingValueBehavior MissingValueBehavior { get; init; }
    public PdfFormAppearanceOptions? Appearances { get; init; }
    public int MaxFields { get; init; } = 4096;
    public int MaxDepth { get; init; } = 64;
    public int MaxValues { get; init; } = 65_536;
    public long MaxTextBytes { get; init; } = 4_194_304;
    public int MaxNodes { get; init; } = 262_144;
    public int MaxIndirectObjects { get; init; } = 16_384;
    public int MaxTokenBytes { get; init; } = 65_536;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
    public long MaxInputBytes { get; init; } = 8_388_608;
}

public sealed class PdfFormDataImportResult
{
    public IReadOnlyList<string> AppliedFieldNames { get; }
    public IReadOnlyList<string> UnchangedFieldNames { get; }
    public long BytesRead { get; }
    internal PdfFormDataImportResult(string[] applied, string[] unchanged, long bytes)
    { AppliedFieldNames = Array.AsReadOnly(applied); UnchangedFieldNames = Array.AsReadOnly(unchanged); BytesRead = bytes; }
}
