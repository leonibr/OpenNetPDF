using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class AsciiHexReaderTests
{
    [Fact]
    public void NativeFreeAsciiStageFitsWithoutAFlateCodecReservation()
    {
        // Retain the65536 parser allowance plus32768 default operand storage,
        // a4096 decoded-token adapter and8192 for retained tokens/numeric values.
        // The square has14 short tokens and8 numbers; this allowance remains
        // smaller than the additional61440 bytes required by a native codec.
        const long maximum = 65_536 + 32_768 + 4_096 + 8_192;
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "asciihex-square.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxAccountedStorageBytes = maximum }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var compressed = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(compressed,
            new PdfOpenOptions { MaxAccountedStorageBytes = maximum }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessfulAsciiDecodeHonorsCallerSourceOwnership(bool leaveOpen)
    {
        var source = new ObservedSource(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "asciihex-square.pdf")), () => { });
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    [Fact]
    public void EncodedInputInvalidDataKeepsOriginalIdentityOverThrowingCleanup()
    {
        var primary = new InvalidDataException("controlled ASCII input");
        var source = LongSource(() => throw primary, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Same(primary, error); Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void CancellationDuringEncodedAsciiInputPreservesExactTokenAndCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var source = LongSource(cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired); Assert.Equal(cancellation.Token, error.CancellationToken); Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void AsciiDeadlineIsObservedCooperativelyAfterCallerReadBoundary()
    {
        var source = LongSource(() => Thread.Sleep(1100));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { Deadline = TimeSpan.FromSeconds(1), LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Equal("Deadline", error.LimitName); Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void FiniteWorkRefusesWithinEncodedCommentWithoutForwardingSuccess()
    {
        var source = LongSource(() => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxWorkPerOperation = 30000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Equal("MaxWorkPerOperation", error.LimitName); Assert.Equal(1, source.DisposeCalls);
    }

    private static ObservedSource LongSource(Action action, bool failCleanup = false)
        => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "asciihex-long-comment.pdf")), action, failCleanup);
    private sealed class ObservedSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            // Physical block4096 is strictly inside this fixed ASCII payload;
            // its dictionary, trailer and xref are outside that block.
            if (!Fired && origin == SeekOrigin.Begin && offset == 4096) { Fired = true; action(); }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled ASCII cleanup");
        }
    }
    [Theory]
    [InlineData("asciihex-invalid-digit", "MalformedInput", "PDF-001")]
    [InlineData("asciihex-missing-marker", "MalformedInput", "PDF-001")]
    [InlineData("asciihex-trailing-nonwhite", "UnsupportedFeature", "PDF-002")]
    [InlineData("asciihex-parameters-dictionary", "UnsupportedFeature", "PDF-002")]
    public void CorruptGrammarAndUnselectedShapesKeepExactFailureClasses(string fixture, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal("Open", error.Operation);
    }
    [Theory]
    [InlineData("asciihex-filter-number")]
    [InlineData("asciihex-parameters-number")]
    public void WrongKnownDeclarationTypesAreMalformed(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId);
    }
    [Theory]
    [InlineData("asciihex-whitespace", 36)]
    [InlineData("asciihex-odd-zero", 37)]
    public void WhitespaceCaseAndOddPaddingRespectExactDecodedByteAdmission(string fixture, int decodedBytes)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths!);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = decodedBytes, MaxLifetimeContentBytes = decodedBytes, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var lifetime in new[] { false, true })
        {
            using var limited = new MemoryStream(bytes, writable: false);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions
            { MaxContentBytesPerStream = lifetime ? decodedBytes : decodedBytes - 1,
              MaxLifetimeContentBytes = lifetime ? decodedBytes - 1 : decodedBytes }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal(lifetime ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", error.LimitName);
        }
    }
    [Fact]
    public void InvalidChainLimitIsRejectedBeforeCallerSourceOwnershipTransfers()
    {
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "asciihex-square.pdf")));
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxFilterChainLength = 0, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Contains("MaxFilterChainLength", error.ParamName);
        Assert.True(source.CanRead);
    }
    [Fact]
    public void IndependentAsciiHexSquareReopensWithSixRequiredOperators()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "asciihex-square.pdf"));
        var encoded = "3130203130206D0A3330203130206C0A3330203330206C0A3130203330206C0A680A660A>"u8.ToArray();
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>());
        var decoded = new UglyToad.PdfPig.Filters.AsciiHexDecodeFilter().Decode(encoded, dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
        Assert.Equal("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8.ToArray(), decoded.ToArray());
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths!);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        var box = document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox;
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), box);
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }
}
