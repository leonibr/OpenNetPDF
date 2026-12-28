using OracleDocument = UglyToad.PdfPig.PdfDocument;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TrueTypeTextWriterTests
{
    [Theory]
    [InlineData(PdfContentCompression.None, false, 1580122, true)]
    [InlineData(PdfContentCompression.None, false, 1580121, false)]
    [InlineData(PdfContentCompression.None, true, 2257446, true)]
    [InlineData(PdfContentCompression.None, true, 2257445, false)]
    [InlineData(PdfContentCompression.Flate, false, 1594719, true)]
    [InlineData(PdfContentCompression.Flate, false, 1594718, false)]
    [InlineData(PdfContentCompression.Flate, true, 2272043, true)]
    [InlineData(PdfContentCompression.Flate, true, 2272042, false)]
    public void ObservedDenseSaveWorkBoundaryReachesSave(PdfContentCompression compression, bool lifetime, long cap, bool accepted)
    {
        // Managed fixed-Huffman output is 2,094 bytes shorter for this input.
        // Each encoded byte is charged for count-pass inspection, emit-pass
        // inspection and the output copy: 3 * 2,094 = 6,282 fewer work units.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxWorkPerOperation = lifetime ? 10000000 : cap,
            MaxLifetimeWork = lifetime ? cap : 100000000
        });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var text = new string('H', 4096);
        for (var i = 0; i < 32; i++) page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        if (accepted)
        {
            var report = builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
            Assert.Equal(output.Length, report.BytesWritten);
            Assert.Equal(10, ReadClassicObjects(System.Text.Encoding.Latin1.GetString(output.ToArray())).Count);
            if (compression == PdfContentCompression.None) Assert.Equal(575249, output.Length);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("Save", error.Operation);
            Assert.Equal(lifetime ? "MaxLifetimeWork" : "MaxWorkPerOperation", error.LimitName);
            Assert.Equal("PDF-080", error.FeatureId); // The Save work ceiling uses the resource-limit diagnostic.
        }
    }

    [Theory]
    [InlineData(PdfContentCompression.None, true)]
    [InlineData(PdfContentCompression.None, false)]
    [InlineData(PdfContentCompression.Flate, true)]
    [InlineData(PdfContentCompression.Flate, false)]
    public void ExternallyObservedTotalOutputBoundaryIncludesXrefAndTrailer(PdfContentCompression compression, bool accepted)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        { MaxWorkPerOperation = 100_000_000, MaxLifetimeWork = 100_000_000 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var text = new string('H', 4096);
        for (var i = 0; i < 32; i++) page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken);
        using var baseline = new MemoryStream();
        var baselineReport = builder.Save(baseline, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        Assert.Equal(baseline.Length, baselineReport.BytesWritten);
        var cap = baseline.Length - (accepted ? 0 : 1);
        using var output = new MemoryStream();
        if (accepted)
        {
            var report = builder.Save(output, new PdfSaveOptions { ContentCompression = compression, MaxOutputBytes = cap }, TestContext.Current.CancellationToken);
            Assert.Equal(cap, output.Length); Assert.Equal(cap, report.BytesWritten);
            Assert.Equal(baseline.ToArray(), output.ToArray());
            if (compression == PdfContentCompression.None)
                Assert.Equal("036F897E1A47422B72940471E489C0E817B67915AA1177E7AB14AB384E1EA5DA",
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(output.ToArray())));
            Assert.Equal(10, ReadClassicObjects(System.Text.Encoding.Latin1.GetString(output.ToArray())).Count);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, new PdfSaveOptions { ContentCompression = compression, MaxOutputBytes = cap }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("Save", error.Operation);
            Assert.Equal("MaxOutputBytes", error.LimitName);
            Assert.Equal("PDF-080", error.FeatureId); // Output quota exhaustion uses the resource-limit diagnostic.
            Assert.InRange(output.Length, 1, cap);
        }
    }

    [Theory]
    [InlineData(283996)]
    [InlineData(283995)]
    public void ObservedConfiguredWorkflowLifetimeWorkBoundaryReachesDrawText(long cap)
    {
        // Frozen public24-probe observation, not a private counter or native CPU measure.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeWork = cap });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        if (cap == 283996) page.DrawText(font, "H A!", 40, 700, 12, TestContext.Current.CancellationToken);
        else
        {
            var error = Assert.Throws<PdfException>(() => page.DrawText(font, "H A!", 40, 700, 12, TestContext.Current.CancellationToken));
            Assert.Equal("MaxLifetimeWork", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("DrawText", error.Operation);
        }
        var exhausted = Assert.Throws<PdfException>(() => page.DrawText(font, "", 0, 0, 12, TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeWork", exhausted.LimitName);
    }

    [Theory]
    [InlineData(146704)]
    [InlineData(146703)]
    public void OwnedTextStorageAdmissionUsesActualLiveCapacitiesWithoutCommittingFailedRun(long cap)
    {
        // Retained builder/font/program/slot/page78544; first4096run17856;
        // six more exact128+B(4096,2)=8384 commands =>146704 logical bytes.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = cap });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var text = new string('H', 4096);
        for (var i = 0; i < 6; i++) page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken);
        if (cap == 146704)
        {
            page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken);
            var error = Assert.Throws<PdfException>(() => page.DrawText(font, "H", 0, 700, 1, TestContext.Current.CancellationToken));
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken));
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("DrawText", error.Operation);
            page.DrawText(font, "H", 0, 700, 1, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void TextCommandLimitIncludesEarlierVectorCommandsWithoutPartialActivation()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxContentCommandsPerPage = 1 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.EndPath(TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentCommandsPerPage", error.LimitName); Assert.Equal("DrawText", error.Operation);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions(), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Font", System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(PdfContentCompression.None, 95886)]
    [InlineData(PdfContentCompression.None, 95885)]
    [InlineData(PdfContentCompression.Flate, 95934)]
    [InlineData(PdfContentCompression.Flate, 95933)]
    public void LifetimeContentIncludesBothFullFontMapAndCmapPasses(PdfContentCompression compression, long cap)
    {
        // Font/map/CMap47919 bytes perpass; public H pagecontent48 bytes.
        // Existing None pagepolicy counts one48; Flate feeds both48-byte passes.
        var expected = compression == PdfContentCompression.None ? 95886 : 95934;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeContentBytes = cap });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        if (cap == expected) builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken));
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("Save", error.Operation);
        }
    }

    [Theory]
    [InlineData(PdfContentCompression.None, 46016)]
    [InlineData(PdfContentCompression.None, 46015)]
    [InlineData(PdfContentCompression.Flate, 46016)]
    [InlineData(PdfContentCompression.Flate, 46015)]
    public void FullFontStreamUsesExactLogicalProgramLengthBoundary(PdfContentCompression compression, long cap)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxContentBytesPerStream = cap });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        if (cap == 46016) builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken));
            Assert.Equal("MaxContentBytesPerStream", error.LimitName); Assert.Equal("Save", error.Operation);
            Assert.Equal("PDF-080", error.FeatureId); Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FontProgramWritePreservesIoOrExactCancellationOverOwnedCleanup(bool cancel)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        var primary = new IOException("Fixed owned-font-program output failure.");
        var cleanup = new IOException("Fixed owned-output cleanup failure.");
        var destination = new FontPhaseStream(() => { if (cancel) cancellation.Cancel(); else throw primary; }, cleanup);
        if (cancel)
        {
            var error = Assert.Throws<OperationCanceledException>(() => builder.Save(destination, new PdfSaveOptions { LeaveOpen = false }, cancellation.Token));
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
        }
        else
        {
            var error = Assert.Throws<IOException>(() => builder.Save(destination, new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Same(primary, error); Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
        }
        Assert.True(destination.Fired); Assert.Equal(1, destination.DisposeCalls);
        using var retry = new MemoryStream();
        builder.Save(retry, new PdfSaveOptions(), TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(retry.ToArray());
        Assert.Equal("H", oracle.GetPage(1).Text);
    }

    [Fact]
    public void FontProgramOutputCallbackCannotReenterDrawOrDisposeOwner()
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var destination = new FontPhaseStream(() =>
        {
            Assert.Throws<InvalidOperationException>(() => page.DrawText(font, "A", 40, 700, 12, TestContext.Current.CancellationToken));
            Assert.Throws<InvalidOperationException>(() => builder.Dispose());
        });
        builder.Save(destination, new PdfSaveOptions(), TestContext.Current.CancellationToken);
        Assert.True(destination.Fired);
        using var oracle = OracleDocument.Open(destination.Bytes);
        Assert.Equal("H", oracle.GetPage(1).Text);
    }

    private sealed class FontPhaseStream(Action onProgram, IOException? cleanup = null) : Stream
    {
        private readonly MemoryStream inner = new();
        internal bool Fired { get; private set; }
        internal int DisposeCalls { get; private set; }
        internal byte[] Bytes => inner.ToArray();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            // FontFile2 first full1024-byte program block begins sfnt1.0/tablecount17.
            if (!Fired && buffer.Length == 1024 && buffer[0] == 0 && buffer[1] == 1 && buffer[2] == 0 && buffer[3] == 0 && buffer[4] == 0 && buffer[5] == 17)
            { Fired = true; onProgram(); }
            inner.Write(buffer);
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeCalls++; inner.Dispose(); if (cleanup is not null) throw cleanup; }
            base.Dispose(disposing);
        }
    }

    [Theory]
    [InlineData(PdfContentCompression.None)]
    [InlineData(PdfContentCompression.Flate)]
    public void TextPreservesTransformAndRestoredStateForFollowingCommands(PdfContentCompression compression)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.SaveGraphicsState(TestContext.Current.CancellationToken);
        page.Transform(2, 0, 0, 2, 10, 20, TestContext.Current.CancellationToken);
        page.DrawText(font, "H", 40, 100, 12, TestContext.Current.CancellationToken);
        page.RestoreGraphicsState(TestContext.Current.CancellationToken);
        page.DrawText(font, "A", 40, 100, 12, TestContext.Current.CancellationToken);
        page.MoveTo(10, 10, TestContext.Current.CancellationToken);
        page.LineTo(20, 10, TestContext.Current.CancellationToken);
        page.LineTo(20, 20, TestContext.Current.CancellationToken);
        page.ClosePath(TestContext.Current.CancellationToken);
        page.Fill(PdfFillRule.Nonzero, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(output.ToArray());
        var letters = oracle.GetPage(1).Letters;
        Assert.Equal(2, letters.Count);
        Assert.Equal(90d, letters[0].StartBaseLine.X, 6); Assert.Equal(220d, letters[0].StartBaseLine.Y, 6);
        Assert.Equal(40d, letters[1].StartBaseLine.X, 6); Assert.Equal(100d, letters[1].StartBaseLine.Y, 6);
    }

    [Fact]
    public void MultipleFontsUseFirstDrawOrderAndOwnedMetricsAfterCallerMutation()
    {
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var changed = original.ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(changed.AsSpan(508, 2), 700); // GID1 A advance700 instead668.
        RepairFixtureChecksums(changed);
        var expectedFirstProgram = original.ToArray();
        var expectedSecondProgram = changed.ToArray();
        using var builder = PdfDocumentBuilder.Create();
        using var firstSource = new MemoryStream(original, writable: false);
        using var secondSource = new MemoryStream(changed, writable: false);
        var first = builder.EmbedTrueTypeFont(firstSource, cancellationToken: TestContext.Current.CancellationToken);
        var second = builder.EmbedTrueTypeFont(secondSource, cancellationToken: TestContext.Current.CancellationToken);
        original.AsSpan().Clear(); changed.AsSpan().Clear(); // Caller input cannot change either owned program/metrics.
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(second, "A", 40, 700, 12, TestContext.Current.CancellationToken);
        page.DrawText(first, "A", 40, 650, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        var emitted = System.Text.Encoding.Latin1.GetString(output.ToArray());
        var f1 = emitted.IndexOf("/F1 12 Tf", StringComparison.Ordinal);
        var f2 = emitted.IndexOf("/F2 12 Tf", StringComparison.Ordinal);
        Assert.True(f1 >= 0); Assert.True(f2 >= 0); Assert.True(f1 < f2);
        var objects = ReadClassicObjects(emitted);
        Assert.Equal(16, objects.Count);
        Assert.Equal(2, objects.Values.Count(value => value.Contains("/Subtype /Type0", StringComparison.Ordinal)));
        var pageObject = objects.Values.Single(value => value.Contains("/Type /Page ", StringComparison.Ordinal));
        byte[] UsedProgram(string key)
        {
            string Follow(string obj, string reference)
            {
                var match = System.Text.RegularExpressions.Regex.Match(obj, reference + @"\s*(\d+) 0 R");
                Assert.True(match.Success);
                return objects[int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)];
            }
            var type0 = Follow(pageObject, key);
            var descendant = Follow(type0, @"/DescendantFonts \[");
            var descriptor = Follow(descendant, "/FontDescriptor");
            return StreamBody(Follow(descriptor, "/FontFile2"));
        }
        Assert.Equal(expectedSecondProgram, UsedProgram("/F1"));
        Assert.Equal(expectedFirstProgram, UsedProgram("/F2"));
        using var oracle = OracleDocument.Open(output.ToArray());
        var letters = oracle.GetPage(1).Letters;
        Assert.Equal(48.4d, letters[0].EndBaseLine.X, 6);
        Assert.Equal(48.016d, letters[1].EndBaseLine.X, 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void UnsupportedHMetricShapesRefuseWithoutPretendingUniversalOutlineSupport(int shape)
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        if (shape == 0) program[8461] &= 0xfe; // One off-curve H point.
        if (shape == 1) System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(1920, 2), 2); // Existing composite.
        if (shape == 2)
        {
            program.AsSpan(8481, 12).Clear();
            System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(program.AsSpan(8416, 2), 0); // All H y coordinates0.
        }
        if (shape == 3) program[8478] = 80; // Lower stems110/80, upper95/95; minimum widths differ.
        RepairFixtureChecksums(program);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation);
    }

    [Theory]
    [InlineData(233, 32)]
    [InlineData(0x300, 4)]
    public void SymbolicClassificationUsesWholeRepertoireAndAdobeLatinRatherThanAsciiOnly(int extraCode, int expectedFlags)
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var literals = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "font-literals.json")));
        var rows = literals.RootElement.GetProperty("ascii").EnumerateArray().ToArray();
        program.AsSpan(1596, 700).Clear();
        void U16(int offset, int value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(1596 + offset, 2), unchecked((ushort)value));
        // Independent format4: ASCII glyph array, one extra direct-delta segment, sentinel.
        U16(0, 4); U16(2, 230); U16(6, 6); U16(8, 4); U16(10, 1); U16(12, 2);
        U16(14, 126); U16(16, extraCode); U16(18, 65535);
        U16(22, 32); U16(24, extraCode); U16(26, 65535);
        U16(28, 0); U16(30, 1 - extraCode); U16(32, 1);
        U16(34, 6); U16(36, 0); U16(38, 0);
        for (var i = 0; i < rows.Length; i++) U16(40 + i * 2, rows[i].GetProperty("gid").GetInt32());
        RepairFixtureChecksums(program);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.Contains("/Flags " + expectedFlags.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void InvalidTextScalarsRefuseBeforeFontActivation(int kind)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var x = kind == 0 ? 1000001m : kind == 1 ? 0.0000001m : 40m;
        var size = kind == 2 ? 0m : kind == 3 ? -1m : 12m;
        Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawText(font, "H", x, 700, size, TestContext.Current.CancellationToken));
        page.DrawText(font, "", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Font", System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [Fact]
    public void DisposedOwnerRefusesDrawEvenWithItsFormerFont()
    {
        var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        builder.Dispose();
        Assert.Throws<ObjectDisposedException>(() => page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void UsedFontObjectAdmissionAlsoGuardsLaterPageAndInfoChanges()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxIndirectObjects = 10 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        var pageError = Assert.Throws<PdfException>(() => builder.AddPage(new PdfPageSize(612, 792)));
        Assert.Equal("MaxIndirectObjects", pageError.LimitName);
        var infoError = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = "Must not commit" }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxIndirectObjects", infoError.LimitName);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.Equal(10, ReadClassicObjects(System.Text.Encoding.Latin1.GetString(output.ToArray())).Count);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(1, oracle.NumberOfPages); Assert.Null(oracle.Information.Title);
    }

    [Theory]
    [InlineData(PdfContentCompression.None)]
    [InlineData(PdfContentCompression.Flate)]
    public void Maximum4096CodeUnitRunUsesBoundedSharedFormatter(PdfContentCompression compression)
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var text = new string('H', 4096);
        page.DrawText(font, text, 0, 700, 1, TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => page.DrawText(font, text + "H", 0, 700, 1, TestContext.Current.CancellationToken));
        Assert.Equal("MaxTextCodeUnitsPerRun", error.LimitName);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(text, oracle.GetPage(1).Text);
    }

    [Fact]
    public void LifetimeTextCountsOnlySuccessfulCommandsAndSharesFontAcrossPages()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeTextCodeUnits = 2 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var first = builder.AddPage(new PdfPageSize(612, 792));
        var second = builder.AddPage(new PdfPageSize(612, 792));
        first.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        second.DrawText(font, "A", 40, 700, 12, TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => second.DrawText(font, "!", 40, 700, 12, TestContext.Current.CancellationToken));
        Assert.Equal("MaxLifetimeTextCodeUnits", error.LimitName);
        Assert.Equal("PDF-080", error.FeatureId);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        var objects = ReadClassicObjects(System.Text.Encoding.Latin1.GetString(output.ToArray()));
        var pages = objects.Values.Where(value => value.Contains("/Type /Page ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, pages.Length);
        var refs = pages.Select(value => System.Text.RegularExpressions.Regex.Match(value, @"/F1 (\d+) 0 R").Groups[1].Value).ToArray();
        Assert.NotEmpty(refs[0]); Assert.Equal(refs[0], refs[1]);
        Assert.Single(objects.Values, value => value.Contains("/Subtype /Type0", StringComparison.Ordinal));
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal("H", oracle.GetPage(1).Text); Assert.Equal("A", oracle.GetPage(2).Text);
    }

    [Fact]
    public void SixFontObjectsAreAdmittedAtomicallyAtFirstUse()
    {
        foreach (var cap in new[] { 9, 10 })
        {
            using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxIndirectObjects = cap });
            using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
            var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
            var page = builder.AddPage(new PdfPageSize(612, 792));
            if (cap == 9)
            {
                var error = Assert.Throws<PdfException>(() => page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken));
                Assert.Equal("MaxIndirectObjects", error.LimitName);
            }
            else page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
            using var output = new MemoryStream();
            builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
            var objects = ReadClassicObjects(System.Text.Encoding.Latin1.GetString(output.ToArray()));
            Assert.Equal(cap == 9 ? 3 : 10, objects.Count);
        }
    }

    [Fact]
    public void PreCancelledEmptyDrawHasExactTokenAndNoActivation()
    {
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => page.DrawText(font, "", 0, 0, 12, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        page.DrawText(font, "", 0, 0, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Font", System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(233)]
    [InlineData(0)]
    [InlineData(0xd800)]
    public void UnsupportedTextDoesNotActivateOrConsumeSuccessfulTextUnits(int code)
    {
        var text = new string((char)code, 1);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeTextCodeUnits = 1 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var error = Assert.Throws<PdfException>(() => page.DrawText(font, text, 40, 700, 12, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("DrawText", error.Operation);
        page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal("H", oracle.GetPage(1).Text);
    }

    [Fact]
    public void RequestedZeroMappingRefusesButOtherGlyphCanStillBeDrawn()
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(1906, 2), 0);
        RepairFixtureChecksums(program);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeTextCodeUnits = 1 });
        using var source = new MemoryStream(program, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var error = Assert.Throws<PdfException>(() => page.DrawText(font, "A", 40, 700, 12, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("DrawText", error.Operation);
        page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void EmptyTextAndUnusedRegistrationPreserveBlankBytes()
    {
        using var baseline = PdfDocumentBuilder.Create();
        baseline.AddPage(new PdfPageSize(612, 792));
        using var expected = new MemoryStream();
        baseline.Save(expected, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.Equal(expected.ToArray(), output.ToArray());
    }

    [Fact]
    public void WrongOwnerAndUnterminatedPathRefuseBeforeTextCommit()
    {
        using var builder = PdfDocumentBuilder.Create();
        using var other = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var otherPage = other.AddPage(new PdfPageSize(612, 792));
        Assert.Throws<ArgumentException>(() => otherPage.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken));
        page.MoveTo(0, 0, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken));
        page.EndPath(TestContext.Current.CancellationToken);
        page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TextRunLimitReportsExactFontResourceDiagnosticAndDoesNotCommit()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxTextCodeUnitsPerRun = 1 });
        using var source = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        var error = Assert.Throws<PdfException>(() => page.DrawText(font, "HA", 40, 700, 12, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("DrawText", error.Operation);
        Assert.Equal("MaxTextCodeUnitsPerRun", error.LimitName);
        page.DrawText(font, "H", 40, 700, 12, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal("H", oracle.GetPage(1).Text);
    }

    [Fact]
    public void StemMetricComesFromChangedOwnedHPointsRatherThanFixtureIdentity()
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        // Independent outline: x90/180 and x530/620 stems are both90 wide.
        program[8474] = 90;
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(program.AsSpan(8475, 2), 350);
        program[8477] = 90; program[8478] = 90;
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(program.AsSpan(8479, 2), -350);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(program.AsSpan(8414, 2), 620);
        RepairFixtureChecksums(program);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "H", 40m, 700m, 12m, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.None }, TestContext.Current.CancellationToken);
        Assert.Contains("/StemV 90", System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(161)]
    public void MissingOrEmptyHRefusesBeforeOldVersionCapHeightHeaderExamination(ushort gid)
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(408, 2), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(1920, 2), gid);
        RepairFixtureChecksums(program);
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var error = Assert.Throws<PdfException>(() => builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-012", error.FeatureId);
        Assert.Equal("EmbedTrueTypeFont", error.Operation);
    }

    private static void RepairFixtureChecksums(byte[] bytes)
    {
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

    [Theory]
    [InlineData(PdfContentCompression.None)]
    [InlineData(PdfContentCompression.Flate)]
    public void AllPrintableLatinMetricsAndEmbeddedProgramMatchIndependentFixtureLiterals(PdfContentCompression compression)
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var literals = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "font-literals.json")));
        var rows = literals.RootElement.GetProperty("ascii").EnumerateArray().ToArray();
        Assert.Equal(95, rows.Length);
        var text = string.Concat(rows.Select(row => row.GetProperty("character").GetString()));
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, text, 20m, 700m, 8m, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        var pdf = output.ToArray();
        var emitted = System.Text.Encoding.Latin1.GetString(pdf);
        var objects = ReadClassicObjects(emitted);
        int Reference(string dictionary, string key)
        {
            var match = System.Text.RegularExpressions.Regex.Match(dictionary, key + @"\s*(\d+) 0 R");
            Assert.True(match.Success);
            return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        var pageId = Reference(objects[2], @"/Kids \[");
        var page = objects[pageId];
        var type0 = objects[Reference(page, "/F1")];
        Assert.Contains("/Subtype /Type0", type0);
        var descendant = objects[Reference(type0, @"/DescendantFonts \[")];
        Assert.Contains("/Subtype /CIDFontType2", descendant);
        var descriptor = objects[Reference(descendant, "/FontDescriptor")];
        var cidBody = StreamBody(objects[Reference(descendant, "/CIDToGIDMap")]);
        var fontBody = StreamBody(objects[Reference(descriptor, "/FontFile2")]);
        var unicodeBody = System.Text.Encoding.ASCII.GetString(StreamBody(objects[Reference(type0, "/ToUnicode")]));
        var widthMatch = System.Text.RegularExpressions.Regex.Match(descendant, @"/W \[32 \[([^\]]+)\]\]");
        Assert.True(widthMatch.Success);
        var widths = widthMatch.Groups[1].Value.Split(' ').Select(value => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(rows.Select(row => row.GetProperty("pdfWidth").GetDecimal()), widths);
        Assert.Equal(254, cidBody.Length);
        Assert.All(cidBody[..64], value => Assert.Equal((byte)0, value));
        foreach (var row in rows)
        {
            var code = row.GetProperty("cid").GetInt32();
            Assert.Equal(row.GetProperty("gid").GetInt32(), System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(cidBody.AsSpan(code * 2, 2)));
            Assert.Contains("<" + row.GetProperty("encodedCidHex").GetString() + "> <" + row.GetProperty("toUnicodeHex").GetString() + ">", unicodeBody);
        }
        Assert.Equal(program, fontBody);
        Assert.Contains("/Flags 4", descriptor);
        Assert.Contains("/Ascent 920 /Descent -262 /CapHeight 700 /StemV 95", descriptor);
        using var oracle = OracleDocument.Open(pdf);
        Assert.Equal(text, oracle.GetPage(1).Text);
    }

    private static Dictionary<int, string> ReadClassicObjects(string pdf)
    {
        var footer = System.Text.RegularExpressions.Regex.Match(pdf, @"startxref\n(\d+)\n%%EOF\n?$");
        Assert.True(footer.Success);
        var xref = int.Parse(footer.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var lines = pdf[xref..].Split('\n');
        Assert.Equal("xref", lines[0]);
        var subsection = lines[1].Split(' ');
        Assert.Equal("0", subsection[0]);
        var count = int.Parse(subsection[1], System.Globalization.CultureInfo.InvariantCulture);
        var offsets = new int[count];
        for (var id = 1; id < count; id++)
        {
            Assert.Equal("00000 n ", lines[id + 2][11..]);
            offsets[id] = int.Parse(lines[id + 2][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith(id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 0 obj\n", pdf[offsets[id]..]);
        }
        var result = new Dictionary<int, string>();
        for (var id = 1; id < count; id++)
        {
            var end = offsets.Where(offset => offset > offsets[id]).DefaultIfEmpty(xref).Min();
            result.Add(id, pdf[offsets[id]..end]);
        }
        return result;
    }

    private static byte[] StreamBody(string obj)
    {
        var length = System.Text.RegularExpressions.Regex.Match(obj, @"/Length (\d+)");
        Assert.True(length.Success);
        var size = int.Parse(length.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var start = obj.IndexOf("\nstream\n", StringComparison.Ordinal) + 8;
        Assert.True(start >= 8);
        Assert.StartsWith("\nendstream\nendobj", obj[(start + size)..]);
        return System.Text.Encoding.Latin1.GetBytes(obj.AsSpan(start, size).ToString());
    }

    [Theory]
    [InlineData(PdfContentCompression.None)]
    [InlineData(PdfContentCompression.Flate)]
    public void RegisteredFontProducesLiteralLatinTextThroughPublicSave(PdfContentCompression compression)
    {
        var program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        using var builder = PdfDocumentBuilder.Create();
        using var source = new MemoryStream(program, writable: false);
        var font = builder.EmbedTrueTypeFont(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "H A!", 40m, 700m, 12m, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { ContentCompression = compression }, TestContext.Current.CancellationToken);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal("H A!", oracle.GetPage(1).Text);
        var letters = oracle.GetPage(1).Letters;
        Assert.Equal(4, letters.Count);
        var expectedStarts = new[] { 40d, 48.58d, 52.18d, 60.196d };
        var expectedEnds = new[] { 48.58d, 52.18d, 60.196d, 63.964d };
        for (var i = 0; i < letters.Count; i++)
        {
            Assert.Equal(expectedStarts[i], letters[i].StartBaseLine.X, 6);
            Assert.Equal(expectedEnds[i], letters[i].EndBaseLine.X, 6);
            Assert.Equal(700d, letters[i].StartBaseLine.Y, 6);
            Assert.Equal(12d, letters[i].FontSize, 6);
        }
        var emitted = System.Text.Encoding.Latin1.GetString(output.ToArray());
        Assert.Contains("/Subtype /Type0", emitted);
        Assert.Contains("/Subtype /CIDFontType2", emitted);
        Assert.Contains("/Encoding /Identity-H", emitted);
        var content = emitted;
        if (compression == PdfContentCompression.Flate)
        {
            var marker = System.Text.RegularExpressions.Regex.Match(emitted, @"/Length (\d+) /Filter /FlateDecode >>\nstream\n");
            Assert.True(marker.Success);
            using var encoded = new MemoryStream(output.ToArray(), marker.Index + marker.Length,
                int.Parse(marker.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), writable: false);
            using var decoder = new System.IO.Compression.ZLibStream(encoded, System.IO.Compression.CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            decoder.CopyTo(decoded);
            content = System.Text.Encoding.ASCII.GetString(decoded.ToArray());
        }
        Assert.Contains("<0048002000410021> Tj", content);
        Assert.Contains("/StemV 95", emitted);
        Assert.Contains("/FontBBox [-85 -262 977 920]", emitted);
    }
}
