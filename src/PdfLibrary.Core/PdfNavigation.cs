namespace PdfLibrary;

public sealed record PdfBookmark
{
    public string Title { get; }
    public PdfNavigationTarget? Target { get; }
    public IReadOnlyList<PdfBookmark> Children { get; }
    public bool Expanded { get; }
    public bool Bold { get; }
    public bool Italic { get; }
    public PdfBookmarkColor? Color { get; }

    public PdfBookmark(string Title, PdfNavigationTarget? Target, IReadOnlyList<PdfBookmark> Children,
        bool Expanded = true, bool Bold = false, bool Italic = false, PdfBookmarkColor? Color = null)
        : this(Title, Target, NavigationSnapshots.Copy(Children), Expanded, Bold, Italic, Color, true) { }

    internal PdfBookmark(string title, PdfNavigationTarget? target, PdfBookmark[] children,
        bool expanded, bool bold, bool italic, PdfBookmarkColor? color, bool ownedSnapshot)
    {
        Title = title; Target = target; Children = Array.AsReadOnly(children);
        Expanded = expanded; Bold = bold; Italic = italic; Color = color;
    }
}

public sealed record PdfPageLinks
{
    public int PageIndex { get; }
    public IReadOnlyList<PdfLinkAnnotation> Links { get; }
    public PdfPageLinks(int PageIndex, IReadOnlyList<PdfLinkAnnotation> Links)
        : this(PageIndex, NavigationSnapshots.Copy(Links), true) { }
    internal PdfPageLinks(int pageIndex, PdfLinkAnnotation[] links, bool ownedSnapshot)
    { PageIndex = pageIndex; Links = Array.AsReadOnly(links); }
}

public sealed class PdfNavigation
{
    public IReadOnlyList<PdfPageLabel> PageLabels { get; }
    public IReadOnlyList<PdfPageLabelRange> PageLabelRanges { get; }
    public IReadOnlyList<PdfNamedDestination> NamedDestinations { get; }
    public IReadOnlyList<PdfBookmark> Bookmarks { get; }
    public IReadOnlyList<PdfPageLinks> PageLinks { get; }

    internal PdfNavigation(PdfPageLabel[] labels, PdfPageLabelRange[] ranges, PdfNamedDestination[] destinations,
        PdfBookmark[] bookmarks, PdfPageLinks[] links)
    {
        PageLabels = Array.AsReadOnly(labels); PageLabelRanges = Array.AsReadOnly(ranges);
        NamedDestinations = Array.AsReadOnly(destinations); Bookmarks = Array.AsReadOnly(bookmarks); PageLinks = Array.AsReadOnly(links);
    }
}

public enum PdfNavigationMissingTargetPolicy { Refuse = 0, DropReferences = 1 }

public sealed class PdfNavigationImportOptions
{
    public string DestinationNamePrefix { get; init; } = null!;
    public PdfNavigationMissingTargetPolicy MissingTargets { get; init; } = PdfNavigationMissingTargetPolicy.Refuse;
    public bool IncludeBookmarks { get; init; } = true;
    public bool IncludePageLabels { get; init; } = true;
}

public sealed class PdfNavigationRemovalOptions
{
    public PdfNavigationMissingTargetPolicy MissingTargets { get; init; } = PdfNavigationMissingTargetPolicy.Refuse;
}

internal static class NavigationSnapshots
{
    internal static T[] Copy<T>(IReadOnlyList<T> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var count = input.Count;
        if (count < 0 || count > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(input));
        var result = new T[count];
        for (var i = 0; i < count; i++) result[i] = input[i];
        return result;
    }
}
