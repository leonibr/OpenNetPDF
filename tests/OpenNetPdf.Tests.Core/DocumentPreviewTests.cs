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
        var preview = asynchronous ? await PdfDocument.OpenPreviewAsync(source, new(), token)
            : PdfDocument.OpenPreview(source, new(), token);
        Assert.Equal(2, preview.PageCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => preview.GetPageInfo(2));
        Assert.Throws<OperationCanceledException>(() => preview.Validate(cancellationToken: new CancellationToken(true)));
        await using (var document = asynchronous ? await preview.ValidateAsync(cancellationToken: token) : preview.Validate(cancellationToken: token))
        {
            Assert.Equal(preview.PageCount, document.PageCount);
            for (var i = 0; i < preview.PageCount; i++)
                Assert.Equal(preview.GetPageInfo(i).MediaBox, document.GetPageInfo(i, token).MediaBox);
            Assert.Throws<InvalidOperationException>(() => preview.Validate(cancellationToken: token));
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
        var preview = asynchronous ? await PdfDocument.OpenPreviewAsync(source, new(), token)
            : PdfDocument.OpenPreview(source, new(), token);
        Assert.Equal(2, preview.PageCount);
        var error = asynchronous ? await Assert.ThrowsAsync<PdfException>(() => preview.ValidateAsync(cancellationToken: token))
            : Assert.Throws<PdfException>(() => preview.Validate(cancellationToken: token));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Throws<InvalidOperationException>(() => preview.Validate(cancellationToken: token));
        source.Position = 0;
        var strict = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(source, cancellationToken: token))
            : Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: token));
        Assert.Equal(strict.Code, error.Code);
        Assert.Equal(strict.FeatureId, error.FeatureId);
        Assert.True(source.CanRead);
    }

    [Fact]
    public async Task FileBackedTextExtractionStillRejectsBrokenJpegFraming()
    {
        var token = TestContext.Current.CancellationToken;
        byte[] data = await File.ReadAllBytesAsync(Fixture("mupdf-default-images.pdf"), token);
        int end = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Assert.True(end >= 0);
        data[end] = 0;
        string path = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(path, data, token);
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous);
            using var scalar = new AsyncSource(data);
            using var fileReader = await PdfDocument.OpenLazyAsync(file, cancellationToken: token);
            using var scalarReader = await PdfDocument.OpenLazyAsync(scalar, cancellationToken: token);
            var expected = await Assert.ThrowsAsync<PdfException>(
                () => scalarReader.GetPageTextAsync(0, cancellationToken: token));
            var actual = await Assert.ThrowsAsync<PdfException>(
                () => fileReader.GetPageTextAsync(0, cancellationToken: token));
            Assert.Equal("MalformedInput", actual.Code);
            Assert.Equal(expected.FeatureId, actual.FeatureId);
            Assert.Equal(expected.SourceOffset, actual.SourceOffset);
            Assert.True(file.CanRead);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PageLimitAndBrokenIndexAreRejectedImmediately(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = File.OpenRead(Fixture("mupdf-default-images.pdf"));
        var options = new PdfOpenOptions { MaxPages = 1 };
        var error = asynchronous ? await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenPreviewAsync(source, options, token))
            : Assert.Throws<PdfException>(() => PdfDocument.OpenPreview(source, options, token));
        Assert.Equal("MaxPages", error.LimitName);
        await using var broken = File.OpenRead(Fixture("wrong-startxref.pdf"));
        if (asynchronous) await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenPreviewAsync(broken, new(), token));
        else Assert.Throws<PdfException>(() => PdfDocument.OpenPreview(broken, new(), token));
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
            var expected = Assert.Throws<PdfException>(() => PdfDocument.OpenPreview(scalar, options, token));
            var actual = Assert.Throws<PdfException>(() => PdfDocument.OpenPreview(buffered, options, token));
            Assert.Equal("MaxWorkPerOperation", expected.LimitName);
            Assert.Equal(expected.LimitName, actual.LimitName);
            Assert.Equal(expected.SourceOffset, actual.SourceOffset);
            var fast = Assert.Throws<PdfException>(() => PdfDocument.OpenPreview(file, options, token));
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
            var preview = PdfDocument.OpenPreview(file, new(), token);
            Assert.Equal(1, preview.PageCount);
            using var full = preview.Validate(cancellationToken: token);
            Assert.Equal(full.GetPageInfo(0, token).MediaBox, preview.GetPageInfo(0).MediaBox);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreviewRequiresACallerOwnedSeekableSourceAtZero(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream();
        using var nonSeekable = new NonSeekable();
        async Task Check(Stream stream, PdfOpenOptions? options, string parameter)
        {
            var error = asynchronous
                ? await Assert.ThrowsAsync<ArgumentException>(() => PdfDocument.OpenPreviewAsync(stream, options, token))
                : Assert.Throws<ArgumentException>(() => PdfDocument.OpenPreview(stream, options, token));
            Assert.Equal(parameter, error.ParamName);
            Assert.True(stream.CanRead);
        }

        await Check(source, new() { LeaveOpen = false }, "options");
        await Check(nonSeekable, null, "source");
        source.Position = 1;
        await Check(source, null, "source");
    }

    [Fact]
    public async Task AsyncPreviewAndValidationUseAsyncReadsAndPreserveCancellation()
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Fixture("blank-letter.pdf"), token);
        using var source = new AsyncSource(bytes);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            PdfDocument.OpenPreviewAsync(source, cancellationToken: cancelled.Token));
        Assert.Equal(0, source.Reads);
        var preview = await PdfDocument.OpenPreviewAsync(source, cancellationToken: token);
        var reads = source.Reads;
        Assert.True(reads > 0);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            preview.ValidateAsync(cancellationToken: cancelled.Token));
        Assert.Equal(reads, source.Reads);
        await using var document = await preview.ValidateAsync(cancellationToken: token);
        Assert.True(source.Reads > reads);
        Assert.Equal(document.GetPageInfo(0, token).MediaBox, preview.GetPageInfo(0).MediaBox);
    }

    [Fact]
    public async Task FailedValidationDoesNotAllowASecondAttempt()
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Fixture("blank-letter.pdf"), token);
        using var source = new AsyncSource(bytes);
        var preview = await PdfDocument.OpenPreviewAsync(source, cancellationToken: token);
        source.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => preview.ValidateAsync(cancellationToken: token));
        Assert.Throws<InvalidOperationException>(() => preview.Validate(cancellationToken: token));
        Assert.True(source.CanRead);
        Assert.Equal(1, preview.PageCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PromotionReusesOriginalLimitsBeforeRewinding(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(await File.ReadAllBytesAsync(Fixture("blank-letter.pdf"), token));
        var options = new PdfOpenOptions { MaxPasswordCodeUnits = 1 };
        var preview = asynchronous ? await PdfDocument.OpenPreviewAsync(source, options, token)
            : PdfDocument.OpenPreview(source, options, token);
        source.Position = source.Length;
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => preview.ValidateAsync("ab".AsMemory(), token))
            : Assert.Throws<PdfException>(() => preview.Validate("ab".AsMemory(), token));
        Assert.Equal("MaxPasswordCodeUnits", error.LimitName);
        Assert.Equal(source.Length, source.Position);
    }

    [Fact]
    public async Task ConcurrentValidationCannotRewindAnActiveRead()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new AsyncSource(await File.ReadAllBytesAsync(Fixture("blank-letter.pdf"), token));
        var preview = await PdfDocument.OpenPreviewAsync(source, cancellationToken: token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.Pause = reading;
        var operation = preview.ValidateAsync(cancellationToken: stop.Token);
        await reading.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.Throws<InvalidOperationException>(() => preview.Validate(cancellationToken: token));
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        Assert.True(source.CanRead);
        Assert.Throws<InvalidOperationException>(() => preview.Validate(cancellationToken: token));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LazyLookupSkipsDamagedLeavesAndValidationRevisitsThem(bool asynchronous, bool nested)
    {
        var token = TestContext.Current.CancellationToken;
        var data = PageTree(nested, damaged: true);
        using MemoryStream source = asynchronous ? new AsyncSource(data) : new MemoryStream(data);
        using var lazy = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        Assert.Equal(500, lazy.PageCount);
        var page = asynchronous ? await lazy.GetPageInfoAsync(499, token) : lazy.GetPageInfo(499, token);
        Assert.Equal(999, page.MediaBox.Right);
        Assert.Equal(nested ? 270 : 90, page.Rotation);
        var reads = (source as AsyncSource)?.Reads;
        var repeat = asynchronous ? await lazy.GetPageInfoAsync(499, token) : lazy.GetPageInfo(499, token);
        Assert.Same(page, repeat);
        Assert.Equal(reads, (source as AsyncSource)?.Reads);
        if (asynchronous)
            await Assert.ThrowsAsync<PdfException>(() => lazy.ValidateAsync(cancellationToken: token));
        else Assert.Throws<PdfException>(() => lazy.Validate(cancellationToken: token));
        Assert.True(source.CanRead);
        Assert.Throws<ObjectDisposedException>(() => lazy.Validate(cancellationToken: token));
    }

    [Fact]
    public async Task LazyAsyncReadsOnlyRequestedGeometryAndPromotesOnce()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new AsyncSource(PageTree(nested: true));
        using var lazy = await PdfDocument.OpenLazyAsync(source, cancellationToken: token);
        var initial = source.Reads;
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => lazy.GetPageInfoAsync(500, token).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lazy.GetPageInfoAsync(0, new CancellationToken(true)).AsTask());
        Assert.Throws<InvalidOperationException>(() => lazy.GetPageInfo(0, token));
        Assert.Equal(initial, source.Reads);
        var last = await lazy.GetPageInfoAsync(499, token);
        Assert.InRange(source.Reads - initial, 1, 5);
        var first = await lazy.GetPageInfoAsync(0, token);
        initial = source.Reads;
        Assert.Equal(last, await lazy.GetPageInfoAsync(499, token));
        Assert.Equal(initial, source.Reads);
        await using var full = await lazy.ValidateAsync(cancellationToken: token);
        Assert.Equal(first.MediaBox, full.GetPageInfo(0, token).MediaBox);
        Assert.Equal(last.MediaBox, full.GetPageInfo(499, token).MediaBox);
        Assert.Throws<ObjectDisposedException>(() => lazy.Validate(cancellationToken: token));
    }

    [Fact]
    public async Task LazyLookupCancellationRetiresParserAndLeavesSourceOpen()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new AsyncSource(PageTree(nested: false));
        using var lazy = await PdfDocument.OpenLazyAsync(source, cancellationToken: token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        source.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = lazy.GetPageInfoAsync(250, stop.Token).AsTask();
        await source.Pause.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.Throws<InvalidOperationException>(() => lazy.Validate(cancellationToken: token));
        Assert.Throws<InvalidOperationException>(() => lazy.Dispose());
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.True(source.CanRead);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => lazy.GetPageInfoAsync(1, token).AsTask());
    }

    [Fact]
    public void LazyOpenHonorsDeclaredLimitAndDefersMalformedLeaf()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(PageTree(false, damaged: true));
        var error = Assert.Throws<PdfException>(() => PdfDocument.OpenLazy(source, new() { MaxPages = 499 }, token));
        Assert.Equal("MaxPages", error.LimitName);
        source.Position = 0;
        using var lazy = PdfDocument.OpenLazy(source, cancellationToken: token);
        Assert.Throws<ArgumentOutOfRangeException>(() => lazy.GetPageInfo(-1, token));
        Assert.Throws<PdfException>(() => lazy.GetPageInfo(0, token));
        Assert.Throws<ObjectDisposedException>(() => lazy.GetPageInfo(1, token));
        Assert.True(source.CanRead);
    }

    private static byte[] PageTree(bool nested, bool damaged = false)
    {
        var text = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        void ObjectBody(string body)
        {
            offsets.Add(text.Length);
            text.Append(FormattableString.Invariant($"{offsets.Count} 0 obj\n<< {body} >>\nendobj\n"));
        }
        static string Kids(int first, int count) => string.Join(" ", Enumerable.Range(first, count)
            .Select(i => FormattableString.Invariant($"{i} 0 R")));
        ObjectBody("/Type /Catalog /Pages 2 0 R");
        int branches = nested ? 20 : 0;
        ObjectBody($"/Type /Pages /Rotate 90 /Count 500 /Kids [{Kids(3, nested ? branches : 500)}]");
        for (int i = 0; i < branches; i++)
            ObjectBody($"/Type /Pages /Parent 2 0 R /Rotate -90 /Count 25 /Kids [{Kids(3 + branches + i * 25, 25)}]");
        for (int i = 0; i < 500; i++)
        {
            int right = damaged && i == 0 ? 0 : 500 + i;
            ObjectBody(FormattableString.Invariant($"/Type /Page /Parent {(nested ? 3 + i / 25 : 2)} 0 R /MediaBox [0 0 {right} 792]"));
        }
        int start = text.Length;
        text.Append(FormattableString.Invariant($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n"));
        foreach (int offset in offsets) text.Append(FormattableString.Invariant($"{offset:D10} 00000 n \n"));
        text.Append(FormattableString.Invariant($"trailer\n<< /Root 1 0 R /Size {offsets.Count + 1} >>\nstartxref\n{start}\n%%EOF\n"));
        return System.Text.Encoding.ASCII.GetBytes(text.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LazyContentMatchesStrictTextAndPixelsWithoutReadingTheWholeFile(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var data = ContentFixture.Create(Fixture("I12/simple-truetype-basic.pdf"), 500);
        using var original = new MemoryStream(data);
        using var strict = PdfDocument.Open(original, cancellationToken: token);
        var expected = strict.GetPageText(499, cancellationToken: token);
        var options = new PdfRenderOptions { Dpi = 72 };
        using var pixels = PdfRasterizer.Render(strict, 498, options, token);
        using MemoryStream source = asynchronous ? new AsyncSource(data) : new MemoryStream(data);
        using var lazy = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        var text = asynchronous ? await lazy.GetPageTextAsync(499, cancellationToken: token)
            : lazy.GetPageText(499, cancellationToken: token);
        Assert.Equal("H A!", text.Text);
        Assert.Equal(expected.Glyphs.ToArray(), text.Glyphs.ToArray());
        using var result = asynchronous ? await PdfRasterizer.RenderLazyAsync(lazy, 498, options, token)
            : PdfRasterizer.RenderLazy(lazy, 498, options, token);
        Assert.Equal(498, result.SourcePageIndex);
        Assert.Equal(pixels.Width, result.Width);
        Assert.Equal(pixels.Height, result.Height);
        var before = new byte[pixels.Stride * pixels.Height];
        var after = new byte[result.Stride * result.Height];
        pixels.CopyPixels(before);
        result.CopyPixels(after);
        Assert.Equal(before, after);
        Assert.NotEqual(255, after[100 * result.Stride + 60]);
        if (source is AsyncSource meter) Assert.InRange(meter.Reads, 1, 20);
        using var validated = asynchronous ? await lazy.ValidateAsync(cancellationToken: token)
            : lazy.Validate(cancellationToken: token);
        Assert.Equal(500, validated.PageCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DamagedUnselectedContentIsDeferredUntilValidation(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        var data = ContentFixture.Create(Fixture("I12/simple-truetype-basic.pdf"), 10, damageFirst: true);
        using MemoryStream source = asynchronous ? new AsyncSource(data) : new MemoryStream(data);
        using var lazy = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        var text = asynchronous ? await lazy.GetPageTextAsync(9, cancellationToken: token)
            : lazy.GetPageText(9, cancellationToken: token);
        Assert.Equal("H A!", text.Text);
        using var image = asynchronous ? await PdfRasterizer.RenderLazyAsync(lazy, 8, cancellationToken: token)
            : PdfRasterizer.RenderLazy(lazy, 8, cancellationToken: token);
        Assert.Equal(8, image.SourcePageIndex);
        if (asynchronous)
        {
            await Assert.ThrowsAsync<PdfException>(() => lazy.GetPageTextAsync(0, cancellationToken: token));
            await Assert.ThrowsAsync<PdfException>(() => lazy.ValidateAsync(cancellationToken: token));
        }
        else
        {
            Assert.Throws<PdfException>(() => lazy.GetPageText(0, cancellationToken: token));
            Assert.Throws<PdfException>(() => lazy.Validate(cancellationToken: token));
        }
        Assert.True(source.CanRead);
    }

    [Fact]
    public async Task BufferedFontExtractionMatchesScalarWorkBoundary()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        await using var fontSource = File.OpenRead(Fixture("ABeeZee-Regular.ttf"));
        var font = await builder.EmbedTrueTypeFontAsync(fontSource,
            new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.AddPage(PdfPageSize.Letter).DrawText(font, "Buffered font", 20, 50, 12, token);
        using var output = new MemoryStream();
        await builder.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true }, token);
        byte[] data = output.ToArray();

        async Task<(PdfPageText? Text, PdfException? Refusal)> ReadAsync(bool buffered, long work)
        {
            using MemoryStream source = buffered ? new MemoryStream(data) : new AsyncSource(data);
            return await ExtractAsync(source, work);
        }

        async Task<(PdfPageText? Text, PdfException? Refusal)> ExtractAsync(Stream source, long work)
        {
            source.Position = 0;
            using var reader = await PdfDocument.OpenLazyAsync(source,
                new PdfOpenOptions { MaxWorkPerOperation = work }, token);
            try
            {
                return (await reader.GetPageTextAsync(0, cancellationToken: token), null);
            }
            catch (PdfException error) when (error.LimitName == "MaxWorkPerOperation")
            {
                return (null, error);
            }
        }

        long low = 20_000;
        long high = 2_000_000;
        Assert.NotNull((await ReadAsync(buffered: false, low)).Refusal);
        Assert.NotNull((await ReadAsync(buffered: false, high)).Text);
        while (high - low > 1)
        {
            long mid = (low + high) / 2;
            if ((await ReadAsync(buffered: false, mid)).Text is null)
                low = mid;
            else
                high = mid;
        }

        var expected = Assert.IsType<PdfException>((await ReadAsync(buffered: false, low)).Refusal);
        var actual = Assert.IsType<PdfException>((await ReadAsync(buffered: true, low)).Refusal);
        Assert.Equal(expected.Code, actual.Code);
        Assert.Equal(expected.LimitName, actual.LimitName);
        Assert.Equal(expected.SourceOffset, actual.SourceOffset);

        var scalar = Assert.IsType<PdfPageText>((await ReadAsync(buffered: false, high)).Text);
        var batched = Assert.IsType<PdfPageText>((await ReadAsync(buffered: true, high)).Text);
        Assert.Equal(scalar.Text, batched.Text);
        Assert.Equal(scalar.Glyphs.ToArray(), batched.Glyphs.ToArray());

        // Only an ordinary file takes the batched font validation path.
        await using var file = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        await file.WriteAsync(data, token);
        await file.FlushAsync(token);
        var refusal = Assert.IsType<PdfException>((await ExtractAsync(file, low)).Refusal);
        Assert.Equal(expected.Code, refusal.Code);
        Assert.Equal(expected.LimitName, refusal.LimitName);
        Assert.Equal(expected.SourceOffset, refusal.SourceOffset);
        var extracted = Assert.IsType<PdfPageText>((await ExtractAsync(file, high)).Text);
        Assert.Equal(scalar.Text, extracted.Text);
        Assert.Equal(scalar.Glyphs.ToArray(), extracted.Glyphs.ToArray());
    }

    [Fact]
    public async Task LazyContentHonorsOperationLimitsAndCancellation()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = new AsyncSource(ContentFixture.Create(Fixture("I12/simple-truetype-basic.pdf"), 10));
        using var lazy = await PdfDocument.OpenLazyAsync(source, cancellationToken: token);
        Assert.Throws<InvalidOperationException>(() => lazy.GetPageText(0, cancellationToken: token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => PdfRasterizer.RenderLazyAsync(lazy, 10, cancellationToken: token));
        var textLimit = await Assert.ThrowsAsync<PdfException>(() => lazy.GetPageTextAsync(9, new() { MaxGlyphs = 1 }, token));
        Assert.Equal("MaxGlyphs", textLimit.LimitName);
        var imageLimit = await Assert.ThrowsAsync<PdfException>(() => PdfRasterizer.RenderLazyAsync(lazy, 8,
            new() { Limits = new() { MaxPixels = 10 } }, token));
        Assert.Equal("MaxPixels", imageLimit.LimitName);
        await lazy.GetPageInfoAsync(9, token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        source.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = lazy.GetPageTextAsync(9, cancellationToken: stop.Token);
        await source.Pause.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.Throws<InvalidOperationException>(() => lazy.Dispose());
        Assert.Throws<InvalidOperationException>(() => lazy.Validate(cancellationToken: token));
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        source.Pause = null;
        Assert.Equal("H A!", (await lazy.GetPageTextAsync(9, cancellationToken: token)).Text);
    }

    [Fact]
    public async Task TaggedContentRequiresExplicitValidation()
    {
        var token = TestContext.Current.CancellationToken;
        using var source = File.OpenRead(Fixture("I66/structure-idtree-valid-control.pdf"));
        using var lazy = await PdfDocument.OpenLazyAsync(source, cancellationToken: token);
        var error = await Assert.ThrowsAsync<PdfException>(() => lazy.GetPageTextAsync(0, cancellationToken: token));
        Assert.Equal("UnsupportedFeature", error.Code);
        await Assert.ThrowsAsync<PdfException>(() => PdfRasterizer.RenderLazyAsync(lazy, 0, cancellationToken: token));
        using var full = await lazy.ValidateAsync(cancellationToken: token);
        Assert.Equal(1, full.PageCount);
        await full.GetPageTextAsync(0, cancellationToken: token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmbeddedTrueTypeTextProducesTheSameInkOnTheSelectedPage(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        using var fontData = File.OpenRead(Fixture("ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontData, new() { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.AddPage(new PdfPageSize(120, 120));
        var page = builder.AddPage(new PdfPageSize(120, 120));
        page.DrawText(font, "Hello", 10, 60, 18, token);
        using var original = new MemoryStream();
        builder.Save(original, cancellationToken: token);
        original.Position = 0;
        using var strict = PdfDocument.Open(original, cancellationToken: token);
        var options = new PdfRenderOptions { Dpi = 72 };
        using var expected = PdfRasterizer.Render(strict, 1, options, token);
        using MemoryStream source = asynchronous ? new AsyncSource(original.ToArray()) : new MemoryStream(original.ToArray());
        using var lazy = asynchronous ? await PdfDocument.OpenLazyAsync(source, cancellationToken: token)
            : PdfDocument.OpenLazy(source, cancellationToken: token);
        using var rendered = asynchronous ? await PdfRasterizer.RenderLazyAsync(lazy, 1, options, token)
            : PdfRasterizer.RenderLazy(lazy, 1, options, token);
        var pixels = new byte[rendered.Stride * rendered.Height];
        var reference = new byte[expected.Stride * expected.Height];
        rendered.CopyPixels(pixels);
        expected.CopyPixels(reference);
        Assert.Contains(pixels, value => value < 255);
        Assert.Equal(reference, pixels);
        var text = asynchronous ? await lazy.GetPageTextAsync(1, cancellationToken: token)
            : lazy.GetPageText(1, cancellationToken: token);
        Assert.Equal("Hello", text.Text);
    }

    private sealed class NonSeekable : MemoryStream
    {
        public override bool CanSeek => false;
    }

    private sealed class AsyncSource(byte[] data) : MemoryStream(data, 0, data.Length, writable: false, publiclyVisible: true)
    {
        public int Reads { get; private set; }
        public bool Fail { get; set; }
        public TaskCompletionSource? Pause { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException();
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException();
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            if (Pause is { } pause)
            {
                pause.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            if (Fail) throw new IOException("Read failed.");
            Reads++;
            int count = Math.Min(buffer.Length, (int)(Length - Position));
            GetBuffer().AsMemory((int)Position, count).CopyTo(buffer);
            Position += count;
            return count;
        }
    }

    private sealed class CustomSource(byte[] data) : MemoryStream(data);
}
