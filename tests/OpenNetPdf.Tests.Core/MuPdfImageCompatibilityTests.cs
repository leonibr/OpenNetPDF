using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class MuPdfImageCompatibilityTests
{
    [Fact]
    public async Task MissingJpegEndMarkerReportsSameOffsetForBufferedAndAsyncOpen()
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"), token);
        var end = bytes.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Assert.True(end >= 0);
        bytes[end] = 0;

        using var buffered = new MemoryStream(bytes);
        using var asynchronous = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(buffered, cancellationToken: token));
        var reference = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            using var document = await PdfDocument.OpenAsync(asynchronous, cancellationToken: token);
        });
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal(reference.Code, error.Code);
        Assert.Equal(reference.SourceOffset, error.SourceOffset);
    }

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
