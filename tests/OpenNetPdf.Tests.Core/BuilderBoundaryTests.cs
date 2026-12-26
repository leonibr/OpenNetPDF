using OpenNetPdf;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class BuilderBoundaryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidDimensionsDoNotCreatePage(double value)
    {
        using var builder = PdfDocumentBuilder.Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddPage(new(value, 792)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddPage(new(612, value)));
        builder.AddPage(new PdfPageSize(612, 792));
        AssertLetter(builder);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(14401)]
    public void UnsupportedDimensionsDoNotCreatePage(double value)
    {
        using var builder = PdfDocumentBuilder.Create();
        Unsupported(Assert.Throws<PdfException>(() => builder.AddPage(new(value, 792))), "AddPage");
        Unsupported(Assert.Throws<PdfException>(() => builder.AddPage(new(612, value))), "AddPage");
        builder.AddPage(new PdfPageSize(612, 792));
        AssertLetter(builder);
    }

    [Fact]
    public void NoPageNullSizeAndSecondPagePreserveState()
    {
        using var builder = PdfDocumentBuilder.Create(new() { MaxPages = 1 });
        using var empty = new MemoryStream();
        Unsupported(Assert.Throws<PdfException>(() => builder.Save(empty, cancellationToken: TestContext.Current.CancellationToken)), "Save");
        Assert.Equal(0, empty.Length);
        Assert.Throws<ArgumentNullException>(() => builder.AddPage(null!));
        Assert.Throws<ArgumentNullException>(() => builder.Save(null!, cancellationToken: TestContext.Current.CancellationToken));
        builder.AddPage(new PdfPageSize(612, 792));
        Limit(Assert.Throws<PdfException>(() => builder.AddPage(new(1, 1))), "MaxPages", "AddPage");
        AssertLetter(builder);
    }

    [Fact]
    public void DisposeIsIdempotentAndRejectsFurtherCalls()
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.Dispose();
        builder.Dispose();
        Assert.Throws<ObjectDisposedException>(() => builder.AddPage(new PdfPageSize(612, 792)));
        var owned = new CallbackOutput();
        Assert.Throws<ObjectDisposedException>(() => builder.Save(owned, new() { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(1, owned.DisposeCalls);
        Assert.Empty(owned.Bytes);
    }

    [Fact]
    public void ActiveSaveRejectsOverlapWithoutClosingNestedOutputOrDisposingBuilder()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var nested = new CallbackOutput();
        using var outer = new CallbackOutput();
        outer.OnFirstWrite = () =>
        {
            Assert.Throws<InvalidOperationException>(() => builder.AddPage(new(1, 1)));
            Assert.Throws<InvalidOperationException>(() => builder.Save(nested, new() { LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Throws<InvalidOperationException>(() => builder.Dispose());
            Assert.Equal(0, nested.DisposeCalls);
            Assert.Empty(nested.Bytes);
        };
        Assert.Equal(1, builder.Save(outer, cancellationToken: TestContext.Current.CancellationToken).PageCount);
        ReadLetter(outer.Bytes);
        AssertLetter(builder);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveBuildOptionsRejectAtEntry(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { MaxPages = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { MaxIndirectObjects = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { MaxAccountedStorageBytes = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { MaxWorkPerOperation = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { MaxLifetimeWork = value }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new() { Deadline = TimeSpan.FromSeconds(value) }));
    }

    [Fact]
    public void CreateReservationBoundariesAreInclusive()
    {
        using var exact = PdfDocumentBuilder.Create(new()
        {
            MaxIndirectObjects = 2, MaxAccountedStorageBytes = 4096,
            MaxWorkPerOperation = 2, MaxLifetimeWork = 2
        });
        Limit(Assert.Throws<PdfException>(() => PdfDocumentBuilder.Create(new() { MaxIndirectObjects = 1 })), "MaxIndirectObjects", "Create");
        Limit(Assert.Throws<PdfException>(() => PdfDocumentBuilder.Create(new() { MaxAccountedStorageBytes = 4095 })), "MaxAccountedStorageBytes", "Create");
        Limit(Assert.Throws<PdfException>(() => PdfDocumentBuilder.Create(new() { MaxWorkPerOperation = 1 })), "MaxWorkPerOperation", "Create");
        Limit(Assert.Throws<PdfException>(() => PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 1 })), "MaxLifetimeWork", "Create");
    }

    [Fact]
    public void PageReservationsRejectBeforeMutation()
    {
        using var exact = PdfDocumentBuilder.Create(new() { MaxIndirectObjects = 3, MaxAccountedStorageBytes = 4680, MaxLifetimeWork = 4, MaxWorkPerOperation = 2 });
        Assert.NotNull(exact.AddPage(new PdfPageSize(612, 792)));
        using var objects = PdfDocumentBuilder.Create(new() { MaxIndirectObjects = 2 });
        Limit(Assert.Throws<PdfException>(() => objects.AddPage(new PdfPageSize(612, 792))), "MaxIndirectObjects", "AddPage");
        using var storage = PdfDocumentBuilder.Create(new() { MaxAccountedStorageBytes = 4679 });
        Limit(Assert.Throws<PdfException>(() => storage.AddPage(new PdfPageSize(612, 792))), "MaxAccountedStorageBytes", "AddPage");
        using var lifetime = PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 3 });
        Limit(Assert.Throws<PdfException>(() => lifetime.AddPage(new PdfPageSize(612, 792))), "MaxLifetimeWork", "AddPage");
        using var output = new MemoryStream();
        Unsupported(Assert.Throws<PdfException>(() => objects.Save(output, cancellationToken: TestContext.Current.CancellationToken)), "Save");
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(21192, true)]
    [InlineData(21191, false)]
    public void AggregateLiveStorageIncludesWriterReservation(long budget, bool success)
    {
        using var builder = PdfDocumentBuilder.Create(new() { MaxAccountedStorageBytes = budget });
        builder.AddPage(new PdfPageSize(612, 792));
        using var output = new MemoryStream();
        if (success) { builder.Save(output, cancellationToken: TestContext.Current.CancellationToken); ReadLetter(output.ToArray()); }
        else
        {
            Limit(Assert.Throws<PdfException>(() => builder.Save(output, cancellationToken: TestContext.Current.CancellationToken)), "MaxAccountedStorageBytes", "Save");
            Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveWorkBoundaryUsesPublicBytesAndSpecifiedVisits(bool lifetime)
    {
        using var baseline = PdfDocumentBuilder.Create();
        baseline.AddPage(new PdfPageSize(612, 792));
        using var observed = new MemoryStream();
        var count = baseline.Save(observed, cancellationToken: TestContext.Current.CancellationToken).BytesWritten;
        // G01: entry 1 + objects 3 + xref entries 4 + trailer 1; Create/AddPage 2 each.
        var required = count + 9 + (lifetime ? 4 : 0);
        using var exact = PdfDocumentBuilder.Create(lifetime
            ? new() { MaxLifetimeWork = required }
            : new() { MaxWorkPerOperation = required });
        exact.AddPage(new PdfPageSize(612, 792));
        AssertLetter(exact);
        using var shortBudget = PdfDocumentBuilder.Create(lifetime
            ? new() { MaxLifetimeWork = required - 1 }
            : new() { MaxWorkPerOperation = required - 1 });
        shortBudget.AddPage(new PdfPageSize(612, 792));
        using var partial = new MemoryStream();
        Limit(Assert.Throws<PdfException>(() => shortBudget.Save(partial, cancellationToken: TestContext.Current.CancellationToken)), lifetime ? "MaxLifetimeWork" : "MaxWorkPerOperation", "Save");
        Assert.True(partial.Length < count);
    }

    [Fact]
    public void InvalidPageAttemptsConsumeLifetimeButOperationWorkResets()
    {
        using var exhausted = PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 3 });
        Assert.Throws<ArgumentOutOfRangeException>(() => exhausted.AddPage(new(0, 1)));
        Limit(Assert.Throws<PdfException>(() => exhausted.AddPage(new(0, 1))), "MaxLifetimeWork", "AddPage");
        using var reset = PdfDocumentBuilder.Create(new() { MaxWorkPerOperation = 2 });
        Assert.Throws<ArgumentOutOfRangeException>(() => reset.AddPage(new(0, 1)));
        Assert.NotNull(reset.AddPage(new PdfPageSize(612, 792)));
    }

    [Fact]
    public void RepeatedSavesAndFailedPreflightDoNotRefundLifetimeWork()
    {
        using var baseline = PdfDocumentBuilder.Create();
        baseline.AddPage(new PdfPageSize(612, 792));
        using var bytes = new MemoryStream();
        var saveWork = baseline.Save(bytes, cancellationToken: TestContext.Current.CancellationToken).BytesWritten + 9;
        using var repeated = PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 4 + 2 * saveWork });
        repeated.AddPage(new PdfPageSize(612, 792));
        AssertLetter(repeated);
        AssertLetter(repeated);
        using var third = new MemoryStream();
        Limit(Assert.Throws<PdfException>(() => repeated.Save(third, cancellationToken: TestContext.Current.CancellationToken)), "MaxLifetimeWork", "Save");
        Assert.Equal(0, third.Length);
        using var noPage = PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 3 });
        using var empty = new MemoryStream();
        Unsupported(Assert.Throws<PdfException>(() => noPage.Save(empty, cancellationToken: TestContext.Current.CancellationToken)), "Save");
        Limit(Assert.Throws<PdfException>(() => noPage.Save(empty, cancellationToken: TestContext.Current.CancellationToken)), "MaxLifetimeWork", "Save");
        Assert.Equal(0, empty.Length);
    }

    [Fact]
    public void FailedWriteRetainsReservedByteWork()
    {
        // Create 2 + AddPage 2 + Save entry 1 + nine-byte PDF 1.7 header = 14.
        using var builder = PdfDocumentBuilder.Create(new() { MaxLifetimeWork = 14 });
        builder.AddPage(new PdfPageSize(612, 792));
        var fault = new IOException("Controlled write fault");
        using var partial = new CallbackOutput { OnFirstWrite = () => throw fault };
        Assert.Same(fault, Assert.Throws<IOException>(() => builder.Save(partial, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.Equal("%PDF-1.7\n", System.Text.Encoding.ASCII.GetString(partial.Bytes));
        using var fresh = new MemoryStream();
        Limit(Assert.Throws<PdfException>(() => builder.Save(fresh, cancellationToken: TestContext.Current.CancellationToken)), "MaxLifetimeWork", "Save");
        Assert.Equal(0, fresh.Length);
    }

    private static void AssertLetter(PdfDocumentBuilder builder)
    {
        using var output = new MemoryStream();
        Assert.Equal(1, builder.Save(output, cancellationToken: TestContext.Current.CancellationToken).PageCount);
        ReadLetter(output.ToArray());
    }

    private static void ReadLetter(byte[] bytes)
    {
        using var pdf = PdfPigDocument.Open(bytes);
        Assert.Equal(1, pdf.NumberOfPages);
        var box = pdf.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom);
        Assert.Equal(612, box.Right); Assert.Equal(792, box.Top);
    }

    private static void Unsupported(PdfException error, string operation)
    {
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-003", error.FeatureId);
        Assert.Equal(operation, error.Operation);
        Assert.Null(error.LimitName);
    }

    private static void Limit(PdfException error, string name, string operation)
    {
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(name, error.LimitName); Assert.Equal(operation, error.Operation);
    }

    private sealed class CallbackOutput : Stream
    {
        private readonly MemoryStream content = new();
        public Action? OnFirstWrite { get; set; }
        public int DisposeCalls { get; private set; }
        public byte[] Bytes => content.ToArray();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            content.Write(buffer);
            var callback = OnFirstWrite; OnFirstWrite = null; callback?.Invoke();
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeCalls++; content.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
