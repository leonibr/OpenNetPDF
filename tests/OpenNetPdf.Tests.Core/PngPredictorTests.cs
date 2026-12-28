using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class PngPredictorTests
{
    [Fact]
    public void OriginalCallerInvalidDataWinsOverThrowingSourceCleanup()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "png-long-comment-rectangle.pdf"));
        var primary = new InvalidDataException("controlled PNG input");
        var source = new CallbackSource(bytes, () => throw primary, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Same(primary, error); Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallbackCancellationPreservesOriginalTokenAndSourceOwnership(bool leaveOpen)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "png-long-comment-rectangle.pdf"));
        using var cancellation = new CancellationTokenSource();
        var source = new CallbackSource(bytes, cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, cancellation.Token));
        Assert.True(source.Fired); Assert.Equal(cancellation.Token, error.CancellationToken);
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
            // Qualified source-buffer trace: second fixed block4096 refill lies
            // inside the literal tagged member, after header and tail scanning.
            if (blockVisits == 2 && !Fired) { Fired = true; callback(); }
            return returned;
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled PNG cleanup");
        }
    }
    [Fact]
    public void EmptyCompletedMemberDoesNotRequireMissingRowTag()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "png-empty-rectangle.pdf"));
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 1, MaxLifetimeContentBytes = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
    }
    [Theory]
    [InlineData("invalid-tag")]
    [InlineData("partial-row")]
    [InlineData("tag-only")]
    public void InvalidTagAndIncompleteRowsAreMalformed(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-rectangle.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }
    [Theory]
    [InlineData("padding-one", "UnsupportedFeature")]
    [InlineData("padding-four", "UnsupportedFeature")]
    [InlineData("padding-two", "MalformedInput")]
    public void NonzeroPackedPaddingChangesRequiredOperatorIfWronglyCleared(string fixture, string wrongCode)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-rectangle.pdf"));
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        using var changed = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-zero.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(changed, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(wrongCode, error.Code);
    }
    [Theory]
    [InlineData("sub", 37, 73)]
    [InlineData("mixed-15", 42, 78)]
    public void TagsCountInInflatedStageAndLifetimeButNotReconstructedBytes(string fixture, int predicted, int lifetime)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-rectangle.pdf"));
        using var control = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(control, new PdfOpenOptions { MaxContentBytesPerStream = predicted, MaxLifetimeContentBytes = lifetime }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        using var stage = new MemoryStream(bytes);
        var stageError = Assert.Throws<PdfException>(() => PdfDocument.Open(stage,
            new PdfOpenOptions { MaxContentBytesPerStream = predicted - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", stageError.Code); Assert.Equal("MaxContentBytesPerStream", stageError.LimitName);
        using var total = new MemoryStream(bytes);
        var totalError = Assert.Throws<PdfException>(() => PdfDocument.Open(total,
            new PdfOpenOptions { MaxLifetimeContentBytes = lifetime - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", totalError.Code); Assert.Equal("MaxLifetimeContentBytes", totalError.LimitName);
    }
    [Theory]
    [InlineData("paeth-left-tie")]
    [InlineData("paeth-upper-tie")]
    public void TieSelectionPreservesRequiredEndPathOperator(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-rectangle.pdf"));
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).Width);
    }
    [Theory]
    [InlineData("sub")]
    [InlineData("all-defaults")]
    [InlineData("null-defaults")]
    [InlineData("defaults")]
    [InlineData("sub-reset")]
    [InlineData("colors-six")]
    [InlineData("colors-three")]
    [InlineData("sixteen")]
    [InlineData("four")]
    [InlineData("two")]
    [InlineData("one")]
    [InlineData("none")]
    [InlineData("up")]
    [InlineData("average")]
    [InlineData("paeth")]
    [InlineData("mixed-10")]
    [InlineData("mixed-15")]
    [InlineData("mixed-14")]
    [InlineData("mixed-13")]
    [InlineData("mixed-12")]
    [InlineData("mixed-11")]
    public void IndependentTaggedRowReconstructsRequiredPublicOperators(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"png-{fixture}-rectangle.pdf"));
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).Width); Assert.Equal(100, oracle.GetPage(1).Height);
        using var bounded = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(bounded,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
    }
}
