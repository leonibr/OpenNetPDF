namespace OpenNetPdf;

/// <summary>Explicit attachment namespace and opt-in whole-collection import.</summary>
public sealed class PdfAttachmentImportOptions
{
    public required string NamePrefix { get; init; }
    public bool IncludePortfolio { get; init; } = false;
}

public sealed record PdfAttachmentNameRemap(string SourceName, string DestinationName);

/// <summary>Detached mappings for the entries actually imported by one transaction.</summary>
public sealed class PdfAttachmentImportReport
{
    public IReadOnlyList<PdfAttachmentNameRemap> Names { get; }
    public bool PortfolioImported { get; }

    internal PdfAttachmentImportReport(PdfAttachmentNameRemap[] names, bool portfolioImported)
    { Names = Array.AsReadOnly(names); PortfolioImported = portfolioImported; }
}
