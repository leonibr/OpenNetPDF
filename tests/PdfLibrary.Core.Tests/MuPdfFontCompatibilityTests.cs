using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class MuPdfFontCompatibilityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportedIdentityFontPreservesTextWithMuPdfFullName(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-embedded-truetype.pdf"));
        using var builder = PdfDocumentBuilder.Create();
        await using (var document = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: token)
            : PdfDocument.Open(input, cancellationToken: token))
        {
            if (asynchronous) await builder.ImportPagesAsync(document, [2, 0, 2], cancellationToken: token);
            else builder.ImportPages(document, [2, 0, 2], cancellationToken: token);
        }

        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: token);
        else builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, cancellationToken: token);
        Assert.Equal(3, reopened.PageCount);
        Assert.Equal("Third page", reopened.GetPageText(0, cancellationToken: token).Text);
        Assert.Equal("First page", reopened.GetPageText(1, cancellationToken: token).Text);
        Assert.Equal("Third page", reopened.GetPageText(2, cancellationToken: token).Text);
    }
}
