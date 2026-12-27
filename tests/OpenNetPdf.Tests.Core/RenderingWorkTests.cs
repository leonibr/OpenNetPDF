using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class RenderingWorkTests
{
    [Theory]
    [InlineData(false, 72)]
    [InlineData(true, 72)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public async Task JpegMatchesOriginalIntegerTransform(bool asynchronous, int dpi)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"));
        using var reader = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        var options = new PdfRenderOptions { Dpi = dpi };
        using var page = asynchronous ? await PdfRasterizer.RenderLazyAsync(reader, 0, options, token)
            : PdfRasterizer.RenderLazy(reader, 0, options, token);
        var pixels = new byte[page.Stride * page.Height];
        page.CopyPixels(pixels);
        // Full RGBA reference from the original two-pass scalar decoder.
        string expected = dpi == 72
            ? "FB7D25D8B15566EAA644E10B6F4AE7DFCD6B743A4DE2CF40AE1192C3F4DAED55"
            : "9FB8F6BBA080F948A6E2336263418C0517B4A4FBE95261C0638DABBC24CCBDCA";
        Assert.Equal(expected, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThumbnailChecksFullDecodedSizeAndFinalMarker(bool corrupt)
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"), token);
        if (corrupt)
        {
            int end = bytes.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
            Assert.True(end > 0);
            bytes[end] = 0;
        }
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = await PdfDocument.OpenLazyAsync(stream, cancellationToken: token);
        var options = new PdfRenderOptions
        {
            Dpi = 3,
            Limits = corrupt ? new() : new() { MaxDecodedBytes = 24 * 24 * 3 - 1 }
        };
        var error = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            using var page = await PdfRasterizer.RenderLazyAsync(reader, 0, options, token);
        });
        if (corrupt) Assert.Equal("MalformedInput", error.Code);
        else Assert.Equal("MaxDecodedBytes", error.LimitName);
    }

    [Theory]
    [InlineData("72 0 0 72 25 178", "AF628FA2A48630C3BFA8BC5D2621FBB3A625C35EFDC420F0288A4708912F8DFF")]
    [InlineData("-72 0 0 72 97 178", "36BB68A0F89A2C743523714FFDF90E45A8B886C59596E823605AAF0DBFFBC1F1")]
    [InlineData("72 1 2 72 25 178", "36D8E8C5D3BD4874006C6368B0E204C579B054FDDB9692D0EC3750AB52477896")]
    [InlineData("72 0 0 72 -10 178", "006B3CCE2D4D39AF8BBAA0095C5773EDFDD266C23CDFACC5597458AB7C1AF760")]
    [InlineData("72 0 0 -72 25 250", "4718FB6547E56C4777A1A82ED75B8513A66CB43810FC9EF3B2923155F288FDD4")]
    public async Task BilinearThumbnailMatchesFullDecode(string matrix, string expected)
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-default-images.pdf"), token);
        int start = fixture.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff]);
        int end = fixture.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Assert.True(start >= 0 && end > start);
        using var source = BilinearImage(fixture.AsSpan(start, end + 2 - start), matrix);
        using var reader = await PdfDocument.OpenLazyAsync(source, cancellationToken: token);
        using var page = await PdfRasterizer.RenderLazyAsync(reader, 0, new() { Dpi = 2 }, token);
        var pixels = new byte[page.Stride * page.Height];
        page.CopyPixels(pixels);
        Assert.Equal(expected, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
    }

    private static MemoryStream BilinearImage(ReadOnlySpan<byte> jpeg, string matrix)
    {
        var pdf = new MemoryStream();
        void Write(string text) => pdf.Write(System.Text.Encoding.ASCII.GetBytes(text));
        long[] offsets = new long[6];
        void Begin(int id)
        {
            offsets[id] = pdf.Position;
            Write(FormattableString.Invariant($"{id} 0 obj\n"));
        }
        Write("%PDF-1.7\n");
        Begin(1);
        Write("<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        Begin(2);
        Write("<</Type/Pages/Count 1/Kids[3 0 R]>>\nendobj\n");
        Begin(3);
        Write("<</Type/Page/MediaBox[0 0 240 320]/Parent 2 0 R/Resources<</XObject<</J 4 0 R>>>>/Contents 5 0 R>>\nendobj\n");
        Begin(4);
        Write("<</Type/XObject/Subtype/Image/Interpolate true/Width 24/Height 24/BitsPerComponent 8/ColorSpace/DeviceRGB");
        Write(FormattableString.Invariant($"/Filter/DCTDecode/Length {jpeg.Length}>>\nstream\n"));
        pdf.Write(jpeg);
        Write("\nendstream\nendobj\n");
        Begin(5);
        string content = $"q {matrix} cm /J Do Q";
        Write(FormattableString.Invariant($"<</Length {content.Length}>>\nstream\n{content}\nendstream\nendobj\n"));
        long xref = pdf.Position;
        Write("xref\n0 6\n0000000000 65535 f \n");
        for (int i = 1; i <= 5; i++) Write(FormattableString.Invariant($"{offsets[i]:D10} 00000 n \n"));
        Write(FormattableString.Invariant($"trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n"));
        pdf.Position = 0;
        return pdf;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WholeFontChecksumStillIncludesHeadAdjustment(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var original = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"), token);
        using var builder = PdfDocumentBuilder.Create();
        using var data = new MemoryStream(original, writable: false);
        var font = builder.EmbedTrueTypeFont(data, new() { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.AddPage(new PdfPageSize(120, 120)).DrawText(font, "Hello", 10, 30, 18, token);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: token);
        var pdf = output.ToArray();
        int program = pdf.AsSpan().IndexOf(original);
        int head = original.AsSpan().IndexOf("head"u8);
        Assert.True(program >= 0 && head >= 0);
        int offset = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(head + 8));
        // The head table checksum ignores this word. The whole-font check must catch it.
        pdf[program + offset + 8] ^= 1;
        using var source = new MemoryStream(pdf, writable: false);
        using var reader = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        var error = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            using var page = asynchronous ? await PdfRasterizer.RenderLazyAsync(reader, 0, cancellationToken: token)
                : PdfRasterizer.RenderLazy(reader, 0, cancellationToken: token);
        });
        Assert.Equal("MalformedInput", error.Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextGroupsShareOneFontProgramAndRespectWorkLimits(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        using var data = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        long size = data.Length;
        var font = builder.EmbedTrueTypeFont(data, new() { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        var page = builder.AddPage(new PdfPageSize(120, 120));
        page.DrawText(font, "Hello", 10, 90, 18, token);
        page.DrawText(font, "Hello", 10, 30, 18, token);
        using var source = new MemoryStream();
        builder.Save(source, cancellationToken: token);
        source.Position = 0;
        using var reader = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);

        async Task<byte[]> Render(long fontBytes, long work)
        {
            var options = new PdfRenderOptions { Dpi = 72, Limits = new() { MaxWork = work, MaxFontProgramBytes = fontBytes } };
            using var result = asynchronous ? await PdfRasterizer.RenderLazyAsync(reader, 0, options, token)
                : PdfRasterizer.RenderLazy(reader, 0, options, token);
            var pixels = new byte[result.Stride * result.Height];
            result.CopyPixels(pixels);
            return pixels;
        }

        var low = await Assert.ThrowsAsync<PdfException>(() => Render(size, 100));
        Assert.Equal("MaxWork", low.LimitName);
        var small = await Assert.ThrowsAsync<PdfException>(() => Render(size - 1, 10_000_000));
        Assert.Equal("MaxFontProgramBytes", small.LimitName);
        var pixels = await Render(size, 10_000_000);
        Assert.Contains(pixels, value => value < 255);
        Assert.True(pixels.AsSpan(0, pixels.Length / 2).SequenceEqual(pixels.AsSpan(pixels.Length / 2)));
    }
}
