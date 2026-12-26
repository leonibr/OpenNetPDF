namespace OpenNetPdf;

public enum PdfDestinationKind
{
    Xyz = 0, Fit = 1, FitH = 2, FitV = 3, FitR = 4, FitB = 5, FitBH = 6, FitBV = 7
}

/// <summary>A destination in unrotated page default user space.</summary>
/// <remarks>Page ownership, kind-specific fields, finite coordinates and zoom
/// are validated by the consuming navigation operation. Null/zero XYZ zoom
/// retains the PDF existing-magnification meaning.</remarks>
public sealed record PdfDestination(int PageIndex, PdfDestinationKind Kind,
    double? Left = null, double? Bottom = null, double? Right = null,
    double? Top = null, double? Zoom = null);

/// <summary>A named local destination; identity uses ordinal Unicode text.</summary>
public sealed record PdfNamedDestination(string Name, PdfDestination Destination);

/// <summary>RGB bookmark styling, independent of page painting resources.</summary>
public sealed record PdfBookmarkColor(double Red, double Green, double Blue);

/// <summary>A navigation target validated by its consuming operation.</summary>
public abstract record PdfNavigationTarget;

public sealed record PdfPageDestinationTarget(PdfDestination Destination) : PdfNavigationTarget;
public sealed record PdfNamedDestinationTarget(string Name) : PdfNavigationTarget;

/// <summary>An inert URI value; creating or reading it performs no navigation.</summary>
public sealed record PdfUriTarget(string Uri) : PdfNavigationTarget;

/// <summary>A link rectangle and optional navigation target in unrotated page default user space.</summary>
/// <remarks>Initial authored links use an invisible border and no highlighting.
/// A null target represents an inert source Link annotation with neither /A nor
/// /Dest; authored Link definitions still require a valid target. Constructing a
/// value does not validate or attach it to a document.</remarks>
public sealed record PdfLinkAnnotation(PdfPageBox Rectangle, PdfNavigationTarget? Target,
    string? Contents = null, bool Print = true)
{
    public string? OptionalContentMembershipId { get; init; }
}

public enum PdfPageLabelStyle
{
    None = 0, Decimal = 1, UpperRoman = 2, LowerRoman = 3, UpperLetters = 4, LowerLetters = 5
}

public sealed record PdfPageLabelRange(int StartPageIndex, PdfPageLabelStyle Style,
    string Prefix = "", long StartNumber = 1);

/// <summary>A detached displayed label for one current page index.</summary>
public sealed record PdfPageLabel(int PageIndex, string Text);
