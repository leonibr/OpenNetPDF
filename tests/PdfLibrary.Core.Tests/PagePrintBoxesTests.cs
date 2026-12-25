using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class PagePrintBoxesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PrintBoxesRoundTripWithCropAndRotation(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(660, 840));
        var crop = new PdfPageBox(2, 2, 658, 838);
        var bleed = new PdfPageBox(15, 18, 645, 822);
        var trim = new PdfPageBox(24.25, 25.5, 636.25, 817.5);
        builder.SetPageCropBox(0, crop, token);
        builder.SetPagePrintBoxes(0, trim, bleed, token);
        builder.SetPageRotation(0, 90, token);

        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: token);
        else builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var pdf = PdfDocument.Open(output, cancellationToken: token);
        var page = pdf.GetPageInfo(0, token);
        Assert.Equal(new PdfPageBox(0, 0, 660, 840), page.MediaBox);
        Assert.Equal(crop, page.CropBox);
        Assert.Equal(90, page.Rotation);
        Assert.Equal(bleed, page.BleedBox);
        Assert.Equal(trim, page.TrimBox);
    }

    [Fact]
    public void InvalidReplacementLeavesThePreviousBoxesAndNullClearsThem()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(660, 840));
        var crop = new PdfPageBox(1, 1, 659, 839);
        var bleed = new PdfPageBox(10, 10, 650, 830);
        var trim = new PdfPageBox(24, 24, 636, 816);
        builder.SetPageCropBox(0, crop, token);
        builder.SetPagePrintBoxes(0, trim, bleed, token);

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPagePrintBoxes(0, trim, new(0, 0, 650, 830), token));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPagePrintBoxes(0, new(0, 0, 636, 816), bleed, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPagePrintBoxes(0, new(double.NaN, 24, 636, 816), bleed, token));
        using var prior = new MemoryStream();
        builder.Save(prior, cancellationToken: token);
        prior.Position = 0;
        using var initial = PdfDocument.Open(prior, cancellationToken: token);
        var page = initial.GetPageInfo(0, token);
        Assert.Equal(bleed, page.BleedBox);
        Assert.Equal(trim, page.TrimBox);

        builder.SetPagePrintBoxes(0, null, null, token);
        using var cleared = new MemoryStream();
        builder.Save(cleared, cancellationToken: token);
        cleared.Position = 0;
        using var pdf = PdfDocument.Open(cleared, cancellationToken: token);
        page = pdf.GetPageInfo(0, token);
        Assert.Equal(crop, page.BleedBox);
        Assert.Equal(crop, page.TrimBox);
    }
}
