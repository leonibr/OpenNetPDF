using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class FilterChainReaderTests
{
    [Fact]
    public void SixtyFourLiveCodecsHonorRaisedFiniteLengthAndExactSummedLifetime()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-flate-64-square.pdf");
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxFilterChainLength = 64, MaxContentBytesPerStream = 729, MaxLifetimeContentBytes = 24480, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxFilterChainLength = 63 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxFilterChainLength", error.LimitName);
    }

    [Fact]
    public void SimultaneousNativeWorkspaceCannotReuseSingleStageAdmission()
    {
        // The shared text pipeline adds32768 default operand storage, a4096
        // decoded-token adapter and8192 retained-token/numeric headroom to the
        // prior one-codec allowance (14 short tokens and8 numbers). Each additional
        // native stage still needs61440 codec bytes plus768 adapter/supplier bytes.
        const long maximum = 130_000 + 32_768 + 4_096 + 8_192;
        using var single = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-hex-flate-square.pdf"));
        using var document = PdfDocument.Open(single, new PdfOpenOptions { MaxAccountedStorageBytes = maximum }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var multiple = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-flate-flate-square.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(multiple,
            new PdfOpenOptions { MaxAccountedStorageBytes = maximum }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
    }

    [Fact]
    public void BothNativeSlotsRetainActivePredictorRowsAndSumPAndR()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-two-predictors-square.pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 47, MaxLifetimeContentBytes = 166, MaxPredictorRowBytes = 47, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var options in new[] { new PdfOpenOptions { MaxLifetimeContentBytes = 165 }, new PdfOpenOptions { MaxPredictorRowBytes = 46 } })
        {
            using var limited = File.OpenRead(path);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, options, TestContext.Current.CancellationToken));
            Assert.Equal(options.MaxPredictorRowBytes == 46 ? "MaxPredictorRowBytes" : "MaxLifetimeContentBytes", error.LimitName);
        }
    }

    [Fact]
    public void EmptyFilterAndParameterArraysPreserveUnfilteredContent()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-empty-square.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 36, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChainSuccessRetainsDeclaredSourceOwnership(bool leaveOpen)
    {
        var source = new ControlledSource(File.ReadAllBytes(Fixture()), () => { });
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken))
            Assert.Equal(1, document.PageCount);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    [Fact]
    public void NativeChainOriginalInvalidDataIdentitySurvivesThrowingSourceCleanup()
    {
        var primary = new InvalidDataException("controlled chain original I/O");
        var source = LongSource(() => throw primary, true);
        var error = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Same(primary, error); Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void NativeChainMidEncodedInputCancellationRetainsExactTokenAndOwnedCleanup()
    {
        using var cancellation = new CancellationTokenSource();
        var source = LongSource(cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.True(source.Fired); Assert.Equal(cancellation.Token, error.CancellationToken); Assert.Equal(1, source.DisposeCalls);
    }

    [Fact]
    public void FiniteChainWorkLimitRefusesDuringActualProcessingAfterEncodedInputWasReached()
    {
        var source = LongSource(() => { });
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxWorkPerOperation = 250000, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.True(source.Fired); Assert.Equal("MaxWorkPerOperation", error.LimitName); Assert.Equal(1, source.DisposeCalls);
    }

    private static ControlledSource LongSource(Action action, bool failCleanup = false)
        => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-predictor-backpressure.pdf")), action, failCleanup);
    private sealed class ControlledSource(byte[] bytes, Action action, bool failCleanup = false) : MemoryStream(bytes)
    {
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (!Fired && origin == SeekOrigin.Begin && offset == 4096) { Fired = true; action(); }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (failCleanup) throw new IOException("controlled chain original cleanup");
        }
    }

    [Theory]
    [InlineData("wrong-filter-entry", "MalformedInput")]
    [InlineData("wrong-parameter-shape", "MalformedInput")]
    [InlineData("short-parameter-slots", "MalformedInput")]
    [InlineData("wrong-parameter-entry", "MalformedInput")]
    [InlineData("ascii-dictionary", "UnsupportedFeature")]
    // This historical fixture names LZW (now supported) after ASCIIHex but supplies zlib bytes.
    [InlineData("unknown-filter", "MalformedInput", "PDF-002")]
    [InlineData("reversed-order", "MalformedInput")]
    [InlineData("fdict", "UnsupportedFeature")]
    [InlineData("trailing", "UnsupportedFeature")]
    [InlineData("second-member", "UnsupportedFeature")]
    [InlineData("truncated", "MalformedInput")]
    [InlineData("upstream-missing-marker", "MalformedInput")]
    [InlineData("upstream-trailing", "UnsupportedFeature")]
    [InlineData("corrupt-adler", "MalformedInput")]
    [InlineData("partial-row", "MalformedInput")]
    [InlineData("invalid-png-tag", "MalformedInput")]
    [InlineData("tag-only", "MalformedInput")]
    [InlineData("nonpositive-predictor", "MalformedInput")]
    [InlineData("wrong-bits", "MalformedInput")]
    public void KnownInvalidChainShapesAndFramesFailWithDeclaredClass(string name, string code, string? featureId = null)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-" + name + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(featureId ?? (code == "MalformedInput" ? "PDF-001" : "PDF-002"), error.FeatureId);
    }

    [Theory]
    [InlineData("tiff-one", 47, 119)]
    [InlineData("tiff-two", 47, 119)]
    [InlineData("tiff-four", 47, 119)]
    [InlineData("tiff-sixteen", 47, 119)]
    [InlineData("tiff-colors-six", 47, 119)]
    [InlineData("png-mixed-10", 53, 131)]
    [InlineData("png-one", 48, 121)]
    [InlineData("png-sixteen", 48, 121)]
    [InlineData("png-colors-six", 48, 121)]
    public void PackedAndTaggedPredictorSlotsPreserveIndependentRequiredOperators(string name, int cap, int lifetime)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-85-" + name + ".pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = cap, MaxLifetimeContentBytes = lifetime, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var options in new[]
        {
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 },
            new PdfOpenOptions { MaxLifetimeContentBytes = lifetime - 1 }
        })
        {
            using var limited = File.OpenRead(path);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, options, TestContext.Current.CancellationToken));
            Assert.Equal(options.MaxContentOperatorsPerPage == 5 ? "MaxContentOperatorsPerPage" : "MaxLifetimeContentBytes", error.LimitName);
        }
    }

    [Fact]
    public void PredictorOutputPreservesUnreadEdgeBytesWhenDownstreamZeroGroupsAreSlower()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-predictor-backpressure.pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }

    [Fact]
    public void AlignedNativePredictorDictionaryChargesInflatedAndReconstructedStages()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-hex-tiff-square.pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 47, MaxLifetimeContentBytes = 119, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxLifetimeContentBytes = 118 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Fact]
    public void IndependentAscii85ThenFlateSquareReopensInDeclaredOrder()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-85-flate-square.pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 47, MaxLifetimeContentBytes = 83, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }

    [Theory]
    [InlineData("chain-flate-flate-square", 47, 83)]
    [InlineData("chain-flate-hex-square", 73, 109)]
    public void MultipleNativeOrNativeThenHexStagesMatchIndependentLiteral(string name, int stageCap, int lifetime)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = stageCap, MaxLifetimeContentBytes = lifetime, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, new PdfOpenOptions
        { MaxLifetimeContentBytes = lifetime - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void CallerRaisedFiniteLengthAdmitsExactChainAndRefusesOneBelow(int depth)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"chain-hex-{depth}-square.pdf");
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxFilterChainLength = depth, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxFilterChainLength = depth - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxFilterChainLength", error.LimitName);
    }

    [Fact]
    public void IndependentHexThenFlateSquareReopensInDeclaredOrder()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-hex-flate-square.pdf");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(path))) Assert.Single(oracle.GetPage(1).Paths);
        using var source = File.OpenRead(path);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 47, MaxLifetimeContentBytes = 83, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var limited = File.OpenRead(path);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }

    [Fact]
    public void IntermediateSeventyThreeAndFinalThirtySixAreIndependentlyAdmittedAndSummed()
    {
        using var source = File.OpenRead(Fixture());
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentBytesPerStream = 73, MaxLifetimeContentBytes = 109, MaxFilterChainLength = 2 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        foreach (var scenario in new[]
        {
            (new PdfOpenOptions { MaxContentBytesPerStream = 72 }, "MaxContentBytesPerStream"),
            (new PdfOpenOptions { MaxLifetimeContentBytes = 108 }, "MaxLifetimeContentBytes"),
            (new PdfOpenOptions { MaxFilterChainLength = 1 }, "MaxFilterChainLength")
        })
        {
            using var limited = File.OpenRead(Fixture());
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited, scenario.Item1, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal(scenario.Item2, error.LimitName);
        }
    }

    [Fact]
    public void IndependentOrderedDoubleHexSquareRequiresSixOperators()
    {
        var expected = System.Text.Encoding.ASCII.GetBytes("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n");
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(File.ReadAllBytes(Fixture())))
        {
            var page = oracle.GetPage(1);
            Assert.Equal(100, page.Width); Assert.Equal(100, page.Height);
            Assert.Single(page.Paths);
        }
        var middle = Convert.ToHexString(expected) + ">";
        Assert.Equal(73, middle.Length);
        using var source = File.OpenRead(Fixture());
        using var document = PdfDocument.Open(source,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var limited = File.OpenRead(Fixture());
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }

    private static string Fixture() => Path.Combine(AppContext.BaseDirectory, "Fixtures", "chain-hex-hex-square.pdf");
}
