using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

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
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var list = builder.AddStructureElement(new("L"), document);

        builder.SetStructureElementListNumbering(list, numbering);

        var element = Find(builder.GetStructure()!, "L");
        Assert.Equal(numbering.ToString(), element.EffectiveList.ListNumberingName);
        Assert.Equal(numbering, Assert.IsType<PdfStructureListAttributesInfo>(
            Assert.Single(element.Attributes!.Entries).AttributeObject).RecognizedListNumbering!.Value);
    }

    [Fact]
    public void SetsAndClearsNumberingOnALiveListElement()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var list = builder.AddStructureElement(new("L"), document);
        builder.AddStructureElement(new("LI"), list);

        var original = builder.GetStructure()!;
        Assert.Equal("None", Find(original, "L").EffectiveList.ListNumberingName);

        builder.SetStructureElementListNumbering(list, PdfStructureAttributeListNumbering.Decimal);
        var numbered = builder.GetStructure()!;
        var numberedList = Find(numbered, "L");
        Assert.Equal("Decimal", numberedList.EffectiveList.ListNumberingName);
        var stored = Assert.Single(numberedList.Attributes!.Entries);
        var storedList = Assert.IsType<PdfStructureListAttributesInfo>(stored.AttributeObject);
        Assert.Equal(PdfStructureAttributeListNumbering.Decimal, storedList.RecognizedListNumbering!.Value);

        builder.ClearStructureElementListNumbering(list);
        var cleared = builder.GetStructure()!;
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
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var paragraph = builder.AddStructureElement(new("P"), document);
        var before = builder.GetStructure()!;

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementListNumbering(
            paragraph, (PdfStructureAttributeListNumbering)int.MaxValue));
        Assert.Throws<InvalidOperationException>(() => builder.SetStructureElementListNumbering(
            paragraph, PdfStructureAttributeListNumbering.Disc));

        Assert.Same(before, builder.GetStructure());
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
