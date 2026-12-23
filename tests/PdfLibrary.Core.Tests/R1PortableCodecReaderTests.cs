using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R1PortableCodecReaderTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MaximumLengthAndOverlappingOrFullWindowMatchesSurvivePublicExtraction(bool asynchronous, bool fullWindow)
    {
        var (member, raw) = R1PortableCodecFixtures.MatchVector(fullWindow);
        Assert.Equal(raw, R1PortableCodecFixtures.BclDecode(member));
        using var source = new MemoryStream(R1PortableCodecFixtures.Pdf(member), writable: false);
        var token = TestContext.Current.CancellationToken;
        var options = new PdfOpenOptions { LeaveOpen = true, MaxContentBytesPerStream = raw.Length };
        await using var document = asynchronous
            ? await PdfDocument.OpenAsync(source, options, token)
            : PdfDocument.Open(source, options, token);
        var text = asynchronous ? await document.GetPageTextAsync(0, cancellationToken: token)
            : document.GetPageText(0, cancellationToken: token);
        Assert.Equal("", text.Text);
        Assert.Empty(text.Glyphs);
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OneExtraDecodedByteIsQuarantinedAtThePublicContentLimit(bool asynchronous)
    {
        var (member, raw) = R1PortableCodecFixtures.MatchVector(false);
        using var source = new MemoryStream(R1PortableCodecFixtures.Pdf(member));
        var options = new PdfOpenOptions { MaxContentBytesPerStream = raw.Length - 1 };
        var token = TestContext.Current.CancellationToken;
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(source, options, token))
            : Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, token));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxContentBytesPerStream", error.LimitName);
    }

    [Theory]
    [InlineData("reserved-block")]
    [InlineData("stored-complement")]
    [InlineData("reserved-literal")]
    [InlineData("reserved-distance")]
    [InlineData("uninitialized-history")]
    [InlineData("repeat-first")]
    [InlineData("repeat-overflow")]
    [InlineData("oversubscribed-codes")]
    [InlineData("incomplete-codes")]
    [InlineData("missing-eob")]
    [InlineData("incomplete-literals")]
    [InlineData("advertised-window")]
    public async Task InvalidRfcGrammarHasTheSameSafePublicFailureInBothIoPaths(string variant)
    {
        var pdf = R1PortableCodecFixtures.Pdf(R1PortableCodecFixtures.Malformed(variant));
        using var sync = new MemoryStream(pdf, writable: false);
        using var asyncSource = new MemoryStream(pdf, writable: false);
        var token = TestContext.Current.CancellationToken;
        var first = Assert.Throws<PdfException>(() => PdfDocument.Open(sync, cancellationToken: token));
        var second = await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(asyncSource, cancellationToken: token));
        Assert.Equal("MalformedInput", first.Code);
        Assert.Equal("PDF-001", first.FeatureId);
        Assert.Equal(first.Code, second.Code);
        Assert.Equal(first.FeatureId, second.FeatureId);
    }

    [Fact]
    public async Task SoleEndOfBlockWithUnusedEmptyDistanceAlphabetIsAValidEmptyMember()
    {
        var member = R1PortableCodecFixtures.EmptyDynamic();
        Assert.Empty(R1PortableCodecFixtures.BclDecode(member));
        using var source = new MemoryStream(R1PortableCodecFixtures.Pdf(member));
        await using var document = await PdfDocument.OpenAsync(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("", (await document.GetPageTextAsync(0, cancellationToken: TestContext.Current.CancellationToken)).Text);
    }

    [Fact]
    public void LegalUnusedFinalPaddingBitsDoNotChangeTheDecodedMember()
    {
        var member = R1PortableCodecFixtures.EmptyDynamic();
        // The independently assembled dynamic member ends after bit 330. The
        // remaining six bits in its final Deflate byte are unspecified padding.
        member[^5] |= 0xfc;
        Assert.Empty(R1PortableCodecFixtures.BclDecode(member));
        Assert.Empty(InflateOneByteAtATime(member, 0));
    }

    [Fact]
    public void EmptyDestinationPreservesPendingLiteralRatherThanClaimingCompletion()
    {
        var (member, raw) = R1PortableCodecFixtures.MatchVector(false);
        using var engine = new PortableZlibInflater(() => { });
        var status = engine.Process(member, [], out var consumed, out var written);
        Assert.Equal(0, written);
        Assert.NotEqual(PortableZlibStatus.Finished, status);
        var output = new byte[raw.Length];
        status = engine.Process(member.AsSpan(consumed), output, out var remaining, out written);
        Assert.Equal(PortableZlibStatus.Finished, status);
        Assert.Equal(member.Length, consumed + remaining);
        Assert.Equal(raw.Length, written);
        Assert.Equal(raw, output);
    }

    [Fact]
    public void EmptyStoredBlocksStillReachCheckpointsWithNoOutputCapacity()
    {
        using var member = new MemoryStream();
        member.Write(new byte[] { 0x78, 0x01 });
        for (var block = 0; block < 1024; block++) member.Write(new byte[] { 0, 0, 0, 255, 255 });
        member.Write(new byte[] { 1, 0, 0, 255, 255, 0, 0, 0, 1 });
        var checkpoints = 0;
        using var engine = new PortableZlibInflater(() => checkpoints++);
        var status = engine.Process(member.ToArray(), [], out var consumed, out var written);
        Assert.Equal(PortableZlibStatus.Finished, status);
        Assert.Equal(member.Length, consumed);
        Assert.Equal(0, written);
        Assert.True(checkpoints > 1, "Controlled empty-block work must reach checkpoints after entry.");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DecoderStopsExactlyAtTrailerAndDisposalAbandonsWithoutReading(bool asynchronous, bool leaveOpen)
    {
        var (member, raw) = R1PortableCodecFixtures.MatchVector(false);
        using var source = new MemoryStream([.. member, 0x42], writable: false);
        var codec = new PortableZlibDecoderStream(source, leaveOpen, () => { });
        using var target = new MemoryStream();
        if (asynchronous) await codec.CopyToAsync(target, TestContext.Current.CancellationToken);
        else codec.CopyTo(target);
        Assert.Equal(raw, target.ToArray());
        Assert.Equal(member.Length, source.Position);
        if (asynchronous) { await codec.DisposeAsync(); await codec.DisposeAsync(); }
        else { codec.Dispose(); codec.Dispose(); }
        Assert.Equal(leaveOpen, source.CanRead);
        if (leaveOpen) Assert.Equal(0x42, source.ReadByte());

        using var abandonedSource = new MemoryStream(member, writable: false);
        var abandoned = new PortableZlibDecoderStream(abandonedSource, true, () => { });
        if (asynchronous) await abandoned.DisposeAsync();
        else abandoned.Dispose();
        Assert.Equal(0, abandonedSource.Position);
    }

    [Theory]
    [InlineData("stored-vector")]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    public void EveryBlockFormCanSuspendAtEveryInputByteAndOutputByte(string fixture)
    {
        var member = R1PortableCodecFixtures.FirstStream(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", $"flate-{fixture}.pdf")));
        var expected = R1PortableCodecFixtures.BclDecode(member);
        Assert.Equal(expected, InflateOneByteAtATime(member, expected.Length));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuspendedMatchesPreserveHistoryAcrossOneByteDestinationSpans(bool fullWindow)
    {
        var (member, expected) = R1PortableCodecFixtures.MatchVector(fullWindow);
        Assert.Equal(expected, InflateOneByteAtATime(member, expected.Length));
    }

    [Fact]
    public void InflaterCheckpointPreservesExactCancellationIdentity()
    {
        var (member, _) = R1PortableCodecFixtures.MatchVector(true);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var primary = new OperationCanceledException(cancellation.Token);
        using var engine = new PortableZlibInflater(() => throw primary);
        var actual = Assert.Throws<OperationCanceledException>(() =>
            engine.Process(member, new byte[1024], out _, out _));
        Assert.Same(primary, actual);
    }

    private static byte[] InflateOneByteAtATime(byte[] member, int expectedLength)
    {
        using var engine = new PortableZlibInflater(() => { });
        using var decoded = new MemoryStream();
        var offset = 0;
        var output = new byte[1];
        var bound = checked((member.Length + expectedLength + 1) * 32);
        for (var call = 0; call < bound; call++)
        {
            var status = engine.Process(member.AsSpan(offset, Math.Min(1, member.Length - offset)), output,
                out var consumed, out var written);
            Assert.InRange(consumed, 0, Math.Min(1, member.Length - offset));
            Assert.InRange(written, 0, 1);
            offset += consumed;
            decoded.Write(output.AsSpan(0, written));
            Assert.True(decoded.Length <= expectedLength);
            if (status == PortableZlibStatus.Finished)
            {
                Assert.Equal(member.Length, offset);
                return decoded.ToArray();
            }
            Assert.False(status == PortableZlibStatus.NeedInput && offset == member.Length,
                "A complete member requested input after its last byte.");
        }
        throw new InvalidDataException("Incremental inflate did not finish within its finite progress bound.");
    }
}
