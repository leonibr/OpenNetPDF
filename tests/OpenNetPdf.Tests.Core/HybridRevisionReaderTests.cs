using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class HybridRevisionReaderTests
{
    [Fact]
    public void StandaloneStreamSupplementPointerRemainsOutsideTheSelectedContract()
    {
        using var source = new MemoryStream(BoundaryBytes("standalone-pointer"), writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void SupplementalRowOutsidePrimarySizeIsDiscardedButStillPhysicallyCharged()
    {
        var bytes = BoundaryBytes("outside-size");
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 12 }, TestContext.Current.CancellationToken))
        {
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
            Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions { MaxIndirectObjects = 11 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxIndirectObjects", error.LimitName);
    }

    [Fact]
    public void SupplementalRowInputReachesItsControlledRefillAndBorrowedOwnership()
    {
        var source = new SupplementalSource(BoundaryBytes("large"), () => { });
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.True(source.Fired);
        Assert.Equal(0, source.DisposeCalls);
        source.Dispose();
    }

    [Fact]
    public void SupplementalRowRefillPreservesOriginalIoOverThrowingOwnedCleanup()
    {
        var original = new InvalidDataException("controlled supplemental row input");
        var source = new SupplementalSource(BoundaryBytes("large"), () => throw original, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Same(original, error);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void SupplementalRowRefillPreservesExactCancellationOverThrowingOwnedCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new SupplementalSource(BoundaryBytes("large"), cancellation.Cancel, failCleanup: true);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    private static byte[] BoundaryBytes(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "hybrid-boundary-" + name + ".pdf"));

    [Theory]
    [InlineData("MaxWorkPerOperation")]
    [InlineData("MaxLifetimeWork")]
    public void SupplementalRowsCannotBypassFiniteWorkAfterTheirSourceRefill(string limit)
    {
        var source = new SupplementalSource(BoundaryBytes("large"), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions {
            LeaveOpen = false,
            MaxWorkPerOperation = limit == "MaxWorkPerOperation" ? 20_000 : 1_000_000,
            MaxLifetimeWork = limit == "MaxLifetimeWork" ? 20_000 : 1_000_000,
        }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal(limit, error.LimitName);
        Assert.True(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void DiscardedSupplementalRowsStillConsumeFiniteTemporaryAccountedStorage()
    {
        using (var source = new SupplementalSource(BoundaryBytes("large"), () => { }))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxAccountedStorageBytes = 1_000_000 }, TestContext.Current.CancellationToken))
        {
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
            Assert.True(source.Fired);
        }
        var limited = new SupplementalSource(BoundaryBytes("large"), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { LeaveOpen = false, MaxAccountedStorageBytes = 200_000 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        Assert.True(limited.Fired);
        Assert.Equal(1, limited.DisposeCalls);
    }

    private sealed class SupplementalSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            // Encoded supplemental rows occupy [709,14709); callback is before the next Read.
            if (origin == SeekOrigin.Begin && offset == 4096 && !Fired)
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
            if (failCleanup) throw new IOException("controlled supplemental cleanup");
        }
    }

    [Theory]
    [InlineData("flate", 104)]
    [InlineData("png", 128)]
    public void FilteredSupplementUsesCompleteStagesAndCumulativeContentLifetime(string mode, long lifetime)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-filtered-" + mode + ".pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120, oracle.GetPage(1).Width);
            Assert.Equal(140, oracle.GetPage(1).Height);
        }
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 11, MaxLifetimeContentBytes = lifetime },
            cancellationToken: TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxLifetimeContentBytes = lifetime - 1 }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("Open", error.Operation);
        using var rowsLimited = new MemoryStream(bytes, writable: false);
        Assert.Equal("ResourceLimitExceeded", Assert.Throws<PdfException>(() => PdfDocument.Open(rowsLimited,
            new PdfOpenOptions { MaxIndirectObjects = 10 }, cancellationToken: TestContext.Current.CancellationToken)).Code);
    }

    [Theory]
    [InlineData("flate")]
    [InlineData("png")]
    public void FilteredSupplementRequiresItsCompleteChecksum(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-filtered-" + mode + "-checksum.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void DiscardedSupplementalOutputStillChargesStageAndLifetimeContentLimits()
    {
        using (var source = new MemoryStream(BoundaryBytes("large"), writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions {
            MaxContentBytesPerStream = 14_000, MaxLifetimeContentBytes = 14_083,
        }, TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var stage = new MemoryStream(BoundaryBytes("large"), writable: false);
        var stageError = Assert.Throws<PdfException>(() => PdfDocument.Open(stage,
            new PdfOpenOptions { MaxContentBytesPerStream = 13_999 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", stageError.Code);
        Assert.Equal("MaxContentBytesPerStream", stageError.LimitName);
        using var lifetime = new MemoryStream(BoundaryBytes("large"), writable: false);
        var lifetimeError = Assert.Throws<PdfException>(() => PdfDocument.Open(lifetime,
            new PdfOpenOptions { MaxLifetimeContentBytes = 14_082 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", lifetimeError.Code);
        Assert.Equal("MaxLifetimeContentBytes", lifetimeError.LimitName);
    }

    [Theory]
    [InlineData("wrong-type")]
    [InlineData("lone-cr")]
    [InlineData("endstream")]
    [InlineData("self-offset")]
    [InlineData("self-generation")]
    [InlineData("duplicate-ranges")]
    [InlineData("short-length")]
    public void SupplementalStreamKeepsPhysicalTypeSelfFramingAndLocalDuplicateValidation(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-local-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void SupplementalRootInfoAndDifferentSizeCannotReplacePrimaryDocumentFields()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-local-ignored-fields.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120, oracle.GetPage(1).Width);
            Assert.Equal(140, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("wrong-type", "MalformedInput")]
    [InlineData("negative", "MalformedInput")]
    [InlineData("outside", "MalformedInput")]
    [InlineData("self", "MalformedInput")]
    [InlineData("indirect", "UnsupportedFeature")]
    [InlineData("repeated", "MalformedInput")]
    [InlineData("main", "MalformedInput")]
    [InlineData("wrong-known-section", "MalformedInput")]
    public void MeaningfulPrimarySupplementPointerKeepsItsTypedAndRepeatedTargetGuards(string mode, string code)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-pointer-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void CurrentSupplementInfoAlsoWinsOverAnOlderConflictingLiveInfo()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-older-live.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
            Assert.Equal("Latest revision", oracle.Information.Title);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("primary-b", 110, 130)]
    [InlineData("primary-a", 100, 100)]
    public void PrimaryPreviousSelectsThePageWhenSupplementPreviousPointsToTheOtherSection(string mode, double width, double height)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-divergent-" + mode + ".pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(width, oracle.GetPage(1).Width);
            Assert.Equal(height, oracle.GetPage(1).Height);
            Assert.Equal("Latest revision", oracle.Information.Title);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, width, height), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("equal")]
    [InlineData("self")]
    [InlineData("outside")]
    [InlineData("name")]
    [InlineData("reference")]
    [InlineData("array")]
    public void SupplementalPreviousValueHasNoChronologicalTypeRangeOrCycleMeaning(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-supp-prev-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void CurrentClassicFreeInfoIsFoundAndCannotFallBackToTheSupplement()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-table-free.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(reader.GetDocumentInfo(TestContext.Current.CancellationToken));
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void CurrentClassicOrdinaryNullBodyCannotFallBackToASupplementalDictionary()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-table-null-body.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void CurrentClassicLiveInfoWinsOverAConflictingSupplementalCompressedValue()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-table-live.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
            Assert.Equal("Current table", oracle.Information.Title);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Current table", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Fact]
    public void CurrentSupplementSuppliesCompressedInfoBeforeTheOlderFreePlaceholder()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hybrid-compressed-info-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120, oracle.GetPage(1).Width);
            Assert.Equal(140, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
}
