using PdfLibrary;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class SaveBoundaryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompleteSaveHonorsOutputOwnership(bool leaveOpen)
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput();
        var report = builder.Save(output, new PdfSaveOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken);
        Assert.Equal(leaveOpen ? 0 : 1, output.DisposeAttempts);
        Assert.Equal(leaveOpen, output.CanWrite);
        Assert.Equal(output.Bytes.LongLength, report.BytesWritten);
        Assert.False(report.CleanupFailed);
        AssertLetter(output.Bytes);
    }

    [Fact]
    public void OutputQuotaAllowsExactObservedNAndRejectsTheSameOutputAtNMinusOne()
    {
        using var builder = LetterBuilder();
        using var baseline = new MemoryStream();
        builder.Save(baseline, cancellationToken: TestContext.Current.CancellationToken);
        // N is measured at the public output boundary, not recalculated by serializer logic.
        var n = baseline.Length;
        using var exact = new MemoryStream();
        var report = builder.Save(exact, new PdfSaveOptions { MaxOutputBytes = n }, TestContext.Current.CancellationToken);
        Assert.Equal(n, report.BytesWritten);
        AssertLetter(exact.ToArray());
        using var limited = new MemoryStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(limited,
            new PdfSaveOptions { MaxOutputBytes = n - 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxOutputBytes", error.LimitName);
        Assert.Equal("Save", error.Operation);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.InRange(limited.Length, 0, n - 1);
        Assert.True(limited.CanWrite);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void InvalidOutputCapabilitiesFailBeforeWriting(bool writable, bool nonempty, bool nonzeroPosition)
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput { Writable = writable, Seekable = true };
        if (nonempty) output.SeedOneByte();
        if (nonzeroPosition) output.Position = 1;
        var before = output.Bytes;
        Assert.Throws<ArgumentException>(() => builder.Save(output,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(before, output.Bytes);
        Assert.Equal(0, output.DisposeAttempts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidOutputQuotaDoesNotTransferOwnership(long limit)
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Save(output,
            new PdfSaveOptions { MaxOutputBytes = limit, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.DisposeAttempts);
        Assert.Empty(output.Bytes);
    }

    [Theory]
    [InlineData("Write", true)]
    [InlineData("Write", false)]
    [InlineData("Flush", true)]
    [InlineData("Flush", false)]
    public void IoFailurePreservesCauseOwnershipAndBuilderPage(string fault, bool leaveOpen)
    {
        using var builder = LetterBuilder();
        var primary = new IOException("Controlled caller I/O failure.");
        var output = new ControlledOutput
        {
            WriteFailure = fault == "Write" ? primary : null,
            FlushFailure = fault == "Flush" ? primary : null
        };
        var observed = Assert.Throws<IOException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken));
        Assert.Same(primary, observed);
        Assert.NotEmpty(output.Bytes); // A failed write may have written a prefix.
        Assert.Equal(leaveOpen ? 0 : 1, output.DisposeAttempts);
        Assert.Equal(leaveOpen, output.CanWrite);
        using var retry = new MemoryStream();
        builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken);
        AssertLetter(retry.ToArray());
    }

    [Theory]
    [InlineData("Write")]
    [InlineData("Flush")]
    public void OwnedCleanupFailureNeverReplacesPrimaryIoFailure(string fault)
    {
        using var builder = LetterBuilder();
        var primary = new IOException("Primary caller failure.");
        var cleanup = new IOException("secondary-private-path-do-not-copy");
        var output = new ControlledOutput
        {
            WriteFailure = fault == "Write" ? primary : null,
            FlushFailure = fault == "Flush" ? primary : null,
            DisposeFailure = cleanup
        };
        var observed = Assert.Throws<IOException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, observed);
        Assert.Equal(true, observed.Data["PdfLibrary.CleanupFailed"]);
        Assert.Single(observed.Data.Keys.Cast<object>());
        Assert.Equal(1, output.DisposeAttempts);
    }

    [Fact]
    public void CleanupFailureAfterFlushedOutputReturnsWarningAndRealByteCount()
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput { DisposeFailure = new IOException("Controlled cleanup failure.") };
        var report = builder.Save(output, new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken);
        Assert.True(report.CleanupFailed);
        Assert.Equal(1, report.PageCount);
        Assert.Equal(output.Bytes.LongLength, report.BytesWritten);
        Assert.Equal(1, output.DisposeAttempts);
        AssertLetter(output.Bytes);
    }

    [Fact]
    public void CallerOwnedOutputNeverInvokesItsThrowingDispose()
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput { DisposeFailure = new IOException("Must not be called.") };
        var report = builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(report.CleanupFailed);
        Assert.Equal(0, output.DisposeAttempts);
        Assert.True(output.CanWrite);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PreCancellationProducesNoBytesAndHonorsTransferredOwnership(bool leaveOpen)
    {
        using var builder = LetterBuilder();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var output = new ControlledOutput();
        var error = Assert.Throws<OperationCanceledException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = leaveOpen }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(output.Bytes);
        Assert.Equal(leaveOpen ? 0 : 1, output.DisposeAttempts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationAfterACompletedWriteLeavesPartialOutputAndOriginalPage(bool leaveOpen)
    {
        using var builder = LetterBuilder();
        using var cancellation = new CancellationTokenSource();
        var output = new ControlledOutput { AfterWrite = cancellation.Cancel };
        var error = Assert.Throws<OperationCanceledException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = leaveOpen }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.NotEmpty(output.Bytes);
        Assert.False(output.Bytes.AsSpan().EndsWith("%%EOF\n"u8));
        Assert.Equal(leaveOpen ? 0 : 1, output.DisposeAttempts);
        using var retry = new MemoryStream();
        builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken);
        AssertLetter(retry.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlockingCallerWriteObservesDeadlineAndCancellationPrecedenceAtNextBoundary(bool cancel)
    {
        using var builder = LetterBuilder();
        using var cancellation = new CancellationTokenSource();
        var output = new ControlledOutput
        {
            AfterWrite = () =>
            {
                if (cancel) cancellation.Cancel();
                Thread.Sleep(1_100); // Controlled stream blocks beyond the one-second cooperative deadline.
            }
        };
        var saveOptions = new PdfSaveOptions { Deadline = TimeSpan.FromSeconds(1), LeaveOpen = false };
        if (cancel)
        {
            var error = Assert.Throws<OperationCanceledException>(() => builder.Save(output, saveOptions, cancellation.Token));
            Assert.Equal(cancellation.Token, error.CancellationToken);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.Save(output, saveOptions, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("Deadline", error.LimitName);
        }
        Assert.NotEmpty(output.Bytes);
        Assert.False(output.Bytes.AsSpan().EndsWith("%%EOF\n"u8));
        Assert.Equal(1, output.DisposeAttempts);
        using var retry = new MemoryStream();
        builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken);
        AssertLetter(retry.ToArray());
    }

    [Fact]
    public void OwnedCapabilityFailureClosesOutputBeforeAnyWrite()
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput { Writable = false };
        Assert.Throws<ArgumentException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Empty(output.Bytes);
        Assert.Equal(1, output.DisposeAttempts);
    }

    [Fact]
    public void OwnedQuotaFailureClosesOutputAndPreservesPrimaryLimitWithFailedCleanup()
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput { DisposeFailure = new IOException("Controlled cleanup failure.") };
        var error = Assert.Throws<PdfException>(() => builder.Save(output,
            new PdfSaveOptions { MaxOutputBytes = 1, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxOutputBytes", error.LimitName);
        Assert.Equal(true, error.Data["PdfLibrary.CleanupFailed"]);
        Assert.Equal(1, output.DisposeAttempts);
        Assert.Empty(output.Bytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidDeadlineDoesNotTransferOwnership(int seconds)
    {
        using var builder = LetterBuilder();
        var output = new ControlledOutput();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Save(output,
            new PdfSaveOptions { Deadline = TimeSpan.FromSeconds(seconds), LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.DisposeAttempts);
        Assert.Empty(output.Bytes);
    }

    [Fact]
    public void CancellationAfterFinalWriteStillPreventsSuccessfulSave()
    {
        using var builder = LetterBuilder();
        using var cancellation = new CancellationTokenSource();
        ControlledOutput? output = null;
        output = new ControlledOutput
        {
            AfterWrite = () =>
            {
                if (output!.Bytes.AsSpan().EndsWith("%%EOF\n"u8)) cancellation.Cancel();
            }
        };
        var error = Assert.Throws<OperationCanceledException>(() =>
            builder.Save(output, cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(output.Bytes.AsSpan().EndsWith("%%EOF\n"u8));
        Assert.Equal(0, output.DisposeAttempts);
    }

    private static PdfDocumentBuilder LetterBuilder()
    {
        // Tight G01 reservation includes the page inventory and cleartext security snapshot; failed Save must release temporary storage.
        var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = 21_192 });
        builder.AddPage(new PdfPageSize(612, 792));
        return builder;
    }

    private static void AssertLetter(byte[] bytes)
    {
        using var document = OracleDocument.Open(bytes);
        Assert.Equal(1, document.NumberOfPages);
        var box = document.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0d, box.Left);
        Assert.Equal(0d, box.Bottom);
        Assert.Equal(612d, box.Right);
        Assert.Equal(792d, box.Top);
    }

    private sealed class ControlledOutput : Stream
    {
        private readonly MemoryStream data = new();
        private bool disposed;
        public byte[] Bytes => data.ToArray();
        public bool Writable { get; init; } = true;
        public bool Seekable { get; init; }
        public int DisposeAttempts { get; private set; }
        public IOException? WriteFailure { get; init; }
        public IOException? FlushFailure { get; init; }
        public IOException? DisposeFailure { get; init; }
        public Action? AfterWrite { get; init; }
        public override bool CanRead => false;
        public override bool CanSeek => Seekable;
        public override bool CanWrite => Writable && !disposed;
        public override long Length => Seekable ? data.Length : throw new InvalidOperationException("No seeking.");
        public override long Position
        {
            get => Seekable ? data.Position : throw new InvalidOperationException("No seeking.");
            set { if (!Seekable) throw new InvalidOperationException("No seeking."); data.Position = value; }
        }
        public void SeedOneByte() => data.WriteByte(42);
        public override void Flush()
        {
            if (FlushFailure is not null) throw FlushFailure;
            data.Flush();
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (WriteFailure is not null)
            {
                if (!buffer.IsEmpty) data.Write(buffer[..1]);
                throw WriteFailure;
            }
            data.Write(buffer);
            AfterWrite?.Invoke();
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new InvalidOperationException("No seeking.");
        public override void SetLength(long value) => throw new InvalidOperationException("No truncation.");
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeAttempts++;
                disposed = true;
                data.Dispose();
                if (DisposeFailure is not null) throw DisposeFailure;
            }
            base.Dispose(disposing);
        }
    }
}
