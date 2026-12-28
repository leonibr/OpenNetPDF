using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TextSearchTests
{
    [Theory]
    [InlineData(63, true)]
    [InlineData(62, false)]
    public void ObservedPerCallWorkBoundaryIsTypedAndResetsForEachDetachedSearch(long limit, bool admitted)
    {
        var text = Extract("simple-overlapping-search.pdf");
        var options = new PdfTextSearchOptions { MaxWork=limit, MaxQueryCodeUnits=3, MaxMatches=2, MaxAccountedStorageBytes=744 };
        if (admitted)
        {
            Assert.Equal(2, text.FindText("ABA",options,TestContext.Current.CancellationToken).Count);
            Assert.Equal(2, text.FindText("ABA",options,TestContext.Current.CancellationToken).Count);
        }
        else
        {
            var error = Assert.Throws<PdfException>(()=>text.FindText("ABA",options,TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded",error.Code); Assert.Equal("PDF-080",error.FeatureId);
            Assert.Equal("FindText",error.Operation); Assert.Equal("MaxWork",error.LimitName);
            Assert.Equal(2,text.FindText("ABA",cancellationToken:TestContext.Current.CancellationToken).Count);
        }
    }

    [Theory]
    [InlineData("fi", 1, 2, new[] {1})]
    [InlineData("😀", 3, 2, new[] {2})]
    [InlineData("i😀", 2, 3, new[] {1,2})]
    [InlineData("éA", 5, 2, new[] {3,4})]
    [InlineData("BA", 7, 2, new[] {4})]
    public void SearchAssociatesUtf16SubspansWithWholeSourceGlyphs(string query, int start, int length, int[] indices)
    {
        var text = Extract("simple-truetype-unicode-spans.pdf");
        var match = Assert.Single(text.FindText(query, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal((start,length), (match.Utf16Start, match.Utf16Length));
        Assert.Equal(indices, match.GlyphIndices);
        Assert.Equal(indices.Length, match.MetricQuads.Count);
    }

    [Theory]
    [InlineData("aba")]
    [InlineData("XYZ")]
    [InlineData("A B")]
    public void SearchIsLiteralOrdinalWithoutTokenizationOrInferredSeparators(string query)
        => Assert.Empty(Extract("simple-overlapping-search.pdf").FindText(query, cancellationToken: TestContext.Current.CancellationToken));

    [Fact]
    public void SearchDoesNotNormalizeUnicodeAndEmptyDestinationDoesNotContribute()
    {
        Assert.Empty(Extract("simple-truetype-unicode-spans.pdf").FindText("e\u0301", cancellationToken: TestContext.Current.CancellationToken));
        var text = Extract("simple-empty-destination.pdf");
        Assert.Equal(2, text.Glyphs.Count);
        var match = Assert.Single(text.FindText("A", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(new[] {0}, match.GlyphIndices);
        Assert.Single(match.MetricQuads);
    }

    [Fact]
    public void SearchLimitsAreTypedAndFailedCallsDoNotPublishOrPoisonLaterSearch()
    {
        var text = Extract("simple-overlapping-search.pdf");
        Check(new() { MaxQueryCodeUnits=2 }, "MaxQueryCodeUnits");
        Check(new() { MaxMatches=1 }, "MaxMatches");
        Check(new() { MaxWork=1 }, "MaxWork");
        Check(new() { MaxAccountedStorageBytes=743 }, "MaxAccountedStorageBytes");
        var matches = text.FindText("ABA", new() { MaxQueryCodeUnits=3, MaxMatches=2, MaxAccountedStorageBytes=744 }, TestContext.Current.CancellationToken);
        Assert.Equal(2, matches.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<PdfTextMatch>)matches)[0] = matches[1]);
        void Check(PdfTextSearchOptions options, string name)
        {
            var error = Assert.Throws<PdfException>(() => text.FindText("ABA", options, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("FindText", error.Operation); Assert.Equal(name, error.LimitName);
        }
    }

    [Fact]
    public void SearchPrecancellationPreservesTheExactTokenAndDeadlineIsIndependent()
    {
        var text = Extract("simple-overlapping-search.pdf");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => text.FindText("ABA", cancellationToken:cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        var deadline = Assert.Throws<PdfException>(() => text.FindText(new string('A',65536),
            new() { Deadline=TimeSpan.FromTicks(1) }, TestContext.Current.CancellationToken));
        Assert.Equal("PDF-080", deadline.FeatureId); Assert.Equal("FindText", deadline.Operation); Assert.Equal("Deadline", deadline.LimitName);
        Assert.Equal(2, text.FindText("ABA", cancellationToken:TestContext.Current.CancellationToken).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void EmptyAndIllFormedQueriesUseConventionalArgumentErrors(int kind)
    {
        var query = kind == 0 ? "" : new string((char)(kind == 1 ? 0xD800 : 0xDC00),1);
        Assert.Throws<ArgumentException>(() => Extract("simple-overlapping-search.pdf").FindText(query, cancellationToken:TestContext.Current.CancellationToken));
    }

    private static PdfPageText Extract(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12",fixture));
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        return document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken);
    }

    [Fact]
    public void DetachedOrdinalSearchFindsOverlapsAcrossShowingSourcesWithExactGlyphAssociations()
    {
        PdfPageText text;
        using (var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-overlapping-search.pdf")))
        using (var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABABA", text.Text);
        var matches = text.FindText("ABA", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, matches.Count);
        Assert.Equal((0,3), (matches[0].Utf16Start, matches[0].Utf16Length));
        Assert.Equal((2,3), (matches[1].Utf16Start, matches[1].Utf16Length));
        Assert.Equal(new[] {0,1,2}, matches[0].GlyphIndices);
        Assert.Equal(new[] {2,3,4}, matches[1].GlyphIndices);
        Assert.Equal(52.98, matches[1].MetricQuads[0].BottomLeft.X, 8);
        Assert.Equal(72.64, matches[1].MetricQuads[2].TopRight.X, 8);
        Assert.Equal(4, text.Glyphs[2].SourceObject);
        Assert.Equal(11, text.Glyphs[3].SourceObject);
    }
}
