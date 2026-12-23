using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R1FontMetadataReuseTests
{
    [Theory]
    [InlineData(false, false, PdfFontEmbeddingMode.Full)]
    [InlineData(false, true, PdfFontEmbeddingMode.Full)]
    [InlineData(true, false, PdfFontEmbeddingMode.Full)]
    [InlineData(true, true, PdfFontEmbeddingMode.Full)]
    [InlineData(false, false, PdfFontEmbeddingMode.Subset)]
    [InlineData(false, true, PdfFontEmbeddingMode.Subset)]
    [InlineData(true, false, PdfFontEmbeddingMode.Subset)]
    [InlineData(true, true, PdfFontEmbeddingMode.Subset)]
    public async Task RepeatedSelectionsExtractAndImportUnderUnchangedDefaults(
        bool asynchronous, bool import, PdfFontEmbeddingMode embedding)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(CreateRepeatedDocument(embedding, 48), writable: false);
        await using var reader = asynchronous
            ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        const string expected = "HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH";
        if (!import)
        {
            var result = asynchronous ? await reader.GetPageTextAsync(0, cancellationToken: token)
                : reader.GetPageText(0, cancellationToken: token);
            Assert.Equal(expected, result.Text);
            Assert.Equal(48, result.Glyphs.Count);
            return;
        }

        await using var target = PdfDocumentBuilder.Create();
        if (asynchronous) await target.ImportPagesAsync(reader, [0], cancellationToken: token);
        else target.ImportPages(reader, [0], cancellationToken: token);
        await reader.DisposeAsync(); // Copied font/program/content must be independently owned.
        using var output = new MemoryStream();
        if (asynchronous) await target.SaveAsync(output, Uncompressed(), token);
        else target.Save(output, Uncompressed(), token);
        output.Position = 0;
        await using var copied = asynchronous ? await PdfDocument.OpenAsync(output, cancellationToken: token)
            : PdfDocument.Open(output, cancellationToken: token);
        Assert.Equal(expected, (asynchronous ? await copied.GetPageTextAsync(0, cancellationToken: token)
            : copied.GetPageText(0, cancellationToken: token)).Text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MetadataHitStillAdmitsEveryUseOfTheToUnicodeMap(bool asynchronous, bool codeUnits)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(CreateRepeatedDocument(PdfFontEmbeddingMode.Full, 2), writable: false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        var options = codeUnits ? new PdfTextExtractionOptions { MaxCMapCodeUnits = 95 }
            : new PdfTextExtractionOptions { MaxCMapEntries = 95 };
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, options, token))
            : Assert.Throws<PdfException>(() => reader.GetPageText(0, options, token));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal(codeUnits ? "MaxCMapCodeUnits" : "MaxCMapEntries", error.LimitName);
        Assert.Equal(asynchronous ? "GetPageTextAsync" : "GetPageText", error.Operation);
        var allowed = codeUnits ? new PdfTextExtractionOptions { MaxCMapCodeUnits = 190 }
            : new PdfTextExtractionOptions { MaxCMapEntries = 190 };
        Assert.Equal("HH", (asynchronous ? await reader.GetPageTextAsync(0, allowed, token)
            : reader.GetPageText(0, allowed, token)).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DistinctFontDefinitionsWithTheSameNamesDoNotReuseDescriptorAdmission(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        using var fontInput = FontInput();
        var first = builder.EmbedTrueTypeFont(fontInput, cancellationToken: token);
        fontInput.Position = 0;
        var second = builder.EmbedTrueTypeFont(fontInput, cancellationToken: token);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(first, "H", 40, 700, 12, token);
        page.DrawText(second, "A", 55, 700, 12, token);
        using var output = new MemoryStream();
        builder.Save(output, Uncompressed(), token);
        var pdf = Encoding.Latin1.GetString(output.ToArray());
        var firstMetric = pdf.IndexOf("/StemV 95", StringComparison.Ordinal);
        var secondMetric = pdf.IndexOf("/StemV 95", firstMetric + 1, StringComparison.Ordinal);
        Assert.True(firstMetric >= 0 && secondMetric > firstMetric);
        // Same byte length preserves every xref offset. Each font still points to
        // a real program; only the second authored descriptor contradicts it.
        pdf = pdf[..secondMetric] + "/StemV 96" + pdf[(secondMetric + 9)..];
        using var source = new MemoryStream(Encoding.Latin1.GetBytes(pdf), writable: false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, cancellationToken: token))
            : Assert.Throws<PdfException>(() => reader.GetPageText(0, cancellationToken: token));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-013", error.FeatureId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreshOperationsPreserveCancellationAndActualReadFaultsThenRecover(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new FaultableSource(CreateRepeatedDocument(PdfFontEmbeddingMode.Full, 2));
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        Assert.Equal("HH", (asynchronous ? await reader.GetPageTextAsync(0, cancellationToken: token)
            : reader.GetPageText(0, cancellationToken: token)).Text);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var canceledError = asynchronous
            ? await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.GetPageTextAsync(0, cancellationToken: canceled.Token))
            : Assert.ThrowsAny<OperationCanceledException>(() => reader.GetPageText(0, cancellationToken: canceled.Token));
        Assert.Equal(canceled.Token, canceledError.CancellationToken);
        source.Failure = new IOException("R1 font source read fault");
        var failed = asynchronous
            ? await Assert.ThrowsAsync<IOException>(() => reader.GetPageTextAsync(0, cancellationToken: token))
            : Assert.Throws<IOException>(() => reader.GetPageText(0, cancellationToken: token));
        Assert.Same(source.Failure, failed);
        source.Failure = null;
        Assert.Equal("HH", (asynchronous ? await reader.GetPageTextAsync(0, cancellationToken: token)
            : reader.GetPageText(0, cancellationToken: token)).Text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FontSelectionsWithoutShowsDoNotConsumeMappingOrAdmitUnusedPrograms(
        bool asynchronous, bool firstShow)
    {
        var token = TestContext.Current.CancellationToken;
        var raw = Encoding.Latin1.GetString(CreateRepeatedDocument(PdfFontEmbeddingMode.Full, 48));
        const string show = "<0048> Tj";
        Assert.Equal(48, raw.Split(show, StringSplitOptions.None).Length - 1);
        var first = raw.IndexOf(show, StringComparison.Ordinal);
        // Leave every Tf and text position intact. Same-length edits retain the
        // original stream length/xref and eliminate only selected show operators.
        raw = firstShow ? raw[..(first + show.Length)]
            + raw[(first + show.Length)..].Replace(show, new string(' ', show.Length), StringComparison.Ordinal)
            : raw.Replace(show, new string(' ', show.Length), StringComparison.Ordinal);
        if (!firstShow)
        {
            Assert.Contains("/StemV 95", raw);
            raw = raw.Replace("/StemV 95", "/StemV 96", StringComparison.Ordinal);
        }
        using var source = new MemoryStream(Encoding.Latin1.GetBytes(raw), writable: false);
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(source, cancellationToken: token)
            : PdfDocument.Open(source, cancellationToken: token);
        var options = new PdfTextExtractionOptions { MaxCMapEntries = firstShow ? 95 : 1 };
        var text = asynchronous ? await reader.GetPageTextAsync(0, options, token)
            : reader.GetPageText(0, options, token);
        Assert.Equal(firstShow ? "H" : "", text.Text);
        Assert.Equal(firstShow ? 1 : 0, text.Glyphs.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SimpleFontAndSpecialistReadersReacquireTheirMapsUnderTheDecodedLifetimeCap(
        bool asynchronous, bool layout)
    {
        var token = TestContext.Current.CancellationToken;
        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf")));
        var objectStart = raw.IndexOf("4 0 obj\n", StringComparison.Ordinal);
        var bodyStart = raw.IndexOf("\nstream\n", objectStart, StringComparison.Ordinal) + 8;
        Assert.True(objectStart > 0 && bodyStart > objectStart);
        Assert.Contains("<< /Length 44 >>", raw[objectStart..bodyStart]);
        const string content = "BT /F1 10 Tf (H) Tj /F1 10 Tf (A) Tj ET\n";
        raw = raw[..bodyStart] + content.PadRight(44) + raw[(bodyStart + 44)..];
        var pdf = Encoding.Latin1.GetBytes(raw);

        // Content44 plus two actual365-byte maps exceeds700. Reusing a map here
        // would wrongly pass; this simple font and the layout parser are outside
        // the explicit-CID ordinary-reader reuse contract.
        using (var source = new MemoryStream(pdf, writable: false))
        {
            await using var reader = asynchronous
                ? await PdfDocument.OpenAsync(source, new() { MaxLifetimeContentBytes = 700 }, token)
                : PdfDocument.Open(source, new() { MaxLifetimeContentBytes = 700 }, token);
            PdfException error;
            if (layout)
                error = asynchronous
                    ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextLayoutAsync(0, cancellationToken: token))
                    : Assert.Throws<PdfException>(() => reader.GetPageTextLayout(0, cancellationToken: token));
            else
                error = asynchronous
                    ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, cancellationToken: token))
                    : Assert.Throws<PdfException>(() => reader.GetPageText(0, cancellationToken: token));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        }
        using var control = new MemoryStream(pdf, writable: false);
        await using var admitted = asynchronous ? await PdfDocument.OpenAsync(control, cancellationToken: token)
            : PdfDocument.Open(control, cancellationToken: token);
        var text = layout
            ? (asynchronous ? await admitted.GetPageTextLayoutAsync(0, cancellationToken: token)
                : admitted.GetPageTextLayout(0, cancellationToken: token)).Source.Text
            : (asynchronous ? await admitted.GetPageTextAsync(0, cancellationToken: token)
                : admitted.GetPageText(0, cancellationToken: token)).Text;
        Assert.Equal("HA", text);
    }

    private static byte[] CreateRepeatedDocument(PdfFontEmbeddingMode embedding, int repetitions)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        using var source = FontInput();
        var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { EmbeddingMode = embedding }, token);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        for (var i = 0; i < repetitions; i++) page.DrawText(font, "H", 40 + i, 700, 12, token);
        using var output = new MemoryStream();
        builder.Save(output, Uncompressed(), token);
        return output.ToArray();
    }

    private static MemoryStream FontInput() => new(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
    private static PdfSaveOptions Uncompressed() => new() { ContentCompression = PdfContentCompression.None };

    private sealed class FaultableSource(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        internal IOException? Failure;
        public override int Read(byte[] buffer, int offset, int count)
            => Failure is { } error ? throw error : base.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer)
            => Failure is { } error ? throw error : base.Read(buffer);
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is { } error) throw error;
            return base.Read(buffer.Span);
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
