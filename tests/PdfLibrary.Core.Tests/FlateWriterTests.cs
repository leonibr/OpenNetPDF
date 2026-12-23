using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class FlateWriterTests
{
    [Fact]
    public void VariedIntegerCommandsStayLiteralAndEveryOutputCallbackIsBounded()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var expected = new StringBuilder();
        var token = TestContext.Current.CancellationToken;
        for (var i = 0; i < 200; i++)
        {
            var x = i * 7919 % 997; var y = i * 104729 % 991;
            page.MoveTo(x, y, token); page.EndPath(token);
            expected.Append(System.Globalization.CultureInfo.InvariantCulture, $"{x} {y} m\nn\n");
        }
        using var output = new BoundedCallbackOutput();
        builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, token);
        var member = ReadMember(output.ToArray());
        Assert.True(member.Length > 1024);
        Assert.True(output.MaximumWrite <= 1024);
        using var encoded = new MemoryStream(member); using var codec = new ZLibStream(encoded, CompressionMode.Decompress);
        using var raw = new MemoryStream(); codec.CopyTo(raw);
        Assert.Equal(expected.ToString(), Encoding.ASCII.GetString(raw.ToArray()));
    }

    private sealed class BoundedCallbackOutput : MemoryStream
    {
        internal int MaximumWrite;
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            MaximumWrite = Math.Max(MaximumWrite, buffer.Length);
            base.Write(buffer);
        }
    }
    [Fact]
    public void CompletingEncodedOutputFaultPreservesPrimaryOverThrowingOwnerCleanup()
    {
        using var builder = Rectangle();
        var primary = new IOException("controlled completing encoded write");
        EncodedBoundaryOutput? output = null;
        output = new EncodedBoundaryOutput(() => { if (output!.EncodedCallbacks == 2) throw primary; }, throwCleanup: true);
        var actual = Assert.Throws<IOException>(() => builder.Save(output,
            new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        Assert.Equal(2, output.EncodedCallbacks); Assert.Equal(1, output.DisposeCalls);
        Assert.Equal(true, actual.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void CancellationAtCompletingEncodedOutputKeepsCallerTokenAndAllowsFreshRetry()
    {
        using var builder = Rectangle();
        using var cancellation = new CancellationTokenSource();
        EncodedBoundaryOutput? output = null;
        output = new EncodedBoundaryOutput(() => { if (output!.EncodedCallbacks == 2) cancellation.Cancel(); });
        var actual = Assert.Throws<OperationCanceledException>(() => builder.Save(output,
            new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, cancellation.Token));
        Assert.Equal(cancellation.Token, actual.CancellationToken);
        Assert.Equal(2, output.EncodedCallbacks); Assert.Equal(0, output.DisposeCalls);
        output.Dispose();
        using var retry = new MemoryStream();
        Assert.Equal(1, builder.Save(retry, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken).PageCount);
    }

    [Fact]
    public void BlankFlateSelectionPreservesExactLegacyBytesAndSmallAdmission()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = 25000 });
        builder.AddPage(new PdfPageSize(612, 792));
        using var plain = new MemoryStream(); using var selected = new MemoryStream();
        builder.Save(plain, cancellationToken: TestContext.Current.CancellationToken);
        builder.Save(selected, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken);
        Assert.Equal(plain.ToArray(), selected.ToArray());
        Assert.DoesNotContain("/Contents", Encoding.ASCII.GetString(selected.ToArray()));
    }

    [Fact]
    public void FiniteFullOutputBoundaryAdmitsExactLengthAndRefusesOneBelow()
    {
        using var builder = Rectangle(); using var baseline = new MemoryStream();
        builder.Save(baseline, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken);
        using var exact = new MemoryStream();
        Assert.Equal(baseline.Length, builder.Save(exact,
            new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate, MaxOutputBytes = baseline.Length }, TestContext.Current.CancellationToken).BytesWritten);
        using var below = new MemoryStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(below,
            new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate, MaxOutputBytes = baseline.Length - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId); Assert.Equal("MaxOutputBytes", error.LimitName);
        Assert.True(below.Length <= baseline.Length - 1);
    }
    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    public void EachEncodingPassAdmitsItsOwnLiteralRawStage(int maximum, bool accepted)
    {
        using var builder = Rectangle(new PdfBuildOptions { MaxContentBytesPerStream = maximum });
        using var output = new MemoryStream();
        if (accepted) Assert.Equal(1, builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken).PageCount);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output,
                new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxContentBytesPerStream", error.LimitName); Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(393215, false)]
    [InlineData(500000, true)]
    public void EncodersAreAdmittedAndReleasedSequentially(long maximum, bool accepted)
    {
        using var builder = Rectangle(new PdfBuildOptions { MaxAccountedStorageBytes = maximum });
        using var output = new MemoryStream();
        if (accepted) Assert.Equal(1, builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken).PageCount);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output,
                new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxAccountedStorageBytes", error.LimitName); Assert.Equal(0, output.Length);
        }
    }

    [Fact]
    public void IdenticalGuardedCommandPartitionsEmitIdenticalCompleteMembers()
    {
        using var builder = Rectangle();
        using var first = new MemoryStream(); using var second = new MemoryStream();
        var options = new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate };
        builder.Save(first, options, TestContext.Current.CancellationToken);
        builder.Save(second, options, TestContext.Current.CancellationToken);
        Assert.Equal(ReadMember(first.ToArray()), ReadMember(second.ToArray()));
    }
    [Fact]
    public void CallerEncodedWriteFailureIsNotRetriedByExceptionalCodecCleanup()
    {
        using var builder = Rectangle();
        var primary = new IOException("controlled encoded write");
        var output = new EncodedBoundaryOutput(() => throw primary, throwCleanup: true);
        var actual = Assert.Throws<IOException>(() => builder.Save(output,
            new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        Assert.Equal(1, output.EncodedCallbacks);
        Assert.Equal(1, output.DisposeCalls);
        Assert.Equal(true, actual.Data["PdfLibrary.CleanupFailed"]);
    }

    private sealed class EncodedBoundaryOutput(Action callback, bool throwCleanup = false) : MemoryStream
    {
        private bool encoded;
        internal int EncodedCallbacks;
        internal int DisposeCalls;
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (encoded) { EncodedCallbacks++; callback(); }
            base.Write(buffer);
            if (Encoding.Latin1.GetString(buffer).EndsWith(" >>\nstream\n", StringComparison.Ordinal)) encoded = true;
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            if (throwCleanup) throw new IOException("controlled caller cleanup");
        }
    }
    [Theory]
    [InlineData(72, true)]
    [InlineData(71, false)]
    public void CompressionChargesTwoActualRawStagesWithoutAThirdLegacyDebit(int maximum, bool accepted)
    {
        using var builder = Rectangle(new PdfBuildOptions { MaxLifetimeContentBytes = maximum });
        using var output = new MemoryStream();
        if (accepted)
        {
            var report = builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken);
            Assert.Equal(1, report.PageCount);
            using var reader = PdfDocument.Open(new MemoryStream(output.ToArray()), cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(1, reader.PageCount);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output,
                new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        }
    }

    private static PdfDocumentBuilder Rectangle(PdfBuildOptions? options = null)
    {
        var builder = PdfDocumentBuilder.Create(options);
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.MoveTo(10, 10, token); page.LineTo(90, 10, token); page.LineTo(90, 90, token); page.LineTo(10, 90, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        return builder;
    }
    [Fact]
    public void UnknownCompressionIsRejectedBeforeDestinationOwnershipAndWrites()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new ObservedOutput();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Save(output,
            new PdfSaveOptions { ContentCompression = (PdfContentCompression)2, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length); Assert.Equal(0, output.DisposeCalls);
    }

    private sealed class ObservedOutput : MemoryStream
    {
        internal int DisposeCalls;
        protected override void Dispose(bool disposing) { DisposeCalls++; base.Dispose(disposing); }
    }
    [Fact]
    public void CompressedRectangleEmitsOneCompleteMemberAndLiteralDrawing()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.MoveTo(10, 10, token); page.LineTo(90, 10, token); page.LineTo(90, 90, token); page.LineTo(10, 90, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        using var output = new MemoryStream();
        var report = builder.Save(output, new PdfSaveOptions { ContentCompression = PdfContentCompression.Flate }, TestContext.Current.CancellationToken);
        var bytes = output.ToArray();
        Assert.Contains("/Filter /FlateDecode", Encoding.Latin1.GetString(bytes));
        Assert.Equal(bytes.Length, report.BytesWritten);
        var member = ReadMember(bytes);
        Assert.Equal(new byte[] { 0x7D, 0x62, 0x06, 0xE4 }, member[^4..]);
        using var encoded = new MemoryStream(member);
        using var codec = new ZLibStream(encoded, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        codec.CopyTo(decoded);
        Assert.Equal("10 10 m\n90 10 l\n90 90 l\n10 90 l\nh\nf\n", Encoding.ASCII.GetString(decoded.ToArray()));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        var artifactDirectory = Environment.GetEnvironmentVariable("PDFLIBRARY_I06_WRITER_CAPTURE");
        if (!string.IsNullOrEmpty(artifactDirectory))
        {
            using var artifact = new FileStream(Path.Combine(artifactDirectory, "product.pdf"), FileMode.CreateNew);
            artifact.Write(bytes);
        }
    }

    private static byte[] ReadMember(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var marker = text.IndexOf("stream\n", StringComparison.Ordinal);
        Assert.True(marker >= 0);
        var header = text[..marker];
        var length = int.Parse(Regex.Matches(header, @"/Length\s+(\d+)")[^1].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        return pdf.AsSpan(marker + 7, length).ToArray();
    }
}
