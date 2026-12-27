using Xunit;

namespace OpenNetPdf.Tests.Core;

// Exercise real deadlines without competing with other test classes during document open.
[CollectionDefinition(DisableParallelization = true)]
public sealed class ExtractionDeadlineCollection;

[Collection<ExtractionDeadlineCollection>]
public sealed class TextExtractionLifecycleTests
{
    [Fact]
    public void PrecancellationPreservesExactTokenWithoutSourceQueriesAndOwnerRecovers()
    {
        using var source = new CallbackSource(Fixture());
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        source.ResetCounts();
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(()=>document.GetPageText(0,cancellationToken:cancellation.Token));
        Assert.Equal(cancellation.Token,error.CancellationToken);
        Assert.Equal(0,source.ReadCalls); Assert.Equal(0,source.Queries);
        Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void ReparseReadCancelsAfterDeliveringValidBytesAndRestoresOwner()
    {
        using var source = new CallbackSource(Fixture());
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        source.ResetCounts();
        using var cancellation = new CancellationTokenSource();
        source.AfterRead = _=>cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(()=>document.GetPageText(0,cancellationToken:cancellation.Token));
        Assert.Equal(cancellation.Token,error.CancellationToken);
        Assert.True(source.DeliveredBytes > 0); Assert.Equal(1,source.CallbackCalls); Assert.Equal(0,source.DisposeCalls);
        Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReparseDeadlineUsesTheStricterDocumentOrExtractionPolicy(bool documentIsStricter)
    {
        using var source = new CallbackSource(Fixture());
        var documentDeadline = documentIsStricter ? TimeSpan.FromMilliseconds(500) : TimeSpan.FromSeconds(10);
        using var document = PdfDocument.Open(source,new(){Deadline=documentDeadline},TestContext.Current.CancellationToken);
        source.ResetCounts();
        source.ReadDelay = documentIsStricter ? TimeSpan.FromMilliseconds(700) : TimeSpan.FromMilliseconds(150);
        var extractionDeadline = documentIsStricter ? TimeSpan.FromSeconds(5) : TimeSpan.FromMilliseconds(50);
        var error = Assert.Throws<PdfException>(()=>document.GetPageText(0,new(){Deadline=extractionDeadline},TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded",error.Code); Assert.Equal("PDF-080",error.FeatureId);
        Assert.Equal("GetPageText",error.Operation); Assert.Equal("Deadline",error.LimitName);
        Assert.True(source.DeliveredBytes > 0);
        Assert.True(source.ReadElapsed >= (documentIsStricter ? documentDeadline : extractionDeadline));
        source.ReadDelay = TimeSpan.Zero;
        Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void ActiveReparseReadRejectsNestedExtractionAndDisposeWithoutMutatingOwner()
    {
        using var source = new CallbackSource(Fixture());
        var document = PdfDocument.Open(source,new(){LeaveOpen=false},TestContext.Current.CancellationToken);
        try
        {
            source.AfterRead = _=>
            {
                var reads = source.ReadCalls;
                Assert.Throws<InvalidOperationException>(()=>document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken));
                Assert.Throws<InvalidOperationException>(document.Dispose);
                Assert.Equal(reads,source.ReadCalls); Assert.Equal(0,source.DisposeCalls);
            };
            Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
            Assert.Equal(1,source.CallbackCalls); Assert.Equal(1,document.PageCount);
            Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
        }
        finally { document.Dispose(); }
        Assert.Equal(1,source.DisposeCalls);
    }

    [Fact]
    public void OwnedThrowingCleanupIsSeparateFromAnUnwrappedExtractionReadFailure()
    {
        var source = new CallbackSource(Fixture());
        var document = PdfDocument.Open(source,new(){LeaveOpen=false},TestContext.Current.CancellationToken);
        var primary = new IOException("Controlled extraction source failure.");
        var cleanup = new IOException("Controlled owned source disposal failure.");
        try
        {
            source.AfterRead = _=>throw primary;
            Assert.Same(primary,Assert.Throws<IOException>(()=>document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken)));
            Assert.Equal(0,source.DisposeCalls); //Operation failure does not silently dispose the retained source.
            Assert.Equal("H A!",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
            source.DisposeFailure = cleanup;
            Assert.Same(cleanup,Assert.Throws<IOException>(document.Dispose));
            Assert.Equal(1,source.DisposeCalls);
            document.Dispose(); Assert.Equal(1,source.DisposeCalls);
            source.ResetCounts();
            Assert.Throws<ObjectDisposedException>(()=>document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken));
            Assert.Equal(0,source.ReadCalls); Assert.Equal(0,source.Queries);
        }
        finally { document.Dispose(); }
    }

    [Fact]
    public void NestedFormSourceFailurePreservesIdentityAndSameDocumentRetry()
    {
        var bytes = Fixture("simple-nested-repeated-form-resource-scope.pdf");
        var raw = System.Text.Encoding.Latin1.GetString(bytes);
        var start = raw.IndexOf("\nstream\n",raw.IndexOf("11 0 obj\n",StringComparison.Ordinal),StringComparison.Ordinal)+8;
        using var source = new CallbackSource(bytes){MaximumRead=13};
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        var primary = new IOException("Controlled Form source failure.");
        source.Trigger = position=>position >= start && position < start+48;
        source.AfterRead = _=>throw primary;
        Assert.Same(primary,Assert.Throws<IOException>(()=>document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken)));
        Assert.Equal(1,source.CallbackCalls);
        Assert.Equal("XAXA",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
    }

    private static byte[] Fixture(string name="simple-truetype-basic.pdf")
        => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12",name));

    private sealed class CallbackSource(byte[] bytes) : Stream
    {
        private readonly MemoryStream inner = new(bytes,writable:false);
        internal Action<long>? AfterRead;
        internal Func<long,bool>? Trigger;
        internal IOException? DisposeFailure;
        internal TimeSpan ReadDelay, ReadElapsed;
        internal int MaximumRead=int.MaxValue, ReadCalls, CallbackCalls, DisposeCalls, Queries;
        internal long DeliveredBytes;
        internal void ResetCounts() { ReadCalls=0; Queries=0; DeliveredBytes=0; CallbackCalls=0; }
        public override bool CanRead { get { Queries++; return inner.CanRead; } }
        public override bool CanSeek { get { Queries++; return inner.CanSeek; } }
        public override bool CanWrite => false;
        public override long Length { get { Queries++; return inner.Length; } }
        public override long Position { get { Queries++; return inner.Position; } set { Queries++; inner.Position=value; } }
        public override int Read(byte[] buffer,int offset,int count) => Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {
            ReadCalls++; var position=inner.Position;
            var started=System.Diagnostics.Stopwatch.GetTimestamp();
            if (ReadDelay > TimeSpan.Zero) Thread.Sleep(ReadDelay);
            var read=inner.Read(buffer[..Math.Min(buffer.Length,MaximumRead)]);
            ReadElapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started);
            DeliveredBytes+=read;
            if (read > 0 && AfterRead is { } callback && (Trigger is null || Trigger(position)))
            { AfterRead=null; CallbackCalls++; callback(position); }
            return read;
        }
        public override long Seek(long offset,SeekOrigin origin) { Queries++; return inner.Seek(offset,origin); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeCalls++; inner.Dispose(); if (DisposeFailure is { } failure) throw failure; }
            base.Dispose(disposing);
        }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }
}
