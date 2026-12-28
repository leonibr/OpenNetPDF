using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class AppearanceRenderSample
{
    private static async Task Close(PdfDocument? document, AppearanceInput input, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class AppearanceInput(byte[] bytes, bool asynchronousOnly) : Stream
    {
        private MemoryStream? input = new(bytes, false);
        private byte[]? owned = bytes;
        internal bool Closed => input is null;
        private MemoryStream Live => input ?? throw new ObjectDisposedException(nameof(AppearanceInput));
        public override bool CanRead => !Closed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        { Synchronous(); return Live.Read(buffer, offset, Math.Min(count, 37)); }
        public override int Read(Span<byte> buffer)
        { Synchronous(); return Live.Read(buffer[..Math.Min(buffer.Length, 37)]); }
        public override int ReadByte() { Synchronous(); return Live.ReadByte(); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => await Live.ReadAsync(buffer[..Math.Min(buffer.Length, 37)], cancellationToken).ConfigureAwait(false);
        private void Synchronous()
        { if (asynchronousOnly) throw new NotSupportedException("This input accepts asynchronous reads and disposal only."); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !Closed)
            {
                Synchronous(); input!.Dispose(); input = null;
                if (owned is { } data) Array.Clear(data); owned = null;
            }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            if (input is { } stream)
            {
                try { await stream.DisposeAsync().ConfigureAwait(false); }
                finally { input = null; if (owned is { } data) Array.Clear(data); owned = null; }
            }
            GC.SuppressFinalize(this);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    private sealed class BoundedScratch:IPdfScratchFactory,IPdfAsyncScratchFactory
    {
        public IPdfScratchLease Create(PdfScratchRequest request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(request.MaximumBytes is <=0 or >SourceLimit)throw new InvalidOperationException("The fixed scratch allowance is invalid.");
            return new ScratchLease((int)request.MaximumBytes);
        }
        public ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request,CancellationToken token)
            =>ValueTask.FromResult(Create(request,token));
    }
    private sealed class ScratchLease:IPdfScratchLease
    {
        private byte[]? bytes;
        private MemoryStream? stream;
        public long MaximumBytes{get;}
        public Stream Stream=>stream??throw new ObjectDisposedException(nameof(ScratchLease));
        internal ScratchLease(int maximum)
        {MaximumBytes=maximum;bytes=new byte[maximum];stream=new MemoryStream(bytes,true);stream.SetLength(0);}
        public void Dispose()
        {try{stream?.Dispose();}finally{stream=null;if(bytes is{} data)Array.Clear(data);bytes=null;}}
        public async ValueTask DisposeAsync()
        {try{if(stream is{} live)await live.DisposeAsync().ConfigureAwait(false);}finally{stream=null;if(bytes is{} data)Array.Clear(data);bytes=null;}}
    }

}
