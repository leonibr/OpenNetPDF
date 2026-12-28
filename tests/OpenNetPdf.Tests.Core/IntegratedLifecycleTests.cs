using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class IntegratedLifecycleTests
{
    [Fact]
    public void MalformedOwnedOpenAndCleanupFailureLeaveSeparateBuilderUsable()
    {
        using var builder = CreateBuilder();
        using var source = new FaultStream { CleanupFailure = true };
        const string marker = "AM-I03-02-PRIVATE-MARKER";
        source.Write(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n% " + marker + "\n"));
        source.Position = 0;
        try
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
                new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Equal("MalformedInput", error.Code);
            Assert.Equal("PDF-001", error.FeatureId);
            Assert.Equal("Open", error.Operation);
            Assert.Single(error.Data);
            Assert.True(Assert.IsType<bool>(error.Data["PdfLibrary.CleanupFailed"]));
            Assert.DoesNotContain(marker, error.Message);
            Assert.DoesNotContain(marker, error.ToString());
            Assert.Equal(1, source.DisposeAttempts);
            Assert.False(source.CanRead);
        }
        finally { source.CleanupFailure = false; }
        using var output = new MemoryStream(4096);
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal(1, independent.NumberOfPages);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Left);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Bottom);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
    }

    [Fact]
    public void OutputQuotaFailureLeavesReaderValidAndSameBuilderCanRetry()
    {
        using var source = CreateLetter();
        var original = source.ToArray();
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var builder = CreateBuilder();
        using var failedOutput = new MemoryStream(4096);
        var error = Assert.Throws<PdfException>(() => builder.Save(failedOutput,
            new PdfSaveOptions { MaxOutputBytes = 1, LeaveOpen = true }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Save", error.Operation);
        Assert.Equal("MaxOutputBytes", error.LimitName);
        Assert.Contains(error.Operation, error.Message);
        Assert.Contains("MaxOutputBytes", error.Message);
        Assert.InRange(failedOutput.Length, 0, 1);
        AssertReaderUnchanged(reader, source, original);
        using var retry = new MemoryStream(4096);
        builder.Save(retry, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(retry.ToArray());
        Assert.Equal(1, independent.NumberOfPages);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Left);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Bottom);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
    }

    [Fact]
    public void CancelledSaveLeavesReaderValidAndSameBuilderCanRetry()
    {
        using var source = CreateLetter();
        var original = source.ToArray();
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var builder = CreateBuilder();
        using var failedOutput = new MemoryStream(4096);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => builder.Save(failedOutput,
            new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, failedOutput.Length);
        Assert.True(failedOutput.CanWrite);
        AssertReaderUnchanged(reader, source, original);
        using var retry = new MemoryStream(4096);
        builder.Save(retry, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(retry.ToArray());
        Assert.Equal(1, independent.NumberOfPages);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Left);
        Assert.Equal(0, independent.GetPage(1).MediaBox.Bounds.Bottom);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
    }

    [Fact]
    public void OutputWriteAndCleanupFailuresLeaveSeparateReaderUnchanged()
    {
        using var source = CreateLetter();
        var original = source.ToArray();
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
        using var builder = CreateBuilder();
        var primary = new IOException("selected output write failure");
        using var destination = new FaultStream { WriteFailure = primary, CleanupFailure = true };
        try
        {
            var error = Assert.Throws<IOException>(() => builder.Save(destination,
                new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Same(primary, error);
            Assert.Single(error.Data);
            Assert.True(Assert.IsType<bool>(error.Data["PdfLibrary.CleanupFailed"]));
            Assert.Equal(1, destination.WriteAttempts);
            Assert.Equal(1, destination.DisposeAttempts);
            Assert.False(destination.CanRead);
            AssertReaderUnchanged(reader, source, original);
        }
        finally { destination.CleanupFailure = false; }
    }

    private static PdfDocumentBuilder CreateBuilder()
    {
        var builder = PdfDocumentBuilder.Create();
        try { builder.AddPage(new PdfPageSize(612, 792)); return builder; }
        catch { builder.Dispose(); throw; }
    }

    private static MemoryStream CreateLetter()
    {
        var source = new MemoryStream(4096);
        try
        {
            using var builder = CreateBuilder();
            builder.Save(source, new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, TestContext.Current.CancellationToken);
            source.Position = 0;
            return source;
        }
        catch { source.Dispose(); throw; }
    }

    private static void AssertReaderUnchanged(PdfDocument reader, MemoryStream source, byte[] original)
    {
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageInfo(0, new PdfPageBox(0, 0, 612, 792)), reader.GetPageInfo(0, TestContext.Current.CancellationToken));
        Assert.Equal(original, source.ToArray());
    }

    private sealed class FaultStream : MemoryStream
    {
        public IOException? WriteFailure { get; init; }
        public bool CleanupFailure { get; set; }
        public int WriteAttempts { get; private set; }
        public int DisposeAttempts { get; private set; }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            WriteAttempts++;
            base.Write(buffer);
            if (WriteFailure is not null) throw WriteFailure;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeAttempts++;
            base.Dispose(disposing);
            if (disposing && CleanupFailure) throw new IOException("synthetic cleanup private marker");
        }
    }
}
