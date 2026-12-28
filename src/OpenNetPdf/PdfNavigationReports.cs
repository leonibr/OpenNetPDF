namespace OpenNetPdf;

public sealed record PdfNavigationPageMapping(int SourcePageIndex, int Occurrence, int DestinationPageIndex);
public sealed record PdfNavigationNameMapping(string SourceName, string DestinationName);
public sealed record PdfNavigationChange(string Path, string Reason, int? SourcePageIndex);

public sealed class PdfNavigationImportReport
{
    public IReadOnlyList<PdfNavigationPageMapping> PageMappings { get; }
    public IReadOnlyList<PdfNavigationNameMapping> NameMappings { get; }
    public IReadOnlyList<PdfNavigationChange> Changes { get; }
    internal PdfNavigationImportReport(PdfNavigationPageMapping[] pages, PdfNavigationNameMapping[] names, PdfNavigationChange[] changes)
    { PageMappings = Array.AsReadOnly(pages); NameMappings = Array.AsReadOnly(names); Changes = Array.AsReadOnly(changes); }
}

public sealed class PdfNavigationEditReport
{
    public IReadOnlyList<PdfNavigationChange> Changes { get; }
    internal PdfNavigationEditReport(PdfNavigationChange[] changes) { Changes = Array.AsReadOnly(changes); }
}
