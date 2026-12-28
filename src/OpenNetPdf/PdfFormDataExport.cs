namespace OpenNetPdf;

public enum PdfFormDataFormat { Fdf, Xfdf }
public enum PdfFormDataOmissionReason { Password, NoExport, NoValueFieldType }

public sealed class PdfFormDataExportOptions
{
    public bool LeaveOpen { get; init; } = true;
    public IReadOnlyList<string>? FieldNames { get; init; }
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
    public long MaxOutputBytes { get; init; } = 8_388_608;
}

public sealed class PdfFormDataOmission
{
    public string FullName { get; }
    public PdfFormDataOmissionReason Reason { get; }
    internal PdfFormDataOmission(string name, PdfFormDataOmissionReason reason) { FullName = name; Reason = reason; }
}
public sealed class PdfFormDataExportResult
{
    public IReadOnlyList<string> WrittenFieldNames { get; }
    public IReadOnlyList<string> NameOnlyFieldNames { get; }
    public IReadOnlyList<PdfFormDataOmission> OmittedFields { get; }
    public long BytesWritten { get; }
    internal PdfFormDataExportResult(string[] written, string[] nameOnly, PdfFormDataOmission[] omissions, long bytes)
    { WrittenFieldNames = Array.AsReadOnly(written); NameOnlyFieldNames = Array.AsReadOnly(nameOnly); OmittedFields = Array.AsReadOnly(omissions); BytesWritten = bytes; }
}
