namespace OpenNetPdf;

/// <summary>Limits for one atomic page import operation.</summary>
public sealed class PdfImportOptions
{
    internal Action<CopiedPdfOutputIntent[]>? OutputIntentComparison { get; set; }
    internal string FormResourcePrefix { get; set; }="";
    public string FormFieldNamePrefix { get; init; }="";
    internal bool NavigationAware { get; set; }
    public PdfOutputIntentImportMode OutputIntents { get; init; } = PdfOutputIntentImportMode.PreserveCompatible;
    /// <summary>Controls complete-component import or explicit selected-page projection of admitted logical structure.</summary>
    public PdfStructureImportMode Structure { get; init; } = PdfStructureImportMode.RequireClosedComponents;
    public int MaxPagesPerImport { get; init; } = 256;
    public long MaxCopiedBytes { get; init; } = 67_108_864;
    public int MaxClosureObjects { get; init; } = 100_000;
    public int MaxReferenceDepth { get; init; } = 128;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
