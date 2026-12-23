using System.Text;
using System.Text.RegularExpressions;
using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class MultiplePatternPageStructureRelocationTests
{
    [Fact]
    public void SaveRelocatesSameMcidFromMultiplePagesToIndependentGeneratedFormDomains()
    {
        using var builder = PdfDocumentBuilder.Create();
        var token = TestContext.Current.CancellationToken;
        var pages = new[] { builder.AddPage(new(612, 792)), builder.AddPage(new(612, 792)) };
        var patternBuilder = builder.BeginTilingPattern(new() { Bounds = new(0, 0, 12, 12), XStep = 12, YStep = 12 }, token);
        patternBuilder.SetFillRgb(.1m, .35m, .8m, token);
        patternBuilder.MoveTo(0, 0, token); patternBuilder.LineTo(12, 12, token); patternBuilder.Stroke(token);
        var pattern = patternBuilder.Complete(token);
        foreach (var page in pages)
        {
            page.SetFillPattern(pattern, cancellationToken: token);
            page.MoveTo(20, 20, token); page.LineTo(90, 90, token); page.Stroke(token);
        }
        builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token);
        builder.ResizePage(1, new(620, 800), PdfPageResizeMode.ScaleContent, token);

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        for (var i = 0; i < pages.Length; i++)
        {
            var paragraph = builder.AddStructureElement(new("P"), root, token);
            pages[i].BeginStructure(paragraph, token);
            pages[i].MoveTo(30, 30, token); pages[i].LineTo(110, 30, token); pages[i].Stroke(token);
            pages[i].EndStructure(token);
        }

        var authored = Relationships(builder.GetStructure(token)!);
        Assert.Equal(new[] { (0, 0), (1, 0) }, authored.Select(item => (item.Page, item.Mcid)));
        Assert.All(authored, item => Assert.Equal(PdfStructureStreamScope.Page, item.Scope));
        using (var refusedOutput = new MemoryStream())
        {
            Assert.Throws<PdfException>(() => builder.Save(refusedOutput,
                new PdfSaveOptions { MaxOutputBytes = 1, LeaveOpen = true }, token));
            Assert.InRange(refusedOutput.Length, 0, 1);
        }
        Assert.Equal(authored, Relationships(builder.GetStructure(token)!));
        using var firstOutput = new MemoryStream();
        using var secondOutput = new MemoryStream();
        builder.Save(firstOutput, cancellationToken: token);
        Assert.Equal(authored, Relationships(builder.GetStructure(token)!));
        builder.Save(secondOutput, cancellationToken: token);

        var firstReopened = ReopenedRelationships(firstOutput, token);
        var secondReopened = ReopenedRelationships(secondOutput, token);
        Assert.Equal(new[] { (0, 0), (1, 0) }, firstReopened.Select(item => (item.Page, item.Mcid)));
        Assert.Equal(authored.Select(item => (item.Element, item.Mcid, item.Page)),
            firstReopened.Select(item => (item.Element, item.Mcid, item.Page)));
        Assert.All(firstReopened, item => Assert.Equal(PdfStructureStreamScope.FormXObject, item.Scope));
        Assert.Equal(2, firstReopened.Select(item => item.Stream).Distinct().Count());
        Assert.Equal(firstReopened, secondReopened);
        Assert.Equal(2, Regex.Matches(Encoding.ASCII.GetString(firstOutput.ToArray()), @"/StructParents\s+\d+").Count);
    }

    private static (int Element, int Mcid, int Page, PdfStructureStreamScope Scope, int Stream)[] ReopenedRelationships(
        MemoryStream output, CancellationToken token)
    {
        output.Position = 0;
        using var document = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Null(document.ValidateStructure(token).Issue);
        return Relationships(document.GetStructure(token)!);
    }

    private static (int Element, int Mcid, int Page, PdfStructureStreamScope Scope, int Stream)[] Relationships(PdfStructure structure)
        => structure.RootElements.SelectMany(Marked).Select(item => (item.Element, item.Mcid, item.Page, item.Scope, item.Stream)).ToArray();

    private static IEnumerable<(int Element, int Mcid, int Page, PdfStructureStreamScope Scope, int Stream)> Marked(PdfStructureElementInfo element)
    {
        foreach (var item in element.Children)
        {
            if (item is PdfStructureMarkedContentInfo marked)
                yield return (element.Index, marked.MarkedContentId, marked.PageIndex, marked.Scope, marked.StreamIndex ?? -1);
            if (item is PdfStructureElementInfo child)
                foreach (var nested in Marked(child)) yield return nested;
        }
    }
}
