using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R1CodecRoundTripTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompressedVectorContentSavesAndReopensOnTheActualHost(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.MoveTo(10, 10, token); page.LineTo(90, 10, token);
        page.LineTo(90, 90, token); page.LineTo(10, 90, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        await using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.Flate };
        var report = asynchronous
            ? await builder.SaveAsync(output, options, token)
            : builder.Save(output, options, token);
        Assert.Equal(output.Length, report.BytesWritten);
        Assert.True(output.CanWrite);
        Assert.Contains("/Filter /FlateDecode", Encoding.Latin1.GetString(output.ToArray()), StringComparison.Ordinal);
        output.Position = 0;
        await using (var reader = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token))
        {
            Assert.Equal(1, reader.PageCount);
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, token).MediaBox);
            var text = asynchronous ? await reader.GetPageTextAsync(0, cancellationToken: token)
                : reader.GetPageText(0, cancellationToken: token);
            Assert.Equal("", text.Text);
            Assert.Empty(text.Glyphs);
        }
        Assert.True(output.CanRead);
    }

    [Theory]
    [InlineData(false, "rgba", PdfContentCompression.None, true)]
    [InlineData(true, "rgba", PdfContentCompression.None, true)]
    [InlineData(false, "rgba", PdfContentCompression.Flate, true)]
    [InlineData(true, "rgba", PdfContentCompression.Flate, true)]
    [InlineData(false, "gray-paeth", PdfContentCompression.Flate, false)]
    [InlineData(true, "gray-paeth", PdfContentCompression.Flate, false)]
    public async Task PngAlphaAndPaethImagesSaveAndReopenOnTheActualHost(bool asynchronous,
        string fixture, PdfContentCompression compression, bool hasAlpha)
    {
        var token = TestContext.Current.CancellationToken;
        await using var builder = PdfDocumentBuilder.Create();
        await using var source = Source(fixture);
        var image = asynchronous
            ? await builder.AddPngAsync(source, new PdfPngOptions { LeaveOpen = true }, token)
            : builder.AddPng(source, new PdfPngOptions { LeaveOpen = true }, token);
        Assert.Equal(new PdfImageInfo(4, 2), builder.GetImageInfo(image, token));
        Assert.True(source.CanRead);
        await using var decoded = new MemoryStream();
        var decodedInfo = asynchronous
            ? await builder.DecodeImageAsync(image, decoded, cancellationToken: token)
            : builder.DecodeImage(image, decoded, cancellationToken: token);
        Assert.Equal(hasAlpha, decodedInfo.HasAlpha);
        // Original CC0 fixture samples, including hidden RGB under alpha zero.
        byte[] expected = hasAlpha
            ? [255, 0, 0, 0, 0, 255, 0, 64, 0, 0, 255, 128, 255, 255, 255, 255,
                17, 33, 65, 255, 240, 120, 60, 128, 10, 20, 30, 64, 0, 0, 0, 0]
            : [0, 64, 128, 255, 255, 128, 64, 0];
        Assert.Equal(expected, decoded.ToArray());
        builder.AddPage(new PdfPageSize(100, 100)).DrawImage(image, 10, 20, 40, 20, token);
        await using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ImageCompression = compression };
        if (asynchronous) await builder.SaveAsync(output, options, token);
        else builder.Save(output, options, token);
        var serialized = Encoding.Latin1.GetString(output.ToArray());
        Assert.Equal(hasAlpha, serialized.Contains("/SMask ", StringComparison.Ordinal));
        Assert.Equal(compression == PdfContentCompression.Flate,
            serialized.Contains("/Filter /FlateDecode", StringComparison.Ordinal));
        output.Position = 0;
        await using var reader = asynchronous
            ? await PdfDocument.OpenAsync(output, new PdfOpenOptions { LeaveOpen = true }, token)
            : PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, token).MediaBox);
        var text = asynchronous ? await reader.GetPageTextAsync(0, cancellationToken: token)
            : reader.GetPageText(0, cancellationToken: token);
        Assert.Equal("", text.Text);
        Assert.Empty(text.Glyphs);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BadPngChecksumIsMalformedAndRespectsSourceOwnership(bool asynchronous, bool leaveOpen)
    {
        await using var builder = PdfDocumentBuilder.Create();
        await using var source = Source("bad-crc");
        var options = new PdfPngOptions { LeaveOpen = leaveOpen };
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => builder.AddPngAsync(source, options, TestContext.Current.CancellationToken))
            : Assert.Throws<PdfException>(() => builder.AddPng(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-014", error.FeatureId);
        Assert.Equal(asynchronous ? "AddPngAsync" : "AddPng", error.Operation);
        Assert.Equal(leaveOpen, source.CanRead);
    }

    [Theory]
    [InlineData(false, 32, true)]
    [InlineData(true, 32, true)]
    [InlineData(false, 31, false)]
    [InlineData(true, 31, false)]
    public async Task RgbaRegistrationAdmitsExactDecodedQuotaAndRejectsOneBelow(bool asynchronous, int maximum, bool accepted)
    {
        await using var builder = PdfDocumentBuilder.Create();
        await using var source = Source("rgba");
        var options = new PdfPngOptions { LeaveOpen = true, MaxDecodedBytes = maximum };
        if (accepted)
        {
            var image = asynchronous
                ? await builder.AddPngAsync(source, options, TestContext.Current.CancellationToken)
                : builder.AddPng(source, options, TestContext.Current.CancellationToken);
            Assert.Equal(new PdfImageInfo(4, 2), builder.GetImageInfo(image, TestContext.Current.CancellationToken));
        }
        else
        {
            var error = asynchronous
                ? await Assert.ThrowsAsync<PdfException>(() => builder.AddPngAsync(source, options, TestContext.Current.CancellationToken))
                : Assert.Throws<PdfException>(() => builder.AddPng(source, options, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxDecodedBytes", error.LimitName);
        }
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AlreadyCanceledPngRegistrationPreservesTokenBeforeReadingOrTakingOwnership(bool asynchronous)
    {
        await using var builder = PdfDocumentBuilder.Create();
        await using var source = Source("rgba");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var options = new PdfPngOptions { LeaveOpen = false };
        var error = asynchronous
            ? await Assert.ThrowsAnyAsync<OperationCanceledException>(() => builder.AddPngAsync(source, options, cancellation.Token))
            : Assert.ThrowsAny<OperationCanceledException>(() => builder.AddPng(source, options, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(source.CanRead);
        Assert.Equal(0, source.Position);
    }

    private static MemoryStream Source(string fixture)
        => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "R1Png", fixture + ".png")), writable: false);
}
