using System.Diagnostics;
using Xunit;
using UglyToad.PdfPig.Tokens;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class XrefStreamReaderTests
{
    [Fact]
    public void StandaloneUnfilteredIndexReturnsDetachedLiteralPageGeometry()
        => AssertLetter("xref-unfiltered-letter.pdf");

    [Fact]
    public void CanceledUnfilteredIndexKeepsAcceptedBytesCharged()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"));
        using var cancellation = new CancellationTokenSource();
        var budget = new ReaderBudget(new(), source, source.Length, cancellation.Token, Stopwatch.GetTimestamp());
        budget.AssetEncoded = _ =>
        {
            if (budget.LifetimeContentBytes == 1) cancellation.Cancel();
        };

        var parser = new BlankPageParser(budget);
        var error = Assert.Throws<OperationCanceledException>(() => parser.Parse());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, budget.LifetimeContentBytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OneByteObjectZeroGenerationRequiresTheFreeSentinel(bool valid)
    {
        var prefix = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"))[..203];
        var rows = Convert.FromHexString("000000FF0100090001003A00010073000100CB00");
        if (!valid) rows[3] = 254;
        var bytes = prefix.Concat("4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [1 2 1] /Length 20 >>\nstream\n"u8.ToArray())
            .Concat(rows).Concat("\nendstream\nendobj\nstartxref\n203\n%%EOF\n"u8.ToArray()).ToArray();
        var token = TestContext.Current.CancellationToken;
        using var syncSource = new MemoryStream(bytes);
        using var asyncSource = new MemoryStream(bytes);
        if (valid)
        {
            using var syncDocument = PdfDocument.Open(syncSource, cancellationToken: token);
            await using var asyncDocument = await PdfDocument.OpenAsync(asyncSource, cancellationToken: token);
            var letter = new PdfPageBox(0, 0, 612, 792);
            Assert.Equal(letter, syncDocument.GetPageInfo(0, token).MediaBox);
            Assert.Equal(letter, asyncDocument.GetPageInfo(0, token).MediaBox);
        }
        else
        {
            var syncError = Assert.Throws<PdfException>(() => PdfDocument.Open(syncSource, cancellationToken: token));
            var asyncError = await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(asyncSource, cancellationToken: token));
            Assert.Equal("MalformedInput", syncError.Code);
            Assert.Equal(syncError.Code, asyncError.Code);
        }
    }

    [Fact]
    public void StandaloneStoredFlateIndexReturnsTheSameLiteralGeometry()
        => AssertLetter("xref-flate-letter.pdf");

    [Fact]
    public void IndependentlyPinnedAsciiHexIndexResolvesItsLiteralPage()
        => AssertLetter("xref-stream.pdf");

    [Fact]
    public void IndependentlyEncodedAscii85IndexResolvesItsLiteralPage()
        => AssertLetter("xref-ascii85-letter.pdf");

    [Fact]
    public void OrderedHexThenFlateIndexResolvesItsLiteralPage()
        => AssertLetter("xref-hex-flate-letter.pdf");

    [Fact]
    public void OrderedIndexLifetimeIncludesBothDecodedStages()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-hex-flate-letter.pdf"));
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 61 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var refused = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 60 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void OrderedIndexIntermediateQuotaRemainsIndependentOfSmallerFinalExtent()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-hex-flate-letter.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = 35 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    [Fact]
    public void CryptFilterIsMalformedForTheUnencryptedBootstrapIndex()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/ASCII85Decode", "/Crypt", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void UnsupportedIndexCodecRetainsFilterFeatureClassification()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/ASCII85Decode", "/UnimplementedDecode", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-002", error.FeatureId);
    }

    [Theory]
    [InlineData("/ASCII85Decode /DecodeParms << >>")]
    [InlineData("[/ASCII85Decode] /DecodeParms [<< >>]")]
    public void NonNullAsciiIndexParameterDictionaryIsAnUnsupportedFilterFeature(string selection)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/ASCII85Decode", selection, StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-002", error.FeatureId);
    }

    [Fact]
    public void AsciiIndexParameterWithKnownWrongTypeIsMalformed()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/ASCII85Decode", "/ASCII85Decode /DecodeParms 1", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void EmptyFilterAndParameterArraysPreserveUnfilteredIndexSemantics()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"));
        AssertLetter(System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(original)
            .Replace("/W [", "/Filter [] /DecodeParms [] /W [", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null]")]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null 1]")]
    [InlineData("/Filter [/ASCIIHexDecode 1] /DecodeParms [null null]")]
    public void OrderedIndexSelectionRequiresDirectTypedAlignedSlots(string selection)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-hex-flate-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null null]", selection, StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Theory]
    [InlineData("xref-flate-letter.pdf", false)]
    [InlineData("xref-flate-extra-byte.pdf", true)]
    public void SingleNativeArrayUsesFinalExtentProbeAtExactStageAndLifetimeCap(string fixture, bool extra)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var bytes = System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(original)
            .Replace("/Filter /FlateDecode", "/Filter [/FlateDecode]", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var options = new PdfOpenOptions { MaxContentBytesPerStream = 25, MaxLifetimeContentBytes = 25 };
        if (extra)
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
            Assert.Equal("MalformedInput", error.Code);
            Assert.Equal("PDF-001", error.FeatureId);
        }
        else
        {
            using var document = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
    }

    [Fact]
    public void CompletedNativeIndexStillDrainsAndRejectsUpstreamLeftovers()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-hex-flate-letter.pdf"));
        var text = System.Text.Encoding.ASCII.GetString(original);
        Assert.Contains("34AD0384>", text);
        var bytes = System.Text.Encoding.ASCII.GetBytes(text.Replace("/Length 73", "/Length 75", StringComparison.Ordinal)
            .Replace("34AD0384>", "34AD038400>", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-002", error.FeatureId);
    }

    [Theory]
    [InlineData("34AD0385>", 73)]
    [InlineData("34AD03>", 71)]
    public void OrderedIndexRequiresItsFinalMemberChecksumAndTrailer(string ending, int length)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-hex-flate-letter.pdf"));
        var bytes = System.Text.Encoding.ASCII.GetBytes(System.Text.Encoding.ASCII.GetString(original)
            .Replace("/Length 73", $"/Length {length}", StringComparison.Ordinal)
            .Replace("34AD0384>", ending, StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void Ascii85IndexAcceptsExactStageAndLifetimeExtent()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 25, MaxLifetimeContentBytes = 25 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ascii85FinalSurplusIsMalformedAtExactStageOrLifetimeCap(bool lifetime)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-ascii85-letter.pdf"));
        var text = System.Text.Encoding.ASCII.GetString(original);
        Assert.Contains("/Length 34", text);
        Assert.Contains("!!~>", text);
        // The worked final zero byte (!!) becomes two zero bytes (!!!).
        var bytes = System.Text.Encoding.ASCII.GetBytes(text.Replace("/Length 34", "/Length 35", StringComparison.Ordinal)
            .Replace("!!~>", "!!!~>", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var options = lifetime ? new PdfOpenOptions { MaxLifetimeContentBytes = 25 }
            : new PdfOpenOptions { MaxContentBytesPerStream = 25 };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void AsciiHexIndexAcceptsExactStageAndLifetimeExtent()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-stream.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 35, MaxLifetimeContentBytes = 35 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AsciiHexFinalSurplusIsMalformedAtExactStageOrLifetimeCap(bool lifetime)
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-stream.pdf"));
        var text = System.Text.Encoding.ASCII.GetString(original);
        Assert.Contains("/Length 71", text);
        Assert.Contains(">\nendstream", text);
        var bytes = System.Text.Encoding.ASCII.GetBytes(text.Replace("/Length 71", "/Length 73", StringComparison.Ordinal)
            .Replace(">\nendstream", "00>\nendstream", StringComparison.Ordinal));
        using var source = new MemoryStream(bytes);
        var options = lifetime ? new PdfOpenOptions { MaxLifetimeContentBytes = 35 }
            : new PdfOpenOptions { MaxContentBytesPerStream = 35 };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void TiffReconstructedIndexOffsetsResolveTheLiteralPage()
        => AssertLetter("xref-tiff-letter.pdf");

    [Fact]
    public void TiffIndexLifetimeIncludesBothPredictionInputAndReconstructedRows()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-tiff-letter.pdf"));
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = 50 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var refused = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxLifetimeContentBytes = 49 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void TiffIndexAcceptsExactPredictionAndFinalStageExtent()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-tiff-letter.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 25 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("xref-tiff-surplus.pdf")]
    [InlineData("xref-tiff-partial.pdf")]
    public void PredictionInputBeyondTheDeclaredFinalIndexExtentIsMalformed(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = 30 }, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void PredictionInputQuotaAtExactFinalExtentRetainsResourceLimitPriority()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-tiff-surplus.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = 25 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    [Fact]
    public void PngIndexTagsCountAsPredictionInputRatherThanReconstructedFields()
    {
        AssertLetter("xref-png-letter.pdf");
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-png-letter.pdf"));
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = 30, MaxLifetimeContentBytes = 55 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var refused = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxContentBytesPerStream = 25 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    [Fact]
    public void UnknownIndexKindMakesOptionalInfoNullWithoutInterpretingItsPayload()
        => AssertLetter("xref-unknown-info.pdf");

    [Fact]
    public void UnrelatedCompressedDescriptorDoesNotRequireItsObjectStreamBody()
        => AssertLetter("xref-unrelated-compressed.pdf");

    [Fact]
    public void SparseExplicitRangesBuildOnlyDeclaredIndexEntries()
        => AssertLetter("xref-sparse-letter.pdf");

    [Fact]
    public void SparseTypeWidthZeroDefaultsToOrdinaryWithoutInventingObjectZero()
        => AssertLetter("xref-default-type-letter.pdf");

    [Fact]
    public void DefaultIndexCannotDeclareObjectZeroAsOrdinaryThroughTypeWidthZero()
    {
        var prefix = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"))[..203];
        var rows = Convert.FromHexString("0009000000090000003A00000073000000CB0000");
        var bytes = prefix.Concat("4 0 obj\n<< /Type /XRef /Size 5 /Root 1 0 R /W [0 2 2] /Length 20 >>\nstream\n"u8.ToArray())
            .Concat(rows).Concat("\nendstream\nendobj\nstartxref\n203\n%%EOF\n"u8.ToArray()).ToArray();
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void EmptySparseRangeConsumesNoEntryButPreservesTheFollowingRange()
        => AssertLetter(SparseRange("0 2 2 0 7 3"));

    [Theory]
    [InlineData("0 3 2 2")]
    [InlineData("7 3 0 2")]
    [InlineData("0 2 9 2")]
    [InlineData("0 2 7")]
    [InlineData("0 2 7 -1")]
    [InlineData("0 2 7 3.0")]
    public void InvalidSparseRangeShapeIsMalformedBeforeEntryInstallation(string ranges)
    {
        using var source = new MemoryStream(SparseRange(ranges));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void SparseEntryLimitCountsFiveDeclaredEntriesRatherThanSizeTen()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-sparse-letter.pdf"));
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { MaxIndirectObjects = 5 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var refused = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(refused,
            new PdfOpenOptions { MaxIndirectObjects = 4 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxIndirectObjects", error.LimitName);
    }

    private static byte[] SparseRange(string replacement)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-sparse-letter.pdf"));
        var literal = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Index [0 2 7 3]", literal);
        return System.Text.Encoding.Latin1.GetBytes(literal.Replace("/Index [0 2 7 3]", $"/Index [{replacement}]", StringComparison.Ordinal));
    }

    [Fact]
    public void CompressedNullCannotBeTheRequiredCatalog()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unrelated-compressed.pdf"));
        var root = bytes.AsSpan().IndexOf("/Root 1 0 R"u8);
        Assert.True(root > 0);
        bytes[root + 6] = (byte)'5';
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Null(error.SourceOffset);
    }

    [Theory]
    [InlineData("xref-wide-unknown-info.pdf")]
    [InlineData("xref-wide-known-fields.pdf")]
    public void WideFieldsPreserveKnownValuesAndUnknownNullSemantics(string fixture)
        => AssertLetter(fixture);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void UnknownRequiredCatalogOrPageCannotResolveAsAnOrdinaryOffset(int objectNumber)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-unfiltered-letter.pdf"));
        bytes[278 + objectNumber * 5] = 3;
        Array.Fill(bytes, (byte)255, 279 + objectNumber * 5, 4);
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void PresetDictionaryIndexIsRefusedBeforeNativeDecode()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-flate-letter.pdf"));
        Assert.Equal(0x78, bytes[299]);
        // 78 20 is a valid RFC1950 CMF/FLG pair with FDICT set.
        bytes[300] = 0x20;
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-002", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(299, error.SourceOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtraIndexByteIsMalformedAtExactDeclaredStageOrLifetimeLimit(bool lifetime)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-flate-extra-byte.pdf"));
        using var source = new MemoryStream(bytes);
        var options = lifetime ? new PdfOpenOptions { MaxLifetimeContentBytes = 25 }
            : new PdfOpenOptions { MaxContentBytesPerStream = 25 };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options,
            TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactDeclaredIndexFitsItsStageOrLifetimeLimit(bool lifetime)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xref-flate-letter.pdf"));
        using var source = new MemoryStream(bytes);
        var options = lifetime ? new PdfOpenOptions { MaxLifetimeContentBytes = 25 }
            : new PdfOpenOptions { MaxContentBytesPerStream = 25 };
        using var document = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OrdinaryVectorContentRetainsItsDecodedQuotaClassification()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentBytesPerStream = 35 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    private static void AssertLetter(string fixture)
        => AssertLetter(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));

    private static void AssertLetter(byte[] bytes)
    {
        using (var oracle = OracleDocument.Open(bytes))
        {
            Assert.Equal(1, oracle.NumberOfPages);
            var box = Assert.IsType<ArrayToken>(oracle.GetPage(1).Dictionary.Data["MediaBox"]);
            Assert.Equal(new[] { 0d, 0d, 612d, 792d }, box.Data.Select(value => Assert.IsType<NumericToken>(value).Data));
        }
        PdfPageInfo detached;
        using (var source = new MemoryStream(bytes))
        using (var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(1, document.PageCount);
            Assert.Null(document.GetDocumentInfo(TestContext.Current.CancellationToken));
            detached = document.GetPageInfo(0, TestContext.Current.CancellationToken);
        }
        Assert.Equal(0, detached.PageIndex);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), detached.MediaBox);
    }
}
