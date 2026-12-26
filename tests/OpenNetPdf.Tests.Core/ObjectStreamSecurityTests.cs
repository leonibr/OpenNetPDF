using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ObjectStreamSecurityTests
{
    [Fact]
    public void CompressedCatalogResolvesItsNestedOrdinaryPagesReference()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-compressed-catalog.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Fact]
    public void ForwardLiteralNestingKeepsTheConfiguredDirectDepthLimit()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-string-nested.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxDirectNesting = 2 }, TestContext.Current.CancellationToken))
            Assert.Equal("A(B)", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxDirectNesting = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxDirectNesting", error.LimitName);
    }

    [Fact]
    public void ForwardTitleKeepsTheDocumentInfoTextByteLimit()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-unfiltered-required.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxDocumentInfoBytes = 28 }, TestContext.Current.CancellationToken))
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxDocumentInfoBytes = 27 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxDocumentInfoBytes", error.LimitName);
    }

    [Theory]
    [InlineData("missing-n", "MalformedInput")]
    [InlineData("negative-n", "MalformedInput")]
    [InlineData("first-type", "MalformedInput")]
    [InlineData("negative-first", "MalformedInput")]
    [InlineData("length-type", "MalformedInput")]
    [InlineData("missing-length", "MalformedInput")]
    [InlineData("unknown-key", "UnsupportedFeature")]
    public void RequiredObjectStreamFieldsKeepTheirTypedRefusalContract(string profile, string code)
    {
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-field-" + profile + ".pdf")), writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void NullOptionalObjectStreamFieldsRemainOmitted()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-field-null-options.pdf"));
        // PdfPig's explicit-null filter path omits the page here; normative null omission is checked against Core.
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void FirstMayLeaveHeaderSeparatorWhitespaceAtTheBeginningOfTheMemberArea()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-control-first-trivia.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("missing-container")]
    [InlineData("free-container")]
    [InlineData("null-container")]
    [InlineData("filter-type")]
    [InlineData("filter-slot-type")]
    [InlineData("parameter-count")]
    [InlineData("parameter-slot-type")]
    public void ContainerKindsAndSelectorFieldsAreValidatedBeforeDecodedBodyAccess(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-control-" + profile + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void ThousandMemberStorageAdmissionRefusesBeforeReadingTheEncodedHeader()
    {
        using (var accepted = new MemoryStream(LargeFixture(), writable: false))
        using (var reader = PdfDocument.Open(accepted, new PdfOpenOptions { MaxAccountedStorageBytes = 4_000_000 }, TestContext.Current.CancellationToken))
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        var source = new ControlledSource(LargeFixture(), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxAccountedStorageBytes = 300_000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        Assert.False(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void ThousandMemberWorkLimitRefusesAfterAnActualEncodedHeaderRefill()
    {
        var source = new ControlledSource(LargeFixture(), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxWorkPerOperation = 100_000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxWorkPerOperation", error.LimitName);
        Assert.True(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void ParsingAfterObjectHeaderRefillKeepsItsFiniteStorageLimit()
    {
        var source = new ControlledSource(LargeFixture(), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxAccountedStorageBytes = 1_000_000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void RepeatedMemberWorkAlsoKeepsTheSharedLifetimeWorkLimit()
    {
        var source = new ControlledSource(LargeFixture(), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxLifetimeWork = 100_000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("MaxLifetimeWork", error.LimitName);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void DeadlineIsCheckedImmediatelyAfterTheEncodedHeaderSeek()
    {
        var source = new ControlledSource(LargeFixture(), () => Thread.Sleep(1500));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { Deadline = TimeSpan.FromSeconds(1), LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("Deadline", error.LimitName);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void ObjectHeaderRefillPreservesOriginalSourceFailureOverOwnedCleanupFailure()
    {
        var original = new InvalidDataException("controlled encoded object read");
        var source = new ControlledSource(LargeFixture(), () => throw original, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(original, error);
        Assert.True(source.Fired);
        Assert.Equal(1, source.BlockVisits);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void ObjectHeaderRefillPreservesExactCallerTokenOverOwnedCleanupFailure()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new ControlledSource(LargeFixture(), cancellation.Cancel, failCleanup: true);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void ObjectHeaderRefillDetectsChangedSourceExtentAndDisposesTheOwnedSource()
    {
        ControlledSource? source = null;
        var bytes = LargeFixture();
        source = new ControlledSource(bytes, () => source!.SetLength(bytes.Length - 1));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void SuccessfulRepeatedObjectDecodesHonorBorrowedAndOwnedSourceLifetime(bool leaveOpen, int disposed)
    {
        var source = new ControlledSource(LargeFixture(), () => { });
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken))
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.True(source.Fired);
        Assert.Equal(disposed, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    private sealed class ControlledSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int BlockVisits;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            // The index starts at 14156; block 4096 lies within the selected container's encoded header.
            if (origin == SeekOrigin.Begin && offset == 4096 && ++BlockVisits == 1)
            {
                Fired = true;
                action();
            }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++;
            base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled owned cleanup failure");
        }
    }

    private static byte[] LargeFixture() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-1000.pdf"));

    [Fact]
    public void ThousandMembersKeepTheirIndependentPageAndTitleAndExactDeclaredLimits()
    {
        var bytes = LargeFixture();
        Assert.Equal(21323, bytes.Length);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions {
            MaxInputBytes = 21323, MaxIndirectObjects = 1005, MaxCollectionEntries = 1000,
            MaxContentBytesPerStream = 13894, MaxLifetimeContentBytes = 48753
        }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Theory]
    [InlineData("MaxCollectionEntries")]
    [InlineData("MaxIndirectObjects")]
    [InlineData("MaxContentBytesPerStream")]
    [InlineData("MaxLifetimeContentBytes")]
    [InlineData("MaxInputBytes")]
    public void ThousandMembersRefuseTheCorrespondingOneBelowDeclaredLimit(string limit)
    {
        using var source = new MemoryStream(LargeFixture(), writable: false);
        var options = new PdfOpenOptions {
            MaxInputBytes = limit == "MaxInputBytes" ? 21322 : 21323,
            MaxIndirectObjects = limit == "MaxIndirectObjects" ? 1004 : 1005,
            MaxCollectionEntries = limit == "MaxCollectionEntries" ? 999 : 1000,
            MaxContentBytesPerStream = limit == "MaxContentBytesPerStream" ? 13893 : 13894,
            MaxLifetimeContentBytes = limit == "MaxLifetimeContentBytes" ? 48752 : 48753
        };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal(limit, error.LimitName);
    }
}
