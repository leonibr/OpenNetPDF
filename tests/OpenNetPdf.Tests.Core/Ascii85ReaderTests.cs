using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class Ascii85ReaderTests
{
    [Theory]
    [InlineData("ascii85-parameters-null", "")]
    [InlineData("ascii85-parameters-number", "MalformedInput")]
    [InlineData("ascii85-parameters-dictionary", "UnsupportedFeature")]
    public void NullAsciiParametersAreAbsentButWrongOrNonselectedParametersRefuse(string fixture, string code)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        if (code.Length == 0)
        {
            using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
            Assert.Equal(1, document.PageCount);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal(code, error.Code); Assert.Equal(code == "MalformedInput" ? "PDF-001" : "PDF-002", error.FeatureId);
        }
    }
    [Fact]
    public void LifetimeLimitIncludesPreviouslyCompletedSeparateAscii85Streams()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ascii85-two-pages.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(2, oracle.NumberOfPages); Assert.Single(oracle.GetPage(1).Paths!); Assert.Single(oracle.GetPage(2).Paths!);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 72 }, TestContext.Current.CancellationToken);
        Assert.Equal(2, document.PageCount);
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions
        { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 71 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        Assert.Equal(504L, error.SourceOffset); // independently authored second stream's encoded origin.
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessfulAscii85OwnerHonorsOriginalSourceLifetime(bool leaveOpen)
    {
        var source = new ObservedSource(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ascii85-square.pdf")), () => { });
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }
    [Fact]
    public void Ascii85SourceInvalidDataKeepsIdentityOverThrowingCleanup()
    {
        var primary = new InvalidDataException("controlled ASCII85 input");
        var source = LongSource(() => throw primary, true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Same(primary, error); Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }
    [Fact]
    public void Ascii85MidInputCancellationPreservesExactTokenAndCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var source = LongSource(cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired); Assert.Equal(cancellation.Token, error.CancellationToken); Assert.Equal(1, source.DisposeCalls);
    }
    [Fact]
    public void Ascii85FiniteWorkRefusalOccursAfterEncodedInputWasReached()
    {
        var source = LongSource(() => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxWorkPerOperation = 60000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Equal("MaxWorkPerOperation", error.LimitName); Assert.Equal(1, source.DisposeCalls);
    }
    private static ObservedSource LongSource(Action action, bool failCleanup = false)
        => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ascii85-long-comment.pdf")), action, failCleanup);
    private sealed class ObservedSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (!Fired && origin == SeekOrigin.Begin && offset == 4096) { Fired = true; action(); }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled ASCII85 cleanup");
        }
    }
    [Theory]
    [InlineData("ascii85-z-inside", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-final-one", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-overflow", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-missing-marker", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-lone-tilde", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-invalid-y", "MalformedInput", "PDF-001")]
    [InlineData("ascii85-trailing-nonwhite", "UnsupportedFeature", "PDF-002")]
    public void InvalidTupleOrTerminalIsRefusedWithoutOracleTolerance(string fixture, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId);
    }
    [Theory]
    [InlineData("ascii85-whitespace", 36, 1)]
    [InlineData("ascii85-max-tuple", 48, 1)]
    [InlineData("ascii85-empty", 0, 0)]
    public void WorkedBoundaryTuplesAndAllPdfWhitespaceRemainValid(string fixture, int decodedBytes, int paths)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = Math.Max(1, decodedBytes), MaxLifetimeContentBytes = Math.Max(1, decodedBytes), MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        if (decodedBytes != 0)
        {
            using var operatorLimited = new MemoryStream(bytes, writable: false);
            var operation = Assert.Throws<PdfException>(() => PdfDocument.Open(operatorLimited,
                new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
            Assert.Equal("MaxContentOperatorsPerPage", operation.LimitName);
        }
        // Tolerant oracle is intentionally not used for expanded whitespace.
        if (fixture == "ascii85-max-tuple")
        {
            using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
            Assert.Equal(paths, oracle.GetPage(1).Paths!.Count);
            var start = System.Text.Encoding.ASCII.GetString(bytes).IndexOf("stream\n", StringComparison.Ordinal) + 7;
            var end = Array.IndexOf(bytes, (byte)'~', start) + 2;
            var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>());
            var decoded = new UglyToad.PdfPig.Filters.Ascii85Filter().Decode(bytes.AsMemory(start, end - start), dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
            var expected = new byte[] { (byte)'%', (byte)'a', (byte)'b', (byte)'c', 255, 255, 255, 255 }
                .Concat("\n   10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8.ToArray()).ToArray();
            Assert.Equal(expected, decoded.ToArray());
            using var limited = new MemoryStream(bytes, writable: false);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
                new PdfOpenOptions { MaxContentBytesPerStream = 47 }, TestContext.Current.CancellationToken));
            Assert.Equal("MaxContentBytesPerStream", error.LimitName);
        }
    }
    [Theory]
    [InlineData("ascii85-partial-one", " ")]
    [InlineData("ascii85-partial-two", "\t\n")]
    [InlineData("ascii85-partial-three", "\0\r ")]
    public void FinalPartialGroupsEmitOnlyDeclaredOneTwoOrThreeBytes(string fixture, string suffix)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var start = System.Text.Encoding.ASCII.GetString(bytes).IndexOf("stream\n", StringComparison.Ordinal) + 7;
        var end = Array.IndexOf(bytes, (byte)'~', start) + 2;
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>());
        var decoded = new UglyToad.PdfPig.Filters.Ascii85Filter().Decode(bytes.AsMemory(start, end - start), dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
        Assert.Equal(System.Text.Encoding.ASCII.GetBytes("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n" + suffix), decoded.ToArray());
        var length = 36 + suffix.Length;
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = length, MaxLifetimeContentBytes = length, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var lifetime in new[] { false, true })
        {
            using var limited = new MemoryStream(bytes, writable: false);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions
            { MaxContentBytesPerStream = lifetime ? length : length - 1, MaxLifetimeContentBytes = lifetime ? length - 1 : length }, TestContext.Current.CancellationToken));
            Assert.Equal(lifetime ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", error.LimitName);
        }
    }
    [Theory]
    [InlineData("ascii85-z-prefix")]
    [InlineData("ascii85-full-zero-prefix")]
    public void ZeroPrefixAddsFourAdmittedBytesBeforeRequiredSquare(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 40, MaxLifetimeContentBytes = 40, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var lifetime in new[] { false, true })
        {
            using var limited = new MemoryStream(bytes, writable: false);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions
            { MaxContentBytesPerStream = lifetime ? 40 : 39, MaxLifetimeContentBytes = lifetime ? 39 : 40 }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal(lifetime ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", error.LimitName);
        }
    }
    [Fact]
    public void IndependentNonzeroAscii85SquareReopensWithSixRequiredOperators()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ascii85-square.pdf"));
        var start = System.Text.Encoding.ASCII.GetString(bytes).IndexOf("stream\n", StringComparison.Ordinal) + 7;
        var end = Array.IndexOf(bytes, (byte)'~', start) + 2;
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>());
        var decoded = new UglyToad.PdfPig.Filters.Ascii85Filter().Decode(bytes.AsMemory(start, end - start), dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
        Assert.Equal("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8.ToArray(), decoded.ToArray());
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths!);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }
}
