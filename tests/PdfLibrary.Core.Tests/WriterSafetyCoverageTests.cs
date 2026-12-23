using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

// Passing coverage of provisional guards supplied by the first workflow slice.
// These are not retroactive red-first evidence or acceptance of I01-03/04.
public sealed class WriterSafetyCoverageTests
{
    [Fact]
    public void PreCancellationLeavesCallerOutputOpenAndEmpty()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() =>
            builder.Save(output, cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(output.CanWrite);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void OneByteOutputLimitNeverRequestsAnExcessWrite()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new MemoryStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(output,
            new PdfSaveOptions { MaxOutputBytes = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxOutputBytes", error.LimitName);
        Assert.InRange(output.Length, 0, 1);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void NoPageFailureClosesTransferredOutputWithoutWriting()
    {
        using var builder = PdfDocumentBuilder.Create();
        using var output = new DisposalObservedStream();
        var error = Assert.Throws<PdfException>(() => builder.Save(output,
            new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.False(output.CanWrite);
        Assert.Empty(output.ToArray());
        Assert.Equal(1, output.DisposeCount);
    }

    [Fact]
    public void InsufficientBuilderStorageFailsBeforeCreatingAnOwner()
    {
        var error = Assert.Throws<PdfException>(() => PdfDocumentBuilder.Create(
            new PdfBuildOptions { MaxAccountedStorageBytes = 4_095 }));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
    }

    private sealed class DisposalObservedStream : MemoryStream
    {
        public int DisposeCount { get; private set; }
        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeCount++;
            base.Dispose(disposing);
        }
    }
}
