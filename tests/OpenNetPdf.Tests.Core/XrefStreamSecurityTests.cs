using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class XrefStreamSecurityTests
{
    [Fact]
    public void FreeEntryGenerationWidthZeroHasNoSupportedDefault()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-free-missing-generation.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void OrdinaryIndexGenerationWidthZeroDefaultsToGenerationZero()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-default-generation.pdf"));
        AssertLetter(bytes);
    }

    [Fact]
    public void RequiredOrdinaryPageCanFollowItsCrossReferenceStream()
        => AssertLetter(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-page-after-index.pdf")));

    [Theory]
    [InlineData("root-offset")]
    [InlineData("root-number")]
    [InlineData("root-generation")]
    [InlineData("self-offset")]
    [InlineData("self-generation")]
    public void RequiredHeadersAndSelfEntryMustMatchTheirLiteralIdentity(string mismatch)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"));
        switch (mismatch)
        {
            case "root-offset": bytes[278 + 5 + 2] = 10; break;
            case "root-number": bytes[9] = (byte)'6'; break;
            case "root-generation":
                bytes[278 + 5 + 4] = 1;
                bytes[bytes.AsSpan().IndexOf("/Root 1 0 R"u8) + 8] = (byte)'1';
                break;
            case "self-offset": bytes[278 + 20 + 2] = 204; break;
            case "self-generation": bytes[278 + 20 + 4] = 1; break;
        }
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void SizeMustEqualHighestDeclaredObjectPlusOne()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"));
        var bytes = System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(original)
            .Replace("/Size 5", "/Size 6 /Index [0 5]", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void UnrelatedCompressedMemberIndexIsNotLimitedByDeclaredEntryCount()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unrelated-compressed.pdf"));
        var literal = System.Text.Encoding.Latin1.GetString(bytes);
        var fields = literal.LastIndexOf("\nstream\n", StringComparison.Ordinal) + 8;
        Assert.True(fields > 288);
        bytes[fields + 25 + 3] = 255; bytes[fields + 25 + 4] = 254;
        AssertLetter(bytes);
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 7 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void IndexAndPageContentShareTheSameLifetimeAllowance()
    {
        var bytes = Fixture("xref-shared-content-square.pdf");
        using (var oracle = OracleDocument.Open(bytes)) Assert.Single(oracle.GetPage(1).Paths);
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxLifetimeContentBytes = 66, MaxContentBytesPerStream = 36, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        foreach (var options in new[] { new PdfOpenOptions { MaxLifetimeContentBytes = 65 }, new PdfOpenOptions { MaxContentOperatorsPerPage = 5 } })
        {
            using var source = new MemoryStream(bytes);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal(options.MaxLifetimeContentBytes == 65 ? "MaxLifetimeContentBytes" : "MaxContentOperatorsPerPage", error.LimitName);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessfulIndexCodecHonorsDeclaredCallerSourceOwnership(bool leaveOpen)
    {
        var source = new ControlledSource(Fixture("xref-long-stored-letter.pdf"), () => { });
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.True(source.Fired);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    [Fact]
    public void IndexCodecOriginalInputFailureSurvivesThrowingOwnedSourceCleanup()
    {
        var primary = new InvalidDataException("controlled index source failure");
        var source = new ControlledSource(Fixture("xref-long-stored-letter.pdf"), () => throw primary, failCleanup: true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Same(primary, error);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void CancellationInsideIndexInputPreservesExactCallerTokenAndOwnedCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new ControlledSource(Fixture("xref-long-stored-letter.pdf"), cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired); Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void ThousandEntryIndexHonorsExactDeclaredObjectAndDecodedByteLimits()
    {
        var bytes = Fixture("xref-long-stored-letter.pdf");
        AssertLetter(bytes);
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxIndirectObjects = 1000, MaxContentBytesPerStream = 7000, MaxLifetimeContentBytes = 7000 }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        foreach (var options in new[] { new PdfOpenOptions { MaxIndirectObjects = 999 }, new PdfOpenOptions { MaxContentBytesPerStream = 6999 },
            new PdfOpenOptions { MaxLifetimeContentBytes = 6999 } })
        {
            using var source = new MemoryStream(bytes);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal(options.MaxIndirectObjects == 999 ? "MaxIndirectObjects" : options.MaxContentBytesPerStream == 6999
                ? "MaxContentBytesPerStream" : "MaxLifetimeContentBytes", error.LimitName);
        }
    }

    [Fact]
    public void IndexDescriptorsAndLiveCodecCannotShareOneStorageReservation()
    {
        var bytes = Fixture("xref-long-stored-letter.pdf");
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxAccountedStorageBytes = 1000000 }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        var refused = new ControlledSource(bytes, () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxAccountedStorageBytes = 200000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(refused.Fired);
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        Assert.Equal(1, refused.DisposeCalls);
    }

    [Fact]
    public void FiniteIndexWorkRefusesAfterEncodedInputHasBeenReached()
    {
        var source = new ControlledSource(Fixture("xref-long-stored-letter.pdf"), () => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxWorkPerOperation = 30000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxWorkPerOperation", error.LimitName);
        Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void InputExtentLimitUsesTheActualEncodedDocumentSize()
    {
        var bytes = Fixture("xref-long-stored-letter.pdf");
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 7353 }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        using var refused = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxInputBytes = 7352 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxInputBytes", error.LimitName);
    }

    [Theory]
    [InlineData("xref-unfiltered-letter.pdf", "/W [1 2 2]", "/W 5 0 R")]
    [InlineData("xref-unfiltered-letter.pdf", "/W [1 2 2]", "/W [1 2 5 0 R]")]
    [InlineData("xref-unfiltered-letter.pdf", "/W [1 2 2]", "/W [1 2 2] /Index 5 0 R")]
    [InlineData("xref-unfiltered-letter.pdf", "/Type /XRef", "/Type 5 0 R")]
    [InlineData("xref-unfiltered-letter.pdf", "/Size 5", "/Size 5 0 R")]
    [InlineData("xref-ascii85-letter.pdf", "/Filter /ASCII85Decode", "/Filter 5 0 R")]
    [InlineData("xref-flate-letter.pdf", "/Filter /FlateDecode", "/Filter /FlateDecode /DecodeParms 5 0 R")]
    [InlineData("xref-tiff-letter.pdf", "/Columns 5", "/Columns 5 0 R")]
    public void BootstrapStructuralAndCodecValuesMustBeDirect(string fixture, string before, string after)
    {
        using var source = new MemoryStream(ReplaceFixture(fixture, before, after));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Theory]
    [InlineData("/Type /XRef", "/Type null")]
    [InlineData("/Size 5", "/Size null")]
    [InlineData("/W [1 2 2]", "/W null")]
    [InlineData("/Root 1 0 R", "/Root null")]
    public void RequiredBootstrapKeysCannotBeNull(string before, string after)
    {
        using var source = new MemoryStream(ReplaceFixture("xref-unfiltered-letter.pdf", before, after));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Theory]
    [InlineData("/XRefStm 203", "UnsupportedFeature", "PDF-001")]
    [InlineData("/Encrypt 5 0 R", "MalformedInput", "PDF-050")]
    public void BootstrapDependenciesRetainTheirSupportedOrMalformedClassification(string value, string code, string feature)
    {
        var bytes = ReplaceFixture("xref-unfiltered-letter.pdf", "/Type /XRef", "/Type /XRef " + value);
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
    }

    [Fact]
    public void PrimaryStreamCannotPointItsPreviousSectionAtItself()
    {
        var bytes = ReplaceFixture("xref-unfiltered-letter.pdf", "/Type /XRef", "/Type /XRef /Prev 203");
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(203L, error.SourceOffset);
    }

    [Fact]
    public void LegalIndirectIndexLengthIsRefusedWithoutBootstrapResolution()
    {
        var bytes = Fixture("xref-indirect-length.pdf");
        using (var oracle = OracleDocument.Open(bytes))
            Assert.Equal(612, oracle.GetPage(1).MediaBox.Bounds.Width);
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void UnknownBinaryPayloadCannotTerminateTheEncodedIndexEarly()
    {
        var bytes = Fixture("xref-opaque-endstream.pdf");
        AssertLetter(bytes);
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(document.GetDocumentInfo(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DeclaredIndexRowsRejectAFieldShorterThanItsWidth()
    {
        var original = Fixture("xref-unfiltered-letter.pdf");
        Assert.Equal(0, original[302]); // Last generation byte of the fifth worked row.
        var shortened = original[..302].Concat(original[303..]).ToArray();
        var bytes = System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(shortened)
            .Replace("/Length 25", "/Length 24", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void ChangedSourceExtentDuringIndexInputIsNotAcceptedAsAStableDocument()
    {
        ControlledSource? source = null;
        source = new ControlledSource(Fixture("xref-long-stored-letter.pdf"), () => source!.SetLength(7352));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired);
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal(1, source.DisposeCalls);
    }

    private static byte[] ReplaceFixture(string fixture, string before, string after)
    {
        var text = System.Text.Encoding.Latin1.GetString(Fixture(fixture));
        Assert.Contains(before, text);
        return System.Text.Encoding.Latin1.GetBytes(text.Replace(before, after, StringComparison.Ordinal));
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
    private sealed class ControlledSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        private int blockVisits;
        public override long Seek(long offset, SeekOrigin origin)
        {
            // First4096 visit scans the tail; the second refills index input after its header.
            if (origin == SeekOrigin.Begin && offset == 4096 && ++blockVisits == 2)
            {
                Fired = true; action();
            }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled index cleanup failure");
        }
    }

    private static void AssertLetter(byte[] bytes)
    {
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal(1, oracle.NumberOfPages);
            Assert.Equal(612, oracle.GetPage(1).MediaBox.Bounds.Width);
            Assert.Equal(792, oracle.GetPage(1).MediaBox.Bounds.Height);
        }
        PdfPageInfo detached;
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            detached = document.GetPageInfo(0, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), detached.MediaBox);
    }
}
