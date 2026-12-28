namespace OpenNetPdf;

public enum PdfOutputIntentSubtype { PdfX = 0, PdfA1 = 1, PdfE1 = 2 }
public enum PdfOutputIntentImportMode { PreserveCompatible = 0, Ignore = 1 }

public sealed class PdfOutputIntentOptions
{
    public PdfOutputIntentSubtype Subtype { get; init; } = PdfOutputIntentSubtype.PdfX;
    public string OutputConditionIdentifier { get; init; } = "Custom";
    public string? OutputCondition { get; init; }
    public string? RegistryName { get; init; }
    public string Info { get; init; } = null!;
    public PdfIccProfile Profile { get; init; } = null!;
}
