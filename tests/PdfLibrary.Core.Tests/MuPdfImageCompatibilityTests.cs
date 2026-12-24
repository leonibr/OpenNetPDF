using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class MuPdfImageCompatibilityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DefaultJpegAndSoftMaskedImageSurvivePageImport(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"));
        await using var document = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: token)
            : PdfDocument.Open(input, cancellationToken: token);
        Assert.Equal(2, document.PageCount);

        using var builder = PdfDocumentBuilder.Create();
        if (asynchronous) await builder.ImportPagesAsync(document, [1, 0], cancellationToken: token);
        else builder.ImportPages(document, [1, 0], cancellationToken: token);

        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: token);
        else builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, cancellationToken: token);
        Assert.Equal(2, reopened.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 300, 220), reopened.GetPageInfo(0, token).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 240, 320), reopened.GetPageInfo(1, token).MediaBox);
    }
}
