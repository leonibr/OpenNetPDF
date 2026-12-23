using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class TiffPredictorTests
{
    [Theory]
    [InlineData("two", 2, 144)]
    [InlineData("four", 4, 72)]
    public void PublicIndependentPackedFilterMatchesLiteralAndRenderedReference(string fixture, int depth, int columns)
    {
        var pdf = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"tiff-{fixture}-rectangle.pdf"));
        Assert.InRange(pdf.Length, 1, 1024);
        var marker = System.Text.Encoding.ASCII.GetBytes("stream\n");
        var start = pdf.AsSpan().IndexOf(marker) + marker.Length;
        Assert.True(start >= marker.Length);
        var member = pdf.AsMemory(start, 47); // Stored LEN36 + RFC framing11, independently pinned.
        var parameters = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>
        {
            [UglyToad.PdfPig.Tokens.NameToken.Predictor] = new UglyToad.PdfPig.Tokens.NumericToken(2),
            [UglyToad.PdfPig.Tokens.NameToken.Colors] = new UglyToad.PdfPig.Tokens.NumericToken(1),
            [UglyToad.PdfPig.Tokens.NameToken.BitsPerComponent] = new UglyToad.PdfPig.Tokens.NumericToken(depth),
            [UglyToad.PdfPig.Tokens.NameToken.Columns] = new UglyToad.PdfPig.Tokens.NumericToken(columns)
        });
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>
        {
            [UglyToad.PdfPig.Tokens.NameToken.DecodeParms] = parameters,
            [UglyToad.PdfPig.Tokens.NameToken.Filter] = UglyToad.PdfPig.Tokens.NameToken.FlateDecode
        });
        var decoded = new UglyToad.PdfPig.Filters.FlateFilter().Decode(member, dictionary,
            UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
        var expected = System.Text.Encoding.ASCII.GetBytes("10 10 m\n90 10 l\n90 90 l\n10 90 l\nh\nf\n");
        Assert.Equal(expected, decoded.ToArray());
        Assert.Equal("B0D0E32813CCFCC5E1B5104BC9633D91D37738D548D17C4325E5962C364D0FBE",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(decoded.Span)));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent ?? throw new DirectoryNotFoundException();
        var reference = File.ReadAllBytes(Path.Combine(root.FullName, "tests", "fixtures", "reference.pdf"));
        Assert.Equal("601ECFF5F43EDFA8C0614BFD565F682BC7854319112EF9EF396BF6777EEFD2BA",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(reference)));
        var referenceStart = reference.AsSpan().IndexOf(marker) + marker.Length;
        Assert.Equal(expected, reference.AsSpan(referenceStart, 36).ToArray());
        using var oracle = OracleDocument.Open(reference);
        Assert.Equal(100, oracle.GetPage(1).Width); Assert.Equal(100, oracle.GetPage(1).Height);
    }
    [Fact]
    public void CallerInvalidDataRemainsPrimaryOverPredictorAndThrowingCleanup()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiff-long-comment-rectangle.pdf"));
        var primary = new InvalidDataException("controlled TIFF caller input");
        var source = new CallbackSource(bytes, () => throw primary, failCleanup: true);
        var actual = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual); Assert.True(source.Fired); Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, actual.Data["PdfLibrary.CleanupFailed"]);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MidPredictedMemberCancellationPreservesTokenAndSourceOwnership(bool leaveOpen)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiff-long-comment-rectangle.pdf"));
        using var cancellation = new CancellationTokenSource();
        var source = new CallbackSource(bytes, cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = leaveOpen }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken); Assert.True(source.Fired);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    private sealed class CallbackSource(byte[] bytes, Action callback, bool failCleanup = false) : MemoryStream(bytes)
    {
        private int blockVisits;
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (origin == SeekOrigin.Begin && offset == 4096) blockVisits++;
            return base.Seek(offset, origin);
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var returned = base.Read(buffer, offset, count);
            // Qualified current public buffering trace: second refill at fixed
            // literal block4096 lies in the encoded member, not header/trailer.
            if (blockVisits == 2 && !Fired) { Fired = true; callback(); }
            return returned;
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled TIFF cleanup");
        }
    }
    [Fact]
    public void CompletedEmptyPredictedMemberHasZeroRows()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiff-empty-rectangle.pdf"));
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 1, MaxLifetimeContentBytes = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Theory]
    [InlineData("colors-zero", "MalformedInput", "PDF-001", null)]
    [InlineData("truncated-codec", "MalformedInput", "PDF-001", null)]
    [InlineData("partial-row", "MalformedInput", "PDF-001", null)]
    [InlineData("wrong-predictor-type", "MalformedInput", "PDF-001", null)]
    [InlineData("plain-with-columns", "UnsupportedFeature", "PDF-002", null)]
    [InlineData("unimplemented", "UnsupportedFeature", "PDF-002", null)]
    [InlineData("unknown-key", "UnsupportedFeature", "PDF-002", null)]
    [InlineData("huge-colors", "ResourceLimitExceeded", "PDF-080", "MaxPredictorRowBytes")]
    [InlineData("huge-columns", "ResourceLimitExceeded", "PDF-080", "MaxPredictorRowBytes")]
    [InlineData("predictor-negative", "MalformedInput", "PDF-001", null)]
    [InlineData("predictor-zero", "MalformedInput", "PDF-001", null)]
    [InlineData("colors-boolean", "MalformedInput", "PDF-001", null)]
    [InlineData("bits-three", "MalformedInput", "PDF-001", null)]
    [InlineData("columns-negative", "MalformedInput", "PDF-001", null)]
    public void InvalidPredictionDeclarationsHaveExplicitPublicClassification(string fixture, string code, string feature, string? limit)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"tiff-{fixture}-rectangle.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.Equal(limit, error.LimitName);
    }
    [Fact]
    public void InvalidRowLimitIsRejectedBeforeOwnershipTransfer()
    {
        using var source = OpenRectangle();
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxPredictorRowBytes = 0, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.CanRead);
    }
    [Fact]
    public void PredictorWorkspaceIsAdditionalToCodecReservation()
    {
        using var source = OpenRectangle();
        Limit(source, new PdfOpenOptions { MaxAccountedStorageBytes = 61_440 }, "MaxAccountedStorageBytes");
        using var generous = OpenRectangle();
        using var reader = PdfDocument.Open(generous, new PdfOpenOptions { MaxAccountedStorageBytes = 1_048_576 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
    }
    [Fact]
    public void DistinctStagesAdmitThirtySixButLifetimeRequiresSeventyTwo()
    {
        using var source = OpenRectangle();
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 72 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        using var stage = OpenRectangle();
        Limit(stage, new PdfOpenOptions { MaxContentBytesPerStream = 35 }, "MaxContentBytesPerStream");
        using var lifetime = OpenRectangle();
        Limit(lifetime, new PdfOpenOptions { MaxLifetimeContentBytes = 71 }, "MaxLifetimeContentBytes");
    }
    [Fact]
    public void ExactRowBoundAdmitsThirtySixBytesAndOneLessRefuses()
    {
        using var source = OpenRectangle();
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxPredictorRowBytes = 36 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        using var refused = OpenRectangle();
        Limit(refused, new PdfOpenOptions { MaxPredictorRowBytes = 35 }, "MaxPredictorRowBytes");
    }

    private static FileStream OpenRectangle() => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiff-eight-rectangle.pdf"));
    private static void Limit(Stream source, PdfOpenOptions options, string name)
    {
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.Equal(name, error.LimitName);
    }
    [Theory]
    [InlineData("padding-one", "UnsupportedFeature", "PDF-010")]
    [InlineData("padding-four", "UnsupportedFeature", "PDF-010")]
    [InlineData("padding-two", "MalformedInput", "PDF-001")]
    public void UnusedNonzeroPaddingIsPreservedInRequiredOperator(string fixture, string wrongCode, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"tiff-{fixture}-rectangle.pdf"));
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        using var wrong = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"tiff-{fixture}-zero.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(wrong, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(wrongCode, error.Code); Assert.Equal(feature, error.FeatureId);
    }
    [Theory]
    [InlineData("eight")]
    [InlineData("one")]
    [InlineData("row-reset")]
    [InlineData("all-defaults")]
    [InlineData("null-defaults")]
    [InlineData("defaults")]
    [InlineData("colors-six")]
    [InlineData("colors-three")]
    [InlineData("sixteen")]
    [InlineData("four")]
    [InlineData("two")]
    public void IndependentTiffRectangleReconstructsRequiredPublicOperators(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"tiff-{fixture}-rectangle.pdf"));
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(100, oracle.GetPage(1).Width);
        Assert.Equal(100, oracle.GetPage(1).Height);
        using var bounded = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(bounded,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
        Assert.Equal("PDF-080", error.FeatureId);
    }
}
