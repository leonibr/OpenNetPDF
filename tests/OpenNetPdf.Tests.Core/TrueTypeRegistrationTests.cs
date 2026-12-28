using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TrueTypeRegistrationTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void FontSourceInvalidReadCountsAreIOException(int mode)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new InvalidReadFontSource(mode);
        Assert.Throws<IOException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    private sealed class InvalidReadFontSource(int mode) : MemoryStream
    {
        public override int Read(Span<byte> buffer) => mode < 0 ? -1 : buffer.Length + 1;
    }

    [Theory]
    [InlineData(390, 0)]
    [InlineData(364, 1)]
    public void CoherentRequiredMaxpZoneAndHheaReservedFieldsMustFollowTheirDefinedValues(int field, ushort value)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(field, 2), value);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal(field, error.SourceOffset);
    }

    [Theory]
    [InlineData(false, 283978, true)]
    [InlineData(false, 283977, false)]
    [InlineData(true, 283980, true)]
    [InlineData(true, 283979, false)]
    public void FixedFreshFontWorkflowHasObservedWorkAdmissionBoundary(bool lifetime, long cap, bool accepted)
    {
        // Metrics-epoch public48-probe observation09bd5b; configured admission, not private counter.
        // Accepted01 historical261549/261551 remains preserved in its frozen observation/receipt.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxWorkPerOperation = lifetime ? 10000000 : cap,
            MaxLifetimeWork = lifetime ? cap : 100000000
        });
        using var source = new MemoryStream(bytes, writable: false);
        if (accepted) Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("EmbedTrueTypeFont", error.Operation);
            Assert.Equal(lifetime ? "MaxLifetimeWork" : "MaxWorkPerOperation", error.LimitName);
        }
    }

    [Theory]
    [InlineData(20, 34521, 4, 20)]
    [InlineData(168, 53, 4, 284)]
    [InlineData(200, 1071, 4, 504)]
    [InlineData(32338, 29, 2, 32338)]
    [InlineData(33448, 267, 2, 33448)]
    [InlineData(1804, 65535, 2, 1804)]
    [InlineData(384, 0, 2, 384)]
    public void CoherentRequiredTableContradictionsRefuseAtTheirSpecificFields(int field, uint value, int width, int expected)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        if (width == 4) System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(field, 4), value);
        else System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(field, 2), (ushort)value);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal(expected, error.SourceOffset);
    }

    [Fact]
    public void CoherentTwoCompositeCycleIsDetectedBeforeDepthInventory()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6872, 2), 89);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14500, 2), 2);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal(14500, error.SourceOffset);
    }

    [Theory]
    [InlineData(0, 0x4f54544f)]
    [InlineData(0, 0x74746366)]
    [InlineData(284, 0x00020000)]
    [InlineData(340, 0x00020000)]
    [InlineData(376, 0x00005000)]
    public void KnownUnsupportedContainerAndRequiredTableVersionsHavePreciseOffsets(int field, uint value)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(field, 4), value);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal(field, error.SourceOffset);
    }

    [Fact]
    public void SupportedPostVersionThreeAndNegativeCompositeContourCountRemainLegal()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(33416, 4), 0x00030000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6860, 2), 65534);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void MissingRequestedCharacterIsAValidRegistrationMappingZero()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1906, 2), 0);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(320)]
    [InlineData(6862)]
    public void CoherentBoundingBoxMinimumCannotExceedItsMaximum(int field)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(field, 2), 32767);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(field, error.SourceOffset);
    }

    [Fact]
    public void FontCallbacksCannotReenterOrDisposeTheActiveBuilder()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        using var inner = new MemoryStream(bytes, writable: false);
        var fired = false;
        using var source = new CanReadCallbackStream(bytes, () =>
        {
            fired = true;
            Assert.Throws<InvalidOperationException>(() => builder.EmbedTrueTypeFont(inner, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Throws<InvalidOperationException>(() => builder.Dispose());
        });
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(fired); Assert.Equal(0, inner.Position);
    }

    [Fact]
    public void DisposedBuilderRefusesFontRegistrationBeforeSourceQuery()
    {
        var builder = PdfDocumentBuilder.Create(); builder.Dispose();
        var queries = 0;
        using var source = new CanReadCallbackStream([], () => queries++);
        Assert.Throws<ObjectDisposedException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(0, queries);
    }

    [Fact]
    public void OwnedSuccessfulRegistrationDisposesSourceExactlyOnce()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        var source = new CountDisposeFontSource(bytes);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(1, source.DisposeCalls); Assert.False(source.CanRead);
    }

    [Fact]
    public void OwnedReadFailureRemainsPrimaryWhenCleanupAlsoThrows()
    {
        using var builder = PdfDocumentBuilder.Create();
        var failure = new IOException("controlled primary input fault");
        var source = new CombinedFaultFontSource(() => throw failure);
        Assert.Same(failure, Assert.Throws<IOException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, TestContext.Current.CancellationToken)));
        Assert.Equal(true, failure.Data["PdfLibrary.CleanupFailed"]); Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void OwnedReadCancellationKeepsExactTokenWhenCleanupAlsoThrows()
    {
        using var builder = PdfDocumentBuilder.Create();
        using var cancel = new CancellationTokenSource();
        var source = new CombinedFaultFontSource(cancel.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, cancel.Token));
        Assert.Equal(cancel.Token, error.CancellationToken);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]); Assert.Equal(1, source.DisposeCalls);
    }

    private sealed class CombinedFaultFontSource(Action read) : MemoryStream
    {
        public int DisposeCalls;
        public override int Read(Span<byte> buffer) { read(); return 0; }
        protected override void Dispose(bool disposing) { if (disposing) { DisposeCalls++; throw new IOException("controlled secondary cleanup fault"); } }
    }

    private sealed class CountDisposeFontSource(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public int DisposeCalls;
        protected override void Dispose(bool disposing) { if (disposing) DisposeCalls++; base.Dispose(disposing); }
    }

    [Fact]
    public void CoherentVariableFontTableIsUnsupportedByStaticRegistration()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        "fvar"u8.CopyTo(bytes.AsSpan(28, 4));
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(28, error.SourceOffset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FontWorkGuardsReachOwnedValidationAfterTrueEof(bool lifetime)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxWorkPerOperation = lifetime ? 10000000 : 120000,
            MaxLifetimeWork = lifetime ? 120000 : 100000000
        });
        using var source = new EofTrackedFontSource(bytes);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(source.EofReached);
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(lifetime ? "MaxLifetimeWork" : "MaxWorkPerOperation", error.LimitName);
    }

    [Fact]
    public void FailedValidationDoesNotRefundLifetimeWork()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeWork = 120000 });
        using var first = new EofTrackedFontSource(bytes);
        var firstError = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(first, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(first.EofReached); Assert.Equal("MaxLifetimeWork", firstError.LimitName);
        using var second = new EofTrackedFontSource(bytes);
        var secondError = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(second, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeWork", secondError.LimitName); Assert.False(second.EofReached);
    }

    private sealed class EofTrackedFontSource(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public bool EofReached;
        public override int Read(Span<byte> buffer) { var read = base.Read(buffer); EofReached |= read == 0; return read; }
    }

    [Theory]
    [InlineData(140096, true)]
    [InlineData(140095, false)]
    public void FontValidationChargesAllLiveLogicalInventoriesBeforeAllocation(long limit, bool accepted)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // GID201: existingbuilder4096 + program/metadata/quarantine73856 + fixed43584 + E256*32 + P81*128 =140096.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = limit });
        using var source = new ShortNonseekFontSource(bytes, 0);
        if (accepted) Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        }
        Assert.True(source.EofReached);
    }

    [Theory]
    [InlineData(17, 268, true)]
    [InlineData(16, 268, false)]
    [InlineData(17, 267, false)]
    public void FontTableAndGlyphLimitsApplyToActualInventories(int tables, int glyphs, bool accepted)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var limits = new PdfFontOptions { MaxTables = tables, MaxGlyphs = glyphs };
        if (accepted) Assert.NotNull(builder.EmbedTrueTypeFont(source, limits, TestContext.Current.CancellationToken));
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, limits, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal(tables == 16 ? "MaxTables" : "MaxGlyphs", error.LimitName);
        }
    }

    [Fact]
    public void FontLimitCountsOnlySuccessfullyRegisteredFonts()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFonts = 1 });
        using var first = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(first, cancellationToken: TestContext.Current.CancellationToken));
        using var second = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(second, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxFonts", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(0, second.Position);
    }

    [Fact]
    public void FontInputConsumesCurrentPositionThroughShortReadsWithoutSeeking()
    {
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var bytes = new byte[font.Length + 7]; font.CopyTo(bytes, 7);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new ShortNonseekFontSource(bytes, 7);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(source.EofReached); Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(46016, true)]
    [InlineData(46015, false)]
    public void FontInputLimitRequiresTrueEofIncludingTheQuarantineProbe(int limit, bool accepted)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        using var source = new ShortNonseekFontSource(bytes, 0);
        if (accepted)
        {
            Assert.NotNull(builder.EmbedTrueTypeFont(source, new PdfFontOptions { MaxInputBytes = limit }, TestContext.Current.CancellationToken));
            Assert.True(source.EofReached);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { MaxInputBytes = limit }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxInputBytes", error.LimitName); Assert.False(source.EofReached);
        }
    }

    [Fact]
    public void FontOptionsAndPreCancellationAreValidatedBeforeQueryingSource()
    {
        using var builder = PdfDocumentBuilder.Create();
        var calls = 0;
        using var source = new CanReadCallbackStream([], () => calls++);
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { MaxTables = 0 }, TestContext.Current.CancellationToken));
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: cancel.Token));
        Assert.Equal(cancel.Token, error.CancellationToken); Assert.Equal(0, calls);
    }

    [Fact]
    public void FontReadCancellationPreservesExactCallerToken()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        using var cancel = new CancellationTokenSource();
        using var source = new ReadCallbackFontSource(bytes, cancel.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: cancel.Token));
        Assert.Equal(cancel.Token, error.CancellationToken); Assert.True(source.Fired);
    }

    [Fact]
    public void FontReadPreservesSourceExceptionIdentity()
    {
        using var builder = PdfDocumentBuilder.Create();
        var failure = new IOException("controlled font input failure");
        using var source = new ReadCallbackFontSource([], () => throw failure);
        Assert.Same(failure, Assert.Throws<IOException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken)));
    }

    private sealed class ReadCallbackFontSource(byte[] bytes, Action callback) : MemoryStream(bytes, writable: false)
    {
        public bool Fired;
        public override int Read(Span<byte> buffer) { Fired = true; callback(); return base.Read(buffer); }
    }

    private sealed class ShortNonseekFontSource : MemoryStream
    {
        public bool EofReached;
        public ShortNonseekFontSource(byte[] bytes, int start) : base(bytes, writable: false) { base.Position = start; }
        public override bool CanSeek => false;
        public override long Length => throw new InvalidOperationException("Length must not be queried.");
        public override long Position { get => throw new InvalidOperationException("Position must not be queried."); set => throw new InvalidOperationException("Position must not be set."); }
        public override long Seek(long offset, SeekOrigin origin) => throw new InvalidOperationException("Seek must not be called.");
        public override int Read(Span<byte> buffer) { var read = base.Read(buffer[..Math.Min(buffer.Length, 13)]); EofReached |= read == 0; return read; }
    }

    [Fact]
    public void CoherentOptionalNonUnicodeSubtableStillRequiresItsOwnedHeaderExtent()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1580, 2), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(1584, 4), 718);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2294, 2), 0);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(1584, error.SourceOffset);
    }

    [Fact]
    public void OwnedSuccessfulParseDisposeFailurePreservesIdentityAndDoesNotPublishFont()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFonts = 1 });
        var failure = new IOException("controlled owned font disposal");
        var source = new DisposeFailureFontSource(bytes, failure);
        Assert.Same(failure, Assert.Throws<IOException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, TestContext.Current.CancellationToken)));
        Assert.Equal(1, source.DisposeCalls);
        using var replacement = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(replacement, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OwnedMalformedParseKeepsPrimaryErrorAndRecordsCleanupFailure()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        bytes[34520] ^= 1;
        using var builder = PdfDocumentBuilder.Create();
        var source = new DisposeFailureFontSource(bytes, new IOException("controlled cleanup failure"));
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal(16, error.SourceOffset);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]); Assert.Equal(1, source.DisposeCalls);
    }

    private sealed class DisposeFailureFontSource(byte[] bytes, IOException failure) : MemoryStream(bytes, writable: false)
    {
        public int DisposeCalls;
        protected override void Dispose(bool disposing) { if (disposing) { DisposeCalls++; throw failure; } }
    }

    [Fact]
    public void CoherentUnsupportedPostVersionIsRefusedAtItsVersionField()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(33416, 4), 0x00025000);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(33416, error.SourceOffset);
    }

    [Fact]
    public void CoherentSupportedUnicodeMappingsMustAgree()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var bytes = new byte[original.Length + 1420];
        original.CopyTo(bytes, 0);
        original.AsSpan(1576, 720).CopyTo(bytes.AsSpan(original.Length));
        original.AsSpan(1596, 700).CopyTo(bytes.AsSpan(original.Length + 720));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(original.Length + 16, 4), 720);
        // Independent directory entry76 owns cmap. Old unused bytes remain checksum-covered.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(84, 4), (uint)original.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(88, 4), 1420);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(original.Length + 1030, 2), 2);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation);
    }

    [Fact]
    public void CoherentUnicodeCmapSentinelMustStartAtFFFF()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Format4 last start field1596+16+2*31+2*30=1734, end remainsFFFF.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1734, 2), 65534);
        // Delta2 makes both mapped glyphs valid0/1, isolating the sentinel shape.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1796, 2), 2);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(1734, error.SourceOffset);
    }

    [Fact]
    public void CoherentPostScriptNameCannotContainAPdfNameDelimiter()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(32836, 2), '/');
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(32836, error.SourceOffset);
    }

    [Fact]
    public void CoherentUnicodeCmapCannotMapACharacterBeyondGlyphInventory()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Shared Unicode format4, A code65: range-word1804+88+2*(65-58)=1906.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1906, 2), 268);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(1906, error.SourceOffset);
    }

    [Fact]
    public void CoherentUnicodeCmapMustHaveAnEvenSegmentCountField()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1602, 2), 61);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(1602, error.SourceOffset);
    }

    [Fact]
    public void CoherentCompositePointAttachmentCannotAddressOutsideParentPoints()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // GID2 second component: WORD args, point attachment, impossible parent point65535.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6876, 2), 5);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6880, 2), 65535);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(6880, error.SourceOffset);
    }

    [Fact]
    public void CoherentInstructionsCannotExceedMaxpByteInventory()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(402, 2), 0);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(402, error.SourceOffset);
    }

    [Fact]
    public void CoherentExpandedCompositePointsCannotExceedMaxpInventory()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(386, 2), 1);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(386, error.SourceOffset);
    }

    [Fact]
    public void CoherentCompositeCannotContainItself()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // GID2's first component references GID2, with all checksums repaired.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6872, 2), 2);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(6872, error.SourceOffset);
    }

    [Fact]
    public void FontWorkAdmissionUsesTheResourceFeatureAndExactPublicLimit()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 1023 });
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal("MaxWorkPerOperation", error.LimitName);
    }

    [Fact]
    public void CoherentCompositeComponentMustReferenceAnExistingGlyph()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // First compositeGID2[6860,6884): firstchildfield6872=1 -> outside268glyphs.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6872, 2), 268);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(6872, error.SourceOffset);
    }

    [Fact]
    public void CoherentNumericalPointCoordinatesMustAgreeWithSimpleGlyphBoundingBox()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // First H X-delta8473 changes90->255, shifts all Xpoints+165; stored xMin8410 remains90.
        bytes[8473] = 255;
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(8410, error.SourceOffset);
    }

    [Fact]
    public void HeaderOnlyZeroContourGlyphIsAValidStaticFontBody()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var original = bytes.AsSpan(6688, 25562).ToArray();
        var offsets = new int[269];
        for (var i = 0; i < offsets.Length; i++)
            offsets[i] = 2 * System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(6148 + 2 * i, 2));
        bytes.AsSpan(6688, 25562).Clear();
        var cursor = 0;
        for (var gid = 0; gid < 268; gid++)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6148 + 2 * gid, 2), (ushort)(cursor / 2));
            if (gid == 0) cursor += 10; // Independent normative simple header: contours0,bbox0; nothing follows.
            else
            {
                var length = offsets[gid + 1] - offsets[gid];
                original.AsSpan(offsets[gid], length).CopyTo(bytes.AsSpan(6688 + cursor)); cursor += length;
            }
        }
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6684, 2), (ushort)(cursor / 2));
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CoherentMaxpSimplePointMaximumCannotUnderstateActualGlyphInventory()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // maxp@376 maxPoints382 originally81; approved nonempty simple glyphs exceed1.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(382, 2), 1);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(382, error.SourceOffset);
    }

    [Fact]
    public void CoherentSimpleCoordinatesMustFitDeclaredGlyphSpan()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // H12 flags become on-curve/word-x/word-y:48coordinatebytes, only23remain@8473.
        bytes.AsSpan(8461, 12).Fill(1);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(8473, error.SourceOffset);
    }

    [Fact]
    public void CoherentSimpleFlagRepeatCannotExceedDeclaredContourPoints()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // H has12points/flags start8461; first0x33 addsrepeat andrepeat-byte8462=255.
        bytes[8461] |= 8; bytes[8462] = 255;
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(8462, error.SourceOffset);
    }

    [Fact]
    public void CoherentSimpleGlyphInstructionsCannotEscapeItsLocaSpan()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // H/GID21 occupies[8408,8496); instruction count8420 originally39.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8420, 2), 65535);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(8420, error.SourceOffset);
    }

    [Fact]
    public void CoherentLocaOffsetCannotExtendPastGlyphTable()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // short loca@6148, second offset6150 doubled to131070 exceeds glyf length25562.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6150, 2), 65535);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(6150, error.SourceOffset);
    }

    [Fact]
    public void CoherentHorizontalMetricCountCannotExceedDeclaredGlyphCount()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // hhea@340 numOfLongHorMetrics374:269 contradicts unchanged maxp glyphs268.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(374, 2), 269);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(374, error.SourceOffset);
    }

    [Fact]
    public void CoherentHeadMagicMutationIsMalformedAtDeclaredMagicField()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Pinned head@284, magic field296 should be0x5F0F3CF5.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(296, 4), 0x5f0f3cf4);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(296, error.SourceOffset);
    }

    [Fact]
    public void OverlappingUniqueTableRangesWithCoherentChecksumsAreMalformedAtSecondRange()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Unique GPOS tag remains; its offset field36 changes34616->GDEF34520.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(36, 4), 34520);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(36, error.SourceOffset);
    }

    [Fact]
    public void DuplicateDirectoryTagWithCoherentChecksumsIsMalformedAtSecondTag()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Second directory tag GPOS -> first tag GDEF; ranges/payloads stay unchanged.
        "GDEF"u8.CopyTo(bytes.AsSpan(28, 4));
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(28, error.SourceOffset);
    }

    [Theory]
    [InlineData(0, 0xfff0)]
    [InlineData(1, 0xfff0)]
    [InlineData(4, 0x0100)]
    public void VersionIgnoredHighRightsOrNoSubsettingRemainEligibleForFullProgram(int version, int flags)
    {
        var bytes = RightsFixture(version, flags);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(2, 0x000c, "UnsupportedFeature")]
    [InlineData(3, 0x000c, "MalformedInput")]
    [InlineData(4, 0x0200, "UnsupportedFeature")]
    [InlineData(4, 0x0001, "MalformedInput")]
    [InlineData(4, 0x0040, "MalformedInput")]
    public void CoherentRightsFlagsDistinguishOlderPermissionsPolicyAndNewerMalformedEncoding(int version, int flags, string code)
    {
        var bytes = RightsFixture(version, flags);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFonts = 1 });
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(416, error.SourceOffset);
        using var valid = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        Assert.NotNull(builder.EmbedTrueTypeFont(valid, cancellationToken: TestContext.Current.CancellationToken));
    }

    private static byte[] RightsFixture(int version, int flags)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(408, 2), (ushort)version);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(416, 2), (ushort)flags);
        RepairFixtureChecksums(bytes);
        return bytes;
    }

    [Fact]
    public void ChecksumCoherentRestrictedLicenseRefusesRegistrationAsUnsupportedPolicy()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Independently pinned OS/2 v4@408: fsType field416, restricted permission bit1.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(416, 2), 2);
        RepairFixtureChecksums(bytes);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(416, error.SourceOffset);
    }

    private static void RepairFixtureChecksums(byte[] bytes)
    {
        // Trusted unchanged directory layout; this helper never parses product output.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(292, 4), 0);
        for (var i = 0; i < 17; i++)
        {
            var entry = 12 + 16 * i;
            var begin = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(entry + 8, 4));
            var length = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(entry + 12, 4));
            uint checksum = 0;
            for (var at = 0; at < length; at += 4)
            {
                uint word = 0;
                for (var j = 0; j < 4; j++) word = (word << 8) | (at + j < length ? bytes[begin + at + j] : 0u);
                checksum = unchecked(checksum + word);
            }
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(entry + 4, 4), checksum);
        }
        uint whole = 0;
        for (var at = 0; at < bytes.Length; at += 4)
            whole = unchecked(whole + System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at, 4)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(292, 4), unchecked(0xb1b0afba - whole));
    }

    [Fact]
    public void ChangedTablePayloadWithoutUpdatedChecksumIsMalformedAtItsChecksumField()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Independently pinned GDEF payload34520; checksum lives at directory field16.
        bytes[34520] ^= 1;
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(16, error.SourceOffset);
    }

    [Fact]
    public void CanReadCancellationPreservesCallerTokenBeforeExistingFontQuota()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFonts = 1 });
        using var first = new MemoryStream(bytes, writable: false);
        builder.EmbedTrueTypeFont(first, cancellationToken: TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        using var second = new CanReadCallbackStream(bytes, cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => builder.EmbedTrueTypeFont(second, cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    private sealed class CanReadCallbackStream(byte[] bytes, Action callback) : MemoryStream(bytes, writable: false)
    {
        public override bool CanRead { get { callback(); return base.CanRead; } }
    }

    [Fact]
    public void TableDirectoryOffsetOutsideSuppliedProgramIsMalformedAtThatFontField()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // GDEF's first directory offset field20: independent original34520 -> beyond46016.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20, 4), 46020);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation); Assert.Equal(20, error.SourceOffset);
        Assert.True(source.CanRead);
    }

    [Fact]
    public void ApprovedFullStaticFontRegistersWithoutChangingUnusedFontOutput()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        Assert.Equal(46016, bytes.Length);
        Assert.Equal("2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var source = new MemoryStream(bytes, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(font); Assert.True(source.CanRead);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf")), output.ToArray());
    }
}
