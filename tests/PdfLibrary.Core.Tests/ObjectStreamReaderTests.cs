using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class ObjectStreamReaderTests
{
    [Theory]
    [InlineData("reference")]
    [InlineData("stream")]
    [InlineData("wrapper")]
    [InlineData("second")]
    [InlineData("generation")]
    [InlineData("compressed-container")]
    [InlineData("wrong-container-type")]
    public void SelectedCompressedValuesAndContainersKeepTheirRequiredRepresentationRules(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-value-" + profile + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void RequiredContentStreamCannotUseACompressedObjectDescriptor()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-value-contents.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("index")]
    [InlineData("number")]
    [InlineData("duplicate")]
    [InlineData("negative")]
    [InlineData("overflow")]
    [InlineData("nonincreasing")]
    [InlineData("first")]
    [InlineData("empty")]
    public void ObjectMemberIndexAndHeaderRejectIndependentMalformedExtents(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-header-" + profile + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void FiniteRaisedReferenceDepthAdmitsLongObjectCollections()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-extends-80.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        }
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxReferenceTraversalDepth = 128 }, TestContext.Current.CancellationToken))
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxReferenceTraversalDepth = 64 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxReferenceTraversalDepth", error.LimitName);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("missing")]
    [InlineData("free")]
    [InlineData("null")]
    [InlineData("compressed")]
    [InlineData("wrong-type")]
    [InlineData("generation")]
    [InlineData("scalar")]
    public void ObjectCollectionRejectsInvalidLinksWithoutDecodingUnrelatedBodies(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-extends-" + profile + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void ObjectCollectionCanExtendAnOrdinaryEmptyObjectStream()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-extends.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("compressed")]
    [InlineData("self")]
    public void ObjectStreamLengthRejectsCompressedRepresentationAndActiveContainerCycles(string profile)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-" + profile + "-length.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.Equal(143, error.SourceOffset);
    }

    [Fact]
    public void OrdinaryIndirectObjectStreamLengthCanFollowItsEncodedStream()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-indirect-length.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OrderedFilterObjectMembersReturnTheirIndependentTitleAndPage()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-chain-required.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("hex")]
    [InlineData("a85")]
    public void AsciiDictionaryParametersAreRefusedAsTheRecognizedCodecFeature(string codec)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-" + codec + "-required-parameters.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-002", error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.NotNull(error.SourceOffset);
    }

    [Fact]
    public void AsciiObjectMemberRequiresItsEncodedEndMarkerAfterCompleteValues()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-hex-required.pdf"));
        var marker = System.Text.Encoding.ASCII.GetString(bytes).IndexOf("/Length 379 >>\nstream\n", StringComparison.Ordinal);
        Assert.True(marker > 0);
        var encodedBegin = marker + "/Length 379 >>\nstream\n".Length;
        Assert.Equal((byte)'>', bytes[encodedBegin + 378]);
        bytes[encodedBegin + 378] = (byte)' ';
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal(encodedBegin, error.SourceOffset);
    }

    [Theory]
    [InlineData("hex")]
    [InlineData("a85")]
    public void AsciiObjectMembersReturnTheirIndependentTitleAndPage(string codec)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-" + codec + "-required.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("tiff")]
    [InlineData("png")]
    public void PredictedObjectMembersReturnTheirIndependentTitleAndPage(string prediction)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-" + prediction + ".pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("truncated", "MalformedInput", "PDF-001")]
    [InlineData("leftover", "UnsupportedFeature", "PDF-002")]
    public void CompleteSelectedValuesDoNotHideInvalidEncodedTail(string profile, string code, string feature)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-tail-" + profile + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.NotNull(error.SourceOffset);
    }

    [Fact]
    public void ThreeRequiredFlateMembersReturnTheirIndependentTitleAndPage()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("object-flate-tail.pdf", 2248)]
    [InlineData("object-flate-tail-pages-first.pdf", 2249)]
    public void FlateChecksumFailureAfterSelectedValueIsNotHiddenByEarlyReturn(string fixture, int encodedLength)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("object stream", oracle.Information.Title);
            Assert.Single(oracle.GetPage(1).Paths);
        }
        var marker = "/Length " + encodedLength + " >>\nstream\n";
        var encodedBegin = System.Text.Encoding.ASCII.GetString(bytes).IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        Assert.True(encodedBegin > 0);
        // 2048 trailing LF bytes put the checksum beyond the first 1024-byte native refill.
        bytes[encodedBegin + encodedLength - 1] ^= 1;
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(encodedBegin, error.SourceOffset);
    }

    [Fact]
    public void ForwardLiteralQuotaCountsRawEscapesRatherThanOnlyDecodedText()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-string-octal.pdf"));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxTokenBytes = 36 }, TestContext.Current.CancellationToken))
            Assert.Equal("A(B)", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxTokenBytes = 35 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxTokenBytes", error.LimitName);
    }

    [Theory]
    [InlineData("octal", "A(B)")]
    [InlineData("nested", "A(B)")]
    [InlineData("lines", "A\nBC")]
    [InlineData("hex", "A(B)")]
    [InlineData("oddhex", "@")]
    public void ForwardTextRetainsIndependentLiteralEscapeAndHexSemantics(string profile, string expected)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-string-" + profile + ".pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths);
        // PdfPig retains raw CRLF bytes here; this control uses the normative literal LF normalization.
        if (profile != "lines") Assert.Equal(expected, oracle.Information.Title);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Theory]
    [InlineData("unfiltered", 659, 189)]
    [InlineData("flate", 659, 189)]
    [InlineData("hex", 659, 189)]
    [InlineData("a85", 659, 189)]
    [InlineData("chain", 1259, 200)]
    [InlineData("flate-required-indirect-length", 666, 189)]
    [InlineData("flate-required-tiff", 1226, 189)]
    [InlineData("flate-required-png", 1415, 252)]
    public void SharedLifetimeChargesThreeCompleteMemberDecodesAndTheIndexAndContent(string codec, long lifetime, long stage)
    {
        var fixture = codec.StartsWith("flate-required-", StringComparison.Ordinal) ? "object-" + codec + ".pdf" : "object-" + codec + "-required.pdf";
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536,
            MaxContentBytesPerStream = stage, MaxLifetimeContentBytes = lifetime }, TestContext.Current.CancellationToken))
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        using var refused = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused, new PdfOpenOptions { LeaveOpen = true,
            MaxInputBytes = 65536, MaxContentBytesPerStream = stage, MaxLifetimeContentBytes = lifetime - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Theory]
    [InlineData("tiff", 188)]
    [InlineData("png", 189)]
    public void PredictedObjectMemberKeepsItsInflatedAndReconstructedStageLimit(string prediction, long stage)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-flate-required-" + prediction + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = stage }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    [Theory]
    [InlineData(199, 2, "MaxContentBytesPerStream")]
    [InlineData(200, 1, "MaxFilterChainLength")]
    public void ObjectFilterChainKeepsIntermediateAndStageCountLimits(long stage, int filters, string limit)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-chain-required.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = stage, MaxFilterChainLength = filters }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal(limit, error.LimitName);
    }

    [Fact]
    public void ThreeDistinctRequiredMembersReturnTheirLiteralPageAndInfo()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-unfiltered-required.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Fact]
    public void RequiredPageComesFromUnorderedObjectStreamHeader()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "object-unfiltered-page.pdf"));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
}
