using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureTextFlowAttributesTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void SetsReplacesAndClearsTextFlowWithoutChangingOtherOwners()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var list = builder.AddStructureElement(new("L"), document);
        builder.SetStructureElementListNumbering(list, PdfStructureAttributeListNumbering.Decimal);
        var original = builder.GetStructure()!;

        builder.SetStructureElementTextFlowAttributes(list, new()
        {
            Placement = PdfStructureAttributePlacement.Block,
            WritingMode = PdfStructureAttributeWritingMode.TbRl,
            SpaceBefore = 3,
            TextIndent = -2,
            TextAlign = PdfStructureAttributeTextAlign.Justify,
            LineHeightKind = PdfStructureAttributeLineHeightKind.Number,
            LineHeightNumber = 16
        });

        var set = Find(builder.GetStructure()!, "L");
        Assert.Equal("Decimal", set.EffectiveList.ListNumberingName);
        Assert.Equal(PdfStructureAttributePlacement.Block, set.EffectiveLayout.Placement);
        Assert.Equal(PdfStructureAttributeWritingMode.TbRl, set.EffectiveLayout.WritingMode);
        Assert.Equal(3, set.EffectiveLayout.SpaceBefore);
        Assert.Equal(-2, set.EffectiveLayout.TextIndent);
        Assert.Equal(PdfStructureAttributeTextAlign.Justify, set.EffectiveLayout.TextAlign);
        Assert.Equal(PdfStructureAttributeLineHeightKind.Number, set.EffectiveLayout.LineHeight?.Kind);
        Assert.Equal(16, set.EffectiveLayout.LineHeight?.Number);
        Assert.Contains(set.Attributes!.Entries, entry => entry.AttributeObject is PdfStructureListAttributesInfo);

        builder.SetStructureElementTextFlowAttributes(list, new()
        {
            WritingMode = PdfStructureAttributeWritingMode.RlTb,
            SpaceAfter = 5,
            LineHeightKind = PdfStructureAttributeLineHeightKind.Normal
        });
        var replaced = Find(builder.GetStructure()!, "L");
        Assert.Equal(0, replaced.EffectiveLayout.SpaceBefore);
        Assert.Equal(5, replaced.EffectiveLayout.SpaceAfter);
        Assert.Equal(0, replaced.EffectiveLayout.TextIndent);
        var storedLayout = Assert.Single(replaced.Attributes!.Entries
            .Select(entry => entry.AttributeObject).OfType<PdfStructureLayoutAttributesInfo>());
        Assert.Null(storedLayout.SpaceBefore);
        Assert.Null(storedLayout.TextIndent);
        Assert.Equal("Decimal", replaced.EffectiveList.ListNumberingName);

        builder.ClearStructureElementTextFlowAttributes(list);
        var cleared = Find(builder.GetStructure()!, "L");
        Assert.DoesNotContain(cleared.Attributes!.Entries,
            entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo);
        Assert.Contains(cleared.Attributes.Entries,
            entry => entry.AttributeObject is PdfStructureListAttributesInfo);
        Assert.Equal("Decimal", cleared.EffectiveList.ListNumberingName);
        Assert.Null(Find(original, "L").Attributes?.Entries
            .FirstOrDefault(entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo));

        using var output = new MemoryStream();
        builder.Save(output);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true });
        var reopenedList = Find(reopened.GetStructure()!, "L");
        Assert.Equal("Decimal", reopenedList.EffectiveList.ListNumberingName);
        Assert.DoesNotContain(reopenedList.Attributes!.Entries,
            entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo);
    }

    [Fact]
    public void RejectsInvalidOrInapplicableValuesWithoutChangingSnapshot()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" });
        var paragraph = builder.AddStructureElement(new("P"), document);
        var before = builder.GetStructure()!;

        Assert.Throws<InvalidOperationException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { BlockAlign = PdfStructureAttributeBlockAlign.Middle }));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { Placement = (PdfStructureAttributePlacement)int.MaxValue }));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { SpaceBefore = double.NaN }));
        Assert.Throws<ArgumentException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { LineHeightKind = PdfStructureAttributeLineHeightKind.Normal, LineHeightNumber = 12 }));
        Assert.Throws<ArgumentException>(() => builder.SetStructureElementTextFlowAttributes(paragraph, new()));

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
