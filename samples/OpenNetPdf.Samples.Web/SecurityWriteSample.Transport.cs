namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    private sealed class Input(byte[] bytes,int length,bool asynchronous,bool wipe):Stream
    {
        private byte[] data=bytes;private int position;
        internal bool Closed{get;private set;}internal int AsyncReads{get;private set;}internal bool AsyncDisposed{get;private set;}
        public override bool CanRead=>!Closed;public override bool CanSeek=>!Closed;public override bool CanWrite=>false;
        public override long Length=>length;
        public override long Position{get=>position;set{ObjectDisposedException.ThrowIf(Closed,this);if(value<0||value>length)throw new ArgumentOutOfRangeException(nameof(value));position=(int)value;}}
        public override long Seek(long offset,SeekOrigin origin){Position=checked((origin==SeekOrigin.Begin?0:origin==SeekOrigin.Current?position:length)+offset);return position;}
        private int Copy(Span<byte> target){ObjectDisposedException.ThrowIf(Closed,this);int count=Math.Min(Math.Min(target.Length,37),length-position);data.AsSpan(position,count).CopyTo(target);position+=count;return count;}
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> target){if(asynchronous)throw new InvalidOperationException("Async input rejects synchronous reads.");return Copy(target);}
        public override async ValueTask<int> ReadAsync(Memory<byte> target,CancellationToken token=default){token.ThrowIfCancellationRequested();AsyncReads++;await Task.Yield();token.ThrowIfCancellationRequested();return Copy(target.Span);}
        private void CloseOwned(){if(Closed)return;Closed=true;if(wipe)Array.Clear(data);data=[];}
        protected override void Dispose(bool disposing){if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async input rejects synchronous disposal.");CloseOwned();}base.Dispose(disposing);}
        public override async ValueTask DisposeAsync(){if(!Closed){await Task.Yield();AsyncDisposed=true;CloseOwned();}GC.SuppressFinalize(this);}
        public override void Flush()=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }

    private sealed class Destination(bool asynchronous,int? failAfter=null,bool failCleanup=false,bool prefix=false):Stream
    {
        private byte[]? data=NewBuffer(prefix);
        private static byte[] NewBuffer(bool prefix){var value=new byte[OutputLimit];if(prefix)value[0]=42;return value;}
        internal int Count{get;private set;}=prefix?1:0;
        internal bool Closed{get;private set;}internal bool AsyncDisposed{get;private set;}internal int AsyncWrites{get;private set;}
        internal IOException Failure{get;}=new("Fixed encrypted-output destination failure.");
        internal IOException CleanupFailure{get;}=new("Fixed encrypted-output destination cleanup failure.");
        internal byte[] Buffer=>data??throw new ObjectDisposedException(nameof(Destination));
        internal byte[] Detach(){var value=Buffer;data=null;return value;}
        internal void Release(){if(data is { } value){data=null;Array.Clear(value);}}
        internal bool PrefixIntact=>Count!=0&&data?[0]==42;
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!Closed;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        private void Store(ReadOnlySpan<byte> value)
        {
            ObjectDisposedException.ThrowIf(Closed,this);if(prefix&&Count==1)Buffer[0]=42;
            if(value.Length>OutputLimit-Count)throw Failure;
            int take=failAfter is { } limit?Math.Min(value.Length,Math.Max(0,limit-Count)):value.Length;
            value[..take].CopyTo(Buffer.AsSpan(Count));Count+=take;
            if(take!=value.Length||failAfter is { } end&&Count>=end)throw Failure;
        }
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> value){if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous writes.");Store(value);}
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> value,CancellationToken token=default){token.ThrowIfCancellationRequested();AsyncWrites++;await Task.Yield();token.ThrowIfCancellationRequested();Store(value.Span);}
        public override void Flush(){if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous flush.");}
        public override Task FlushAsync(CancellationToken token){token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        protected override void Dispose(bool disposing){if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous disposal.");Closed=true;if(failCleanup)throw CleanupFailure;}base.Dispose(disposing);}
        public override async ValueTask DisposeAsync(){if(!Closed){await Task.Yield();Closed=true;AsyncDisposed=true;if(failCleanup)throw CleanupFailure;}GC.SuppressFinalize(this);}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
    }

    private static async ValueTask Close(PdfDocument? document,Input input,bool asynchronous,Exception? primary)
    {
        try{if(document is not null)await ContentInventorySample.Close(document,asynchronous).ConfigureAwait(false);}
        catch when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
        finally{try{if(asynchronous)await input.DisposeAsync().ConfigureAwait(false);else input.Dispose();}catch when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}}
    }
    private static ValueTask Close(Destination output,bool asynchronous)=>asynchronous?output.DisposeAsync():CloseSync(output);
    private static ValueTask CloseSync(Destination output){output.Dispose();return ValueTask.CompletedTask;}
}
