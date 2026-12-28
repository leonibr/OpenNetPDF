using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class EntropyAndBlendTests
{
    [Fact]
    public async Task HuffmanLookupMatchesScalarDecoderAndRejectsDamagedEntropy()
    {
        var token = TestContext.Current.CancellationToken;
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"), token);
        int start = source.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff]);
        int end = source.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Assert.True(start >= 0 && end > start);
        byte[] original = source[start..(end + 2)];
        // Add a legal JPEG comment so the same entropy stream exercises
        // both the small-input decoder and the prefix table.
        int afterJfif = 4 + System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(4));
        byte[] large = [.. original.AsSpan(0, afterJfif), 0xff, 0xfe, 0x10, 0x02, .. new byte[4096], .. original.AsSpan(afterJfif)];
        var expected = Decode(original);
        Assert.Equal(expected, Decode(large));
        Assert.Equal(expected, Decode(large, 32768));
        Assert.Throws<OperationCanceledException>(() => Decode(large, cancelAfterFirstRow: true));
        // Keep EOI while removing the tail of the final scan. Lookahead
        // must never consume marker bytes as part of a Huffman symbol.
        byte[] damaged = [.. large.AsSpan(0, large.Length - 5), 0xff, 0xd9];
        var fast = Assert.Throws<PdfException>(() => Decode(damaged));
        var scalar = Assert.Throws<PdfException>(() => Decode(damaged, 32768));
        Assert.Equal("MalformedInput", fast.Code);
        Assert.Equal(scalar.SourceOffset, fast.SourceOffset);

        byte[] Decode(byte[] input, long scratch = 1_048_576, bool cancelAfterFirstRow = false)
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            long reserved = 0;
            using var budget = new ImageCodecBudget(new() { MaxImageCodecScratchBytes = scratch },
                _ => { }, cancellation.Token.ThrowIfCancellationRequested, n => reserved += n, _ => { }, "Render");
            try
            {
                using var jpeg = JpegDecoder.Open(input, budget);
                var pixels = new byte[jpeg.Height * jpeg.RowBytes];
                for (int row = 0; row < jpeg.Height; row++)
                {
                    Assert.True(jpeg.ReadRow(pixels.AsSpan(row * jpeg.RowBytes, jpeg.RowBytes)));
                    if (cancelAfterFirstRow && row == 0) cancellation.Cancel();
                }
                jpeg.Complete();
                return pixels;
            }
            finally { Assert.Equal(0, reserved); }
        }
    }

    [Theory]
    [InlineData(false, PdfBlendMode.Normal, 64)]
    [InlineData(true, PdfBlendMode.Normal, 64)]
    [InlineData(true, PdfBlendMode.Multiply, 0)]
    public async Task TranslucentSpanPreservesEdgesAndBlendMode(bool asynchronous, PdfBlendMode mode, int blue)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 20));
        void Fill(decimal x)
        {
            page.MoveTo(x, 0, token);
            page.LineTo(100 - x, 0, token);
            page.LineTo(100 - x, 20, token);
            page.LineTo(x, 20, token);
            page.ClosePath(token);
            page.Fill(PdfFillRule.Nonzero, token);
        }
        page.SetFillRgb(1, 0, 0, token);
        Fill(0);
        page.SetTransparency(new() { NonstrokingAlpha = .25m, BlendMode = mode }, token);
        page.SetFillRgb(0, 0, 1, token);
        Fill(2.5m);
        using var source = new MemoryStream();
        builder.Save(source, cancellationToken: token);
        source.Position = 0;
        using var reader = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        var options = new PdfRenderOptions { Dpi = 72 };
        using var result = asynchronous ? await PdfRasterizer.RenderLazyAsync(reader, 0, options, token)
            : PdfRasterizer.RenderLazy(reader, 0, options, token);
        byte[] row = new byte[result.Stride];
        result.CopyRow(10, row);
        for (int x = 0; x < 100; x++)
        {
            int distance = Math.Min(x, 99 - x);
            Assert.Equal(distance < 2 ? 255 : distance == 2 ? 223 : 191, row[4 * x]);
            Assert.Equal(0, row[4 * x + 1]);
            Assert.Equal(distance < 2 ? 0 : distance == 2 ? blue / 2 : blue, row[4 * x + 2]);
            Assert.Equal(255, row[4 * x + 3]);
        }
    }
}
