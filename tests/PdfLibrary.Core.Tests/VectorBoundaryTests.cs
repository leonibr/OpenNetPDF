using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class VectorBoundaryTests
{
    [Fact(Timeout = 10_000)]
    public void CancellationDuringKnownContentReadPreservesCallerTokenAndOwnedCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "long-comment.pdf"));
        using var source = new ContentReadBoundary(bytes, () => cancellation.Cancel());
        var error = Assert.ThrowsAny<OperationCanceledException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(source.CallbackObserved); Assert.True(source.DisposedByOwner);
    }

    [Fact(Timeout = 10_000)]
    public void CooperativeDeadlineObservesControlledContentReadDelayAndOwnedCleanup()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "long-comment.pdf"));
        using var source = new ContentReadBoundary(bytes, () =>
        {
            var delay = System.Diagnostics.Stopwatch.StartNew();
            while (delay.Elapsed < TimeSpan.FromMilliseconds(1250)) Thread.Sleep(10);
        });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false, Deadline = TimeSpan.FromSeconds(1) }, TestContext.Current.CancellationToken));
        Assert.True(source.CallbackObserved); Assert.True(source.DisposedByOwner);
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.Equal("Deadline", error.LimitName);
    }

    private sealed class ContentReadBoundary(byte[] bytes, Action callback) : MemoryStream(bytes)
    {
        private long lastSeek = -1;
        internal bool CallbackObserved { get; private set; }
        internal bool DisposedByOwner { get; private set; }
        public override long Seek(long offset, SeekOrigin origin)
        {
            var result = base.Seek(offset, origin); lastSeek = result; return result;
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var result = base.Read(buffer, offset, count);
            // Fixture content spans253..9257; xref starts9274. Block4096 is
            // reached only while scanning this known content, not the tail/header.
            if (!CallbackObserved && lastSeek == 4096) { CallbackObserved = true; callback(); }
            return result;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposedByOwner = true;
            base.Dispose(disposing);
        }
    }

    [Theory]
    [InlineData(13_384, false)]
    [InlineData(21_576, true)]
    public void ThirtyThirdCommandRequiresASecondAdmittedChunk(long maximum, bool accepted)
    {
        // Owner4096 +page584 (record and initial page array) +content512 +one/two8192 command chunks.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = maximum });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        for (var i = 0; i < 32; i++) page.EndPath(TestContext.Current.CancellationToken);
        if (accepted) page.EndPath(TestContext.Current.CancellationToken);
        else
        {
            var error = Assert.Throws<PdfException>(() => page.EndPath(TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("EndPath", error.Operation);
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        }
    }

    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    public void ReaderLifetimeAdmitsIndependentStreamLength(long maximum, bool accepted)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rectangle.pdf"));
        if (accepted)
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = maximum }, TestContext.Current.CancellationToken);
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = maximum }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("Open", error.Operation);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        }
    }

    [Fact]
    public void FailedOutputStillRetainsAdmittedContentLifetimeBytes()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeContentBytes = 2 });
        builder.AddPage(new PdfPageSize(100, 100)).Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        using var failed = new MemoryStream();
        var outputError = Assert.Throws<PdfException>(() => builder.Save(failed, new PdfSaveOptions { MaxOutputBytes = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxOutputBytes", outputError.LimitName);
        Assert.Equal(0, failed.Length);
        using var retry = new MemoryStream();
        var lifetimeError = Assert.Throws<PdfException>(() => builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeContentBytes", lifetimeError.LimitName); Assert.Equal("PDF-080", lifetimeError.FeatureId);
        Assert.Equal(0, retry.Length);
    }

    [Fact]
    public void AtomicClipUsesOneBuilderCommandAndTwoReaderOperators()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxContentCommandsPerPage = 1 });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.Clip(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => page.EndPath(TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentCommandsPerPage", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
        using var output = new MemoryStream(); builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        var bytes = output.ToArray();
        using (var source = new MemoryStream(bytes))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentOperatorsPerPage = 2 }, TestContext.Current.CancellationToken))
            Assert.Equal(1, reader.PageCount);
        using var rejected = new MemoryStream(bytes);
        var operatorError = Assert.Throws<PdfException>(() => PdfDocument.Open(rejected, new PdfOpenOptions { MaxContentOperatorsPerPage = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", operatorError.LimitName); Assert.Equal("PDF-080", operatorError.FeatureId);
    }

    [Fact]
    public void DepthRefusalPreservesOneSavedFrameAndBalancedRecovery()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxGraphicsStateDepth = 1 });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.SaveGraphicsState(TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => page.SaveGraphicsState(TestContext.Current.CancellationToken));
        Assert.Equal("MaxGraphicsStateDepth", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
        page.RestoreGraphicsState(TestContext.Current.CancellationToken);
        using var output = new MemoryStream(); builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("stream\nq\nQ\n", System.Text.Encoding.ASCII.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public void InvalidDepthOptionsAreRejectedBeforeSourceOwnership(int depth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new PdfBuildOptions { MaxGraphicsStateDepth = depth }));
        using var source = new MemoryStream(new byte[] { 1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxGraphicsStateDepth = depth, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.CanRead);
    }

    [Fact]
    public void OwnerGuardRejectsPageAppendDuringSaveBeforeCancelledToken()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        using var output = new CallbackOutput(() => Assert.Throws<InvalidOperationException>(() => page.EndPath(cancellation.Token)));
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(output.CallbackObserved);
        using var source = new MemoryStream(output.ToArray());
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
    }

    private sealed class CallbackOutput(Action callback) : MemoryStream
    {
        internal bool CallbackObserved { get; private set; }
        public override void Write(ReadOnlySpan<byte> bytes)
        {
            if (!CallbackObserved) { CallbackObserved = true; callback(); }
            base.Write(bytes);
        }
    }
    [Fact]
    public void TypedCommandTransferNeedsWorkBeyondMethodAndTwoScalarVisits()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 3 });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var error = Assert.Throws<PdfException>(() => page.MoveTo(10, 10, TestContext.Current.CancellationToken));
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MoveTo", error.Operation);
        Assert.Equal("MaxWorkPerOperation", error.LimitName);
        // Refusal did not start a path: a graphics-state save is still permitted.
        page.SaveGraphicsState(TestContext.Current.CancellationToken);
        page.RestoreGraphicsState(TestContext.Current.CancellationToken);
    }
    [Theory]
    [InlineData(46_928, true)]
    [InlineData(46_927, false)]
    public void CountAndWriterScratchCoexistWithActualFiveEntryOffsetArray(long maximum, bool accepted)
    {
        // Policy units:4096 owner +584 page record/array +128 cleartext snapshot
        // +512 content +8192 chunk +16384 content scratch +16384 writer
        // +32+8*5 offset storage +64+2*256 prepared-document formatter =46928.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = maximum });
        builder.AddPage(new PdfPageSize(100, 100)).Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        if (accepted) Assert.Equal(1, builder.Save(output, cancellationToken: TestContext.Current.CancellationToken).PageCount);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
            Assert.Equal(0, output.Length);
        }
    }

    [Fact]
    public void RepeatedSaveChargesEachTwoByteStreamToLifetimeWithoutResettingCommands()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeContentBytes = 4 });
        builder.AddPage(new PdfPageSize(100, 100)).Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        byte[]? first = null;
        for (var i = 0; i < 2; i++)
        {
            using var output = new MemoryStream();
            builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
            if (first is null) first = output.ToArray(); else Assert.Equal(first, output.ToArray());
        }
        using var rejected = new MemoryStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(rejected, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        Assert.Equal(0, rejected.Length);
    }

    [Fact]
    public void RejectedStateAndArgumentLeaveLiteralPathAndStateUnchanged()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidOperationException>(() => page.RestoreGraphicsState(token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.MoveTo(0.0000001m, 0, token));
        Assert.Throws<InvalidOperationException>(() => page.LineTo(10, 10, token));
        page.MoveTo(10, 10, token);
        Assert.Throws<InvalidOperationException>(() => page.SaveGraphicsState(token));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.Fill((PdfFillRule)2, token));
        page.EndPath(token);
        using var output = new MemoryStream(); builder.Save(output, cancellationToken: token);
        Assert.Contains("stream\n10 10 m\nn\n\nendstream", System.Text.Encoding.ASCII.GetString(output.ToArray()));
    }

    [Fact]
    public void UnbalancedStateSavePreflightWritesNothingAndCanRecover()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.SaveGraphicsState(TestContext.Current.CancellationToken);
        using var rejected = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => builder.Save(rejected, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(0, rejected.Length);
        page.RestoreGraphicsState(TestContext.Current.CancellationToken);
        using var recovered = new MemoryStream();
        Assert.Equal(1, builder.Save(recovered, cancellationToken: TestContext.Current.CancellationToken).PageCount);
    }

    [Fact]
    public void CancelledAppendPreservesCallerTokenAndDoesNotSelectContent()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.ThrowsAny<OperationCanceledException>(() => page.MoveTo(10, 10, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        using var output = new MemoryStream(); builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Contents", System.Text.Encoding.ASCII.GetString(output.ToArray()));
        builder.Dispose();
        Assert.Throws<ObjectDisposedException>(() => page.MoveTo(10, 10, cancellation.Token));
    }

    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    public void IndependentDeclaredLengthIsAdmittedBeforeStreamScanning(long maximum, bool accepted)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rectangle.pdf"));
        if (accepted)
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = maximum }, TestContext.Current.CancellationToken);
            Assert.Equal(1, reader.PageCount);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = maximum }, TestContext.Current.CancellationToken));
            Assert.Equal("PDF-080", error.FeatureId); Assert.Equal("MaxContentBytesPerStream", error.LimitName);
        }
    }
    [Fact]
    public void ContentCountingWorkRefusalUsesResourceFeatureBeforeOutput()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 2 });
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(output, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Save", error.Operation);
        Assert.Equal("MaxWorkPerOperation", error.LimitName);
        Assert.Equal(0, output.Length);
    }
}
