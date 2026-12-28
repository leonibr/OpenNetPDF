using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureTextFlowAttributesTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void SetsReplacesAndClearsTextFlowWithoutChangingOtherOwners()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" }, cancellationToken: TestContext.Current.CancellationToken);
        var list = builder.AddStructureElement(new("L"), document, cancellationToken: TestContext.Current.CancellationToken);
        builder.SetStructureElementListNumbering(list, PdfStructureAttributeListNumbering.Decimal, cancellationToken: TestContext.Current.CancellationToken);
        var original = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;

        builder.SetStructureElementTextFlowAttributes(list, new()
        {
            Placement = PdfStructureAttributePlacement.Block,
            WritingMode = PdfStructureAttributeWritingMode.TbRl,
            SpaceBefore = 3,
            TextIndent = -2,
            TextAlign = PdfStructureAttributeTextAlign.Justify,
            LineHeightKind = PdfStructureAttributeLineHeightKind.Number,
            LineHeightNumber = 16
        }, cancellationToken: TestContext.Current.CancellationToken);

        var set = Find(builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!, "L");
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
        }, cancellationToken: TestContext.Current.CancellationToken);
        var replaced = Find(builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!, "L");
        Assert.Equal(0, replaced.EffectiveLayout.SpaceBefore);
        Assert.Equal(5, replaced.EffectiveLayout.SpaceAfter);
        Assert.Equal(0, replaced.EffectiveLayout.TextIndent);
        var storedLayout = Assert.Single(replaced.Attributes!.Entries
            .Select(entry => entry.AttributeObject).OfType<PdfStructureLayoutAttributesInfo>());
        Assert.Null(storedLayout.SpaceBefore);
        Assert.Null(storedLayout.TextIndent);
        Assert.Equal("Decimal", replaced.EffectiveList.ListNumberingName);

        builder.ClearStructureElementTextFlowAttributes(list, cancellationToken: TestContext.Current.CancellationToken);
        var cleared = Find(builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!, "L");
        Assert.DoesNotContain(cleared.Attributes!.Entries,
            entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo);
        Assert.Contains(cleared.Attributes.Entries,
            entry => entry.AttributeObject is PdfStructureListAttributesInfo);
        Assert.Equal("Decimal", cleared.EffectiveList.ListNumberingName);
        Assert.Null(Find(original, "L").Attributes?.Entries
            .FirstOrDefault(entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo));

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var reopenedList = Find(reopened.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!, "L");
        Assert.Equal("Decimal", reopenedList.EffectiveList.ListNumberingName);
        Assert.DoesNotContain(reopenedList.Attributes!.Entries,
            entry => entry.AttributeObject is PdfStructureLayoutAttributesInfo);
    }

    [Fact]
    public void RejectsInvalidOrInapplicableValuesWithoutChangingSnapshot()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(100, 100));
        var document = builder.AddStructureElement(new("Document") { Language = "en" }, cancellationToken: TestContext.Current.CancellationToken);
        var paragraph = builder.AddStructureElement(new("P"), document, cancellationToken: TestContext.Current.CancellationToken);
        var before = builder.GetStructure(cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Throws<InvalidOperationException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { BlockAlign = PdfStructureAttributeBlockAlign.Middle }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { Placement = (PdfStructureAttributePlacement)int.MaxValue }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { SpaceBefore = double.NaN }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => builder.SetStructureElementTextFlowAttributes(paragraph,
            new() { LineHeightKind = PdfStructureAttributeLineHeightKind.Normal, LineHeightNumber = 12 }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => builder.SetStructureElementTextFlowAttributes(paragraph, new(), cancellationToken: TestContext.Current.CancellationToken));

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
