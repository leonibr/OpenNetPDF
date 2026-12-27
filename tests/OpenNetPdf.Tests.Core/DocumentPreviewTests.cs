using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class DocumentPreviewTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreviewCanBePromotedOnceWithoutTakingStreamOwnership(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = File.OpenRead(Fixture("mupdf-default-images.pdf"));
        var preview = asynchronous ? await PdfDocument.Preview.OpenAsync(source, new(), token)
            : PdfDocument.Preview.Open(source, new(), token);
        Assert.Equal(2, preview.PageCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => preview.GetMediaBox(2));
        Assert.Throws<OperationCanceledException>(() => preview.Validate(new CancellationToken(true)));
        await using (var document = asynchronous ? await preview.ValidateAsync(token) : preview.Validate(token))
        {
            Assert.Equal(preview.PageCount, document.PageCount);
            for (var i = 0; i < preview.PageCount; i++)
                Assert.Equal(preview.GetMediaBox(i), document.GetPageInfo(i, token).MediaBox);
            Assert.Throws<InvalidOperationException>(() => preview.Validate(token));
        }
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CorruptImageIsRejectedAtValidation(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var data = await File.ReadAllBytesAsync(Fixture("mupdf-default-images.pdf"), token);
        var end = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Assert.True(end >= 0);
        data[end] = 0;
        using var source = new MemoryStream(data);
        var preview = asynchronous ? await PdfDocument.Preview.OpenAsync(source, new(), token)
            : PdfDocument.Preview.Open(source, new(), token);
        Assert.Equal(2, preview.PageCount);
        var error = asynchronous ? await Assert.ThrowsAsync<PdfException>(() => preview.ValidateAsync(token))
            : Assert.Throws<PdfException>(() => preview.Validate(token));
        Assert.Equal("MalformedInput", error.Code);
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PageLimitAndBrokenIndexAreRejectedImmediately(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = File.OpenRead(Fixture("mupdf-default-images.pdf"));
        var options = new PdfOpenOptions { MaxPages = 1 };
        var error = asynchronous ? await Assert.ThrowsAsync<PdfException>(() => PdfDocument.Preview.OpenAsync(source, options, token))
            : Assert.Throws<PdfException>(() => PdfDocument.Preview.Open(source, options, token));
        Assert.Equal("MaxPages", error.LimitName);
        await using var broken = File.OpenRead(Fixture("wrong-startxref.pdf"));
        if (asynchronous) await Assert.ThrowsAsync<PdfException>(() => PdfDocument.Preview.OpenAsync(broken, new(), token));
        else Assert.Throws<PdfException>(() => PdfDocument.Preview.Open(broken, new(), token));
        Assert.True(broken.CanRead);
    }

    [Fact]
    public async Task BufferedAndScalarReadersReportTheSameWorkLimitOffset()
    {
        var token = TestContext.Current.CancellationToken;
        var input = await File.ReadAllBytesAsync(Fixture("blank-letter.pdf"), token);
        for (int limit = 1; limit <= 384; limit += 7)
        {
            var options = new PdfOpenOptions { MaxWorkPerOperation = limit };
            using var scalar = new CustomSource(input);
            using var buffered = new MemoryStream(input);
            using var file = File.OpenRead(Fixture("blank-letter.pdf"));
            var expected = Assert.Throws<PdfException>(() => PdfDocument.Preview.Open(scalar, options, token));
            var actual = Assert.Throws<PdfException>(() => PdfDocument.Preview.Open(buffered, options, token));
            Assert.Equal("MaxWorkPerOperation", expected.LimitName);
            Assert.Equal(expected.LimitName, actual.LimitName);
            Assert.Equal(expected.SourceOffset, actual.SourceOffset);
            var fast = Assert.Throws<PdfException>(() => PdfDocument.Preview.Open(file, options, token));
            Assert.Equal(expected.LimitName, fast.LimitName);
            Assert.Equal(expected.SourceOffset, fast.SourceOffset);
        }
    }

    [Fact]
    public async Task PreviewReadsClassicRowAcrossFourKiBBoundary()
    {
        var token = TestContext.Current.CancellationToken;
        var original = await File.ReadAllTextAsync(Fixture("blank-letter.pdf"), token);
        var start = original.IndexOf("xref", StringComparison.Ordinal);
        const int target = 4080;
        var body = original.Insert(start, new string(' ', target - start))
            .Replace("startxref\n203\n", "startxref\n4080\n", StringComparison.Ordinal);
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, body, token);
            await using var file = File.OpenRead(path);
            var preview = PdfDocument.Preview.Open(file, new(), token);
            Assert.Equal(1, preview.PageCount);
            using var full = preview.Validate(token);
            Assert.Equal(full.GetPageInfo(0, token).MediaBox, preview.GetMediaBox(0));
        }
        finally { File.Delete(path); }
    }

    private sealed class CustomSource(byte[] data) : MemoryStream(data);
}
