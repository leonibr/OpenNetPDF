using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class RevisionReaderTests
{
    [Fact]
    public void NewPageGenerationRequiresItsActualUpdatedKidsReference()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-page-new-generation.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void VisitedAdmissionPrecedesAnInvalidEmptyTargetButDoesNotValidateItsGrammar()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-invalid-empty-target-chain.pdf"));
        using (var low = new MemoryStream(bytes, writable: false))
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(low,
                new PdfOpenOptions { MaxIndirectObjects = 1 }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("MaxIndirectObjects", error.LimitName);
            Assert.Equal(346L, error.SourceOffset);
        }
        using var high = new MemoryStream(bytes, writable: false);
        var malformed = Assert.Throws<PdfException>(() => PdfDocument.Open(high,
            new PdfOpenOptions { MaxIndirectObjects = 6 }, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", malformed.Code);
        Assert.Equal("PDF-001", malformed.FeatureId);
        Assert.Equal("Open", malformed.Operation);
        Assert.Equal(346L, malformed.SourceOffset);
    }

    [Theory]
    [InlineData("wrong-prev-section")]
    [InlineData("older-pointer-mismatch")]
    [InlineData("older-eof-mismatch")]
    [InlineData("filtered-checksum")]
    [InlineData("missing-size")]
    [InlineData("truncated-older-rows")]
    [InlineData("two-primary-cycle")]
    public void EveryFollowedPrimaryMustKeepItsOwnKnownFramingAndChecksum(string kind)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"primary-framing-{kind}.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public async Task AsyncHistoricalCycleCannotBeMistakenForLinearizedForwardIndex()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "primary-framing-two-primary-cycle.pdf"));
        var error = await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("OpenAsync", error.Operation);
    }

    [Theory]
    [InlineData("MaxWorkPerOperation")]
    [InlineData("MaxLifetimeWork")]
    public void HistoricalEnvelopeCannotBypassFiniteWorkPoliciesAfterSourceRefill(string limit)
    {
        var source = new EnvelopeSource(EnvelopeLiteral(), () => { });
        var options = new PdfOpenOptions {
            LeaveOpen = false,
            MaxWorkPerOperation = limit == "MaxWorkPerOperation" ? 20_000 : 1_000_000,
            MaxLifetimeWork = limit == "MaxLifetimeWork" ? 20_000 : 1_000_000,
        };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options,
            TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal(limit, error.LimitName);
        Assert.True(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void RetainedRevisionDescriptorsAndSyntaxHonorFiniteAccountedStorage()
    {
        var bytes = EnvelopeLiteral();
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxAccountedStorageBytes = 1_000_000 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        var refused = new OwnedCleanupSource(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { LeaveOpen = false, MaxAccountedStorageBytes = 30_000 },
            TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        Assert.Equal(1, refused.DisposeCalls);
    }

    [Theory]
    [InlineData("missing-root", "MalformedInput")]
    [InlineData("wrong-root", "MalformedInput")]
    [InlineData("zero-size", "MalformedInput")]
    [InlineData("wrong-size", "MalformedInput")]
    [InlineData("negative-prev", "MalformedInput")]
    [InlineData("outside-prev", "MalformedInput")]
    [InlineData("self-prev", "MalformedInput")]
    [InlineData("indirect-prev", "UnsupportedFeature")]
    public void LatestPrimaryFieldsCannotBeRepairedFromAnOlderTrailer(string kind, string code)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"classic-primary-{kind}.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void FilteredLatestStreamKeepsSharedFullDecodeAndCurrentTitleSelection()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-flate-info-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = 14 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxLifetimeContentBytes = 13 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void ThreePrimarySectionsChooseTheNewestRepeatedPageAndInfo()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-three-primary.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 8 },
            TestContext.Current.CancellationToken))
        {
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
            Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxIndirectObjects = 7 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxIndirectObjects", error.LimitName);
    }

    [Fact]
    public void HistoricalEnvelopeLiteralRefillPreservesOriginalIoOverOwnedCleanupFailure()
    {
        var original = new InvalidDataException("controlled historical envelope read");
        var source = new EnvelopeSource(EnvelopeLiteral(), () => throw original, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(original, error);
        Assert.True(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void HistoricalEnvelopeLiteralRefillPreservesExactCancellationToken()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new EnvelopeSource(EnvelopeLiteral(), cancellation.Cancel, failCleanup: true);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void HistoricalEnvelopeLiteralActuallyReachesTheControlledSourceRefill()
    {
        var source = new EnvelopeSource(EnvelopeLiteral(), () => { });
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.True(source.Fired);
        source.Dispose();
    }

    private static byte[] EnvelopeLiteral() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "stream-historical-large-literal-length-revision.pdf"));

    private sealed class EnvelopeSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            // Block4096 is within object7's balanced literal, before its old tail.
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
            if (failCleanup) throw new IOException("controlled envelope source cleanup failure");
        }
    }

    [Fact]
    public void HistoricalCompressedLengthRevalidationChargesBothCompleteContainerReads()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-historical-compressed-length-revision.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = 75 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxLifetimeContentBytes = 74 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void HistoricalExtentFailureRetainsItsPrimaryErrorOverOwnedCleanupFailure()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-historical-compressed-cross-tail-revision.pdf"));
        var source = new OwnedCleanupSource(bytes, failCleanup: true);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void HistoricalLengthContextHonorsSourceOwnership(bool leaveOpen, int disposed)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-historical-compressed-length-revision.pdf"));
        var source = new OwnedCleanupSource(bytes);
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(disposed, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    private sealed class OwnedCleanupSource(byte[] bytes, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal int DisposeCalls;
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++;
            base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled historical context cleanup failure");
        }
    }

    [Fact]
    public void HistoricalCompressedLengthContainerCannotExtendAcrossItsRevisionTail()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-historical-compressed-cross-tail-revision.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
    }

    [Fact]
    public void HistoricalOpaqueStreamRejectsALoneCarriageReturnAfterItsKeyword()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-historical-lone-cr-revision.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
    }

    [Theory]
    [InlineData("stream-historical-direct-length-revision.pdf")]
    [InlineData("stream-historical-ordinary-length-revision.pdf")]
    [InlineData("stream-historical-compressed-length-revision.pdf")]
    public void OpaqueHistoricalStreamUsesItsOwnLengthBeforeALaterReplacement(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("stream-marker-matching-string-revision.pdf")]
    [InlineData("stream-marker-matching-stream-revision.pdf")]
    public void MatchingMarkerPointersInsideUnrelatedBodiesDoNotSelectAnEnvelope(string fixture)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OlderStreamEnvelopeIgnoresRevisionMarkerTextInsideAnUnrelatedAppendedString()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-marker-string-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OlderStreamCanAddressAnOrdinaryPageAfterItsBodyBeforeItsOwnStartxref()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-post-page-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OlderStreamIndexChargesItsFortyTwoDecodedBytesEvenWithAReplacedInfoEntry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-original-info-revision.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = 42 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxLifetimeContentBytes = 41 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void LatestClassicPrimaryCanReplaceInfoFromAnOlderStreamRevision()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-original-info-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void MixedRevisionChargesAllSevenPhysicalRowsEvenWhenOneOldEntryIsShadowed()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-info-revision.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 7 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxIndirectObjects = 6 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxIndirectObjects", error.LimitName);
    }

    [Fact]
    public void MixedRevisionIndexDecodedLifetimeRetainsItsFourteenByteCharge()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-info-revision.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = 14 },
            TestContext.Current.CancellationToken))
            Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxLifetimeContentBytes = 13 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void LatestStreamPrimaryCanReplaceInfoFromAnOlderClassicRevision()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-info-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void LatestClassicTrailerSelectsTheUpdatedDocumentTitle()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-info-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest revision", oracle.Information.Title);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest revision", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void LatestSizeMakesUnrelatedOutsideRowsUnavailableWithoutRejectingTheRevision()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-outside-size.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void PreviouslyRefusedClassicIncrementalFixtureNowProvidesItsLatestLetterPage()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "incremental-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(1, oracle.NumberOfPages);
            Assert.Equal(612d, oracle.GetPage(1).Width);
            Assert.Equal(792d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void LatestClassicRevisionReplacesThePageWithItsUnchangedGeneration()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-page-revision.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(1, oracle.NumberOfPages);
            Assert.Equal(120d, oracle.GetPage(1).Width);
            Assert.Equal(140d, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
}
