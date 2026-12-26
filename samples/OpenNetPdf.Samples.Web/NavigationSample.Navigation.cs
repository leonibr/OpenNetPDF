namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    private const string SharedName = "章/Résumé/東京";
    private const string InertUri = "https://example.invalid/manual?q=%E6%9D%B1%E4%BA%AC";
    private static object Destinations(PdfDocumentBuilder builder, CancellationToken token)
    {
        PdfNamedDestination[] names =
        [
            new(SharedName, new(0, PdfDestinationKind.Xyz, Left: 24, Top: 340, Zoom: 0)),
            new("Fit", new(1, PdfDestinationKind.Fit)),
            new("FitH", new(2, PdfDestinationKind.FitH, Top: null)),
            new("FitV", new(3, PdfDestinationKind.FitV, Left: 20)),
            new("FitR", new(4, PdfDestinationKind.FitR, Left: 10, Bottom: 20, Right: 290, Top: 380)),
            new("FitB", new(5, PdfDestinationKind.FitB)),
            new("FitBH", new(6, PdfDestinationKind.FitBH, Top: 350)),
            new("FitBV", new(7, PdfDestinationKind.FitBV, Left: null))
        ];
        builder.SetNamedDestinations(names, token);
        builder.SetPageLinks(0, names.Select((name, index) => new PdfLinkAnnotation(
            new PdfPageBox(20, 20 + index * 25, 260, 40 + index * 25),
            new PdfNamedDestinationTarget(name.Name), name.Name)).ToArray(), token);
        return new { names, expectation = "All eight fit kinds survive. Reversal maps original target i to 7-i; XYZ zoom zero and nullable coordinates retain their PDF meanings. Unicode identity is ordinal, without normalization." };
    }
    private static object Labels(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.SetPageLabels([
            new(0, PdfPageLabelStyle.None, "Cover"),
            new(2, PdfPageLabelStyle.Decimal, "Part-", 9),
            new(4, PdfPageLabelStyle.UpperRoman, "", 4),
            new(6, PdfPageLabelStyle.LowerRoman, "", 9),
            new(8, PdfPageLabelStyle.UpperLetters, "", 26),
            new(10, PdfPageLabelStyle.LowerLetters, "", 52)
        ], token);
        return new { expectedOriginalLabels = new[] { "Cover", "Cover", "Part-9", "Part-10", "IV", "V", "ix", "x", "Z", "AA", "zz", "aaa" },
            expectation = "Explicit displayed labels follow their original page identities through reversal. Inserting at index1 gives the new page decimal label2; removing it leaves original explicit labels intact. Alphabetic numbering repeats one letter, rather than spreadsheet base26." };
    }
    private static object Bookmarks(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.SetNamedDestinations([new(SharedName, new(0, PdfDestinationKind.Fit))], token);
        builder.SetBookmarks([
            new("Résumé / 東京", null, [
                new("Shared chapter", new PdfNamedDestinationTarget(SharedName), [], Bold: true,
                    Color: new PdfBookmarkColor(.2, .4, .6)),
                new("Closed grouping", null, [
                    new("Direct target", new PdfPageDestinationTarget(new(7, PdfDestinationKind.Xyz, Top: 320)), [], Italic: true),
                    new("Inert external URI", new PdfUriTarget(InertUri), [])
                ], Expanded: false),
                new("Mail URI is data", new PdfUriTarget("mailto:reader@example.invalid?subject=PDF"), [])
            ], Expanded: true),
            new("", null, [])
        ], token);
        return new { uri = InertUri, expectation = "Grouping nodes, Unicode/empty titles, collapsed descendants, bold/italic and RGB styling survive. Local page targets follow identity on reorder; URI values are displayed as inert JSON strings." };
    }
    private static object Links(PdfDocumentBuilder builder, CancellationToken token)
    {
        builder.SetNamedDestinations([new(SharedName, new(0, PdfDestinationKind.FitR,
            Left: 20, Bottom: 40, Right: 260, Top: 360))], token);
        builder.SetPageLinks(0, [
            new(new PdfPageBox(20, 40, 120, 80), new PdfPageDestinationTarget(new(0, PdfDestinationKind.Xyz, Left: 20, Top: 360, Zoom: null)), "Self target"),
            new(new PdfPageBox(20, 100, 260, 140), new PdfNamedDestinationTarget(SharedName), "Named chapter"),
            new(new PdfPageBox(20, 160, 260, 200), new PdfUriTarget(InertUri), "Inert HTTPS", Print: false)
        ], token);
        var beforeScale = builder.GetNavigation(token);
        builder.ResizePage(0, new PdfPageSize(600, 200), PdfPageResizeMode.ScaleContent, token);
        var afterScale = builder.GetNavigation(token);
        return new { beforeScale = View(beforeScale), afterScale = View(afterScale), uri = InertUri,
            expectedFirstRectangle = new PdfPageBox(40, 20, 240, 40),
            expectedSelfDestination = new PdfDestination(0, PdfDestinationKind.Xyz, Left: 40, Top: 180, Zoom: null),
            expectedNamedRectangle = new PdfDestination(0, PdfDestinationKind.FitR, Left: 40, Bottom: 20, Right: 520, Top: 180),
            expectation = "Scale factors2 and0.5 transform annotation rectangles and local coordinates; null zoom remains null. Reorder later changes only page identities. Authored links use invisible borders and H/N; the source-style preset preserves its native appearance rather than recreating it with SetPageLinks." };
    }
}
