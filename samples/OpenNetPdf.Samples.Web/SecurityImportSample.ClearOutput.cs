using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    private const int ClearOutputLimit=262144;
    private sealed class ClearSaved(byte[] bytes,PdfSaveReport report,object destination):IDisposable
    {
        internal byte[] Bytes {get;}=bytes;
        internal PdfSaveReport Report {get;}=report;
        internal object Destination {get;}=destination;
        public void Dispose()=>CryptographicOperations.ZeroMemory(Bytes);
    }

    private static PdfSaveOptions ClearSaveOptions(bool consent=true,long limit=ClearOutputLimit,bool leaveOpen=false)=>new(){
        CleartextOutput=consent?PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin:PdfCleartextOutputPolicy.RefuseEncryptedOrigin,
        MaxOutputBytes=limit,LeaveOpen=leaveOpen,Deadline=TimeSpan.FromSeconds(30)};

    private static Task<PdfSaveReport> SaveTo(PdfDocumentBuilder builder,Stream destination,PdfSaveOptions options,
        bool asynchronous,CancellationToken token)=>asynchronous?builder.SaveAsync(destination,options,token)
            :Task.FromResult(builder.Save(destination,options,token));

    private static async Task<ClearSaved> SaveClear(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        var destination=new ClearDestination(asynchronous);
        try
        {
            // A fresh explicit option is supplied on each actual save, never retained on the builder.
            var report=await SaveTo(builder,destination,ClearSaveOptions(),asynchronous,token);
            if(report.Security is null)throw new InvalidOperationException("An actual library save omitted its security facts.");
            return new(destination.CopyWritten(),report,destination.Observe());
        }
        finally{try{await destination.DisposeAsync();}finally{destination.Release();}}
    }

    // Independently owned fixed plaintext buffer. Closing records ownership observations;
    // the caller releases/wipes its buffer after copying/reporting, including on failure.
    private sealed class ClearDestination(bool asynchronous,int? failAfter=null,bool failDispose=false,
        CancellationTokenSource? cancelOnPrefix=null):Stream
    {
        private byte[]? bytes=new byte[ClearOutputLimit];
        internal int Count {get;private set;}
        internal bool Closed {get;private set;}
        private bool asyncDisposed;private int asyncWrites;
        internal IOException WriteFailure {get;}=new("The fixed clear-copy destination refused a write.");
        internal IOException DisposeFailure {get;}=new("The fixed clear-copy destination refused cleanup.");
        internal byte[] CopyWritten()=>bytes!.AsSpan(0,Count).ToArray();
        internal object Observe()=>new{bytesWritten=Count,closed=Closed,asyncDisposed,asyncWrites};
        internal void Release(){if(bytes is { } value){bytes=null;CryptographicOperations.ZeroMemory(value);}}
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!Closed;
        public override long Length=>Count;
        public override long Position{get=>Count;set=>throw new NotSupportedException();}
        private void Store(ReadOnlySpan<byte> value)
        {
            ObjectDisposedException.ThrowIf(Closed,this);
            if(value.Length>ClearOutputLimit-Count)throw new IOException("The bounded clear-copy destination is full.");
            int end=cancelOnPrefix is not null?32:failAfter??ClearOutputLimit;
            int accepted=Math.Min(value.Length,Math.Max(0,end-Count));
            value[..accepted].CopyTo(bytes!.AsSpan(Count));Count+=accepted;
            if(cancelOnPrefix is not null&&Count>=end){cancelOnPrefix.Cancel();throw new OperationCanceledException(cancelOnPrefix.Token);}
            if(accepted!=value.Length||failAfter is not null&&Count>=end)throw WriteFailure;
        }
        public override void Write(byte[] value,int offset,int count)=>Write(value.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> value)
        {if(asynchronous)throw new InvalidOperationException("Async-only clear destination rejects synchronous writes.");Store(value);}
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> value,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();asyncWrites++;await Task.Yield();token.ThrowIfCancellationRequested();Store(value.Span);}
        public override Task WriteAsync(byte[] value,int offset,int count,CancellationToken token)
            =>WriteAsync(value.AsMemory(offset,count),token).AsTask();
        public override void Flush(){if(asynchronous)throw new InvalidOperationException("Async-only clear destination rejects synchronous flush.");}
        public override Task FlushAsync(CancellationToken token){token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        protected override void Dispose(bool disposing)
        {
            if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async-only clear destination rejects synchronous disposal.");
                Closed=true;if(failDispose)throw DisposeFailure;}
            base.Dispose(disposing);
        }
        public override ValueTask DisposeAsync()
        {if(!Closed){Closed=true;asyncDisposed=true;if(failDispose)throw DisposeFailure;}GC.SuppressFinalize(this);return ValueTask.CompletedTask;}
        public override int Read(byte[] value,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
