using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureListNumberingAuthoringTests
{
    [Theory]
    [InlineData(PdfStructureAttributeListNumbering.None)]
    [InlineData(PdfStructureAttributeListNumbering.Disc)]
    [InlineData(PdfStructureAttributeListNumbering.Circle)]
    [InlineData(PdfStructureAttributeListNumbering.Square)]
    [InlineData(PdfStructureAttributeListNumbering.Decimal)]
    [InlineData(PdfStructureAttributeListNumbering.UpperRoman)]
    [InlineData(PdfStructureAttributeListNumbering.LowerRoman)]
    [InlineData(PdfStructureAttributeListNumbering.UpperAlpha)]
    [InlineData(PdfStructureAttributeListNumbering.LowerAlpha)]
    public void WritesEveryStandardListNumberingValue(PdfStructureAttributeListNumbering numbering)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" }, cancellationToken: TestContext.Current.CancellationToken);
        var list = builder.AddStructureElement(new("L"), document, cancellationToken: TestContext.Current.CancellationToken);

        builder.SetStructureElementListNumbering(list, numbering, cancellationToken: TestContext.Current.CancellationToken);

        var element = Find(builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!, "L");
        Assert.Equal(numbering.ToString(), element.EffectiveList.ListNumberingName);
        Assert.Equal(numbering, Assert.IsType<PdfStructureListAttributesInfo>(
            Assert.Single(element.Attributes!.Entries).AttributeObject).RecognizedListNumbering!.Value);
    }

    [Fact]
    public void SetsAndClearsNumberingOnALiveListElement()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" }, cancellationToken: TestContext.Current.CancellationToken);
        var list = builder.AddStructureElement(new("L"), document, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddStructureElement(new("LI"), list, cancellationToken: TestContext.Current.CancellationToken);

        var original = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal("None", Find(original, "L").EffectiveList.ListNumberingName);

        builder.SetStructureElementListNumbering(list, PdfStructureAttributeListNumbering.Decimal, cancellationToken: TestContext.Current.CancellationToken);
        var numbered = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;
        var numberedList = Find(numbered, "L");
        Assert.Equal("Decimal", numberedList.EffectiveList.ListNumberingName);
        var stored = Assert.Single(numberedList.Attributes!.Entries);
        var storedList = Assert.IsType<PdfStructureListAttributesInfo>(stored.AttributeObject);
        Assert.Equal(PdfStructureAttributeListNumbering.Decimal, storedList.RecognizedListNumbering!.Value);

        builder.ClearStructureElementListNumbering(list, cancellationToken: TestContext.Current.CancellationToken);
        var cleared = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal("None", Find(cleared, "L").EffectiveList.ListNumberingName);
        Assert.DoesNotContain(Find(cleared, "L").Attributes?.Entries ?? [],
            entry => entry.AttributeObject is PdfStructureListAttributesInfo);
        Assert.Equal("None", Find(original, "L").EffectiveList.ListNumberingName);
    }

    [Fact]
    public void RejectsUndefinedValuesAndNonListRolesWithoutChangingSnapshot()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" }, cancellationToken: TestContext.Current.CancellationToken);
        var paragraph = builder.AddStructureElement(new("P"), document, cancellationToken: TestContext.Current.CancellationToken);
        var before = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementListNumbering(
            paragraph, (PdfStructureAttributeListNumbering)int.MaxValue, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => builder.SetStructureElementListNumbering(
            paragraph, PdfStructureAttributeListNumbering.Disc, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(before, builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(Find(before, "P").Attributes);
    }

    private static PdfStructureElementInfo Find(PdfStructure structure, string role) =>
        structure.RootElements.SelectMany(Flatten).Single(element => element.Role == role);

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructureElementInfo element)
    {
        yield return element;
        foreach (var child in element.Children.OfType<PdfStructureElementInfo>())
            foreach (var nested in Flatten(child)) yield return nested;
    }
}
