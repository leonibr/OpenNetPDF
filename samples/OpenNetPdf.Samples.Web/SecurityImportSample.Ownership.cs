namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    private static PdfOpenOptions OpenOptions(string profile,bool owner)=>new(){
        LeaveOpen=false,Password=(owner?"sample-owner":"sample-user").AsMemory(),AllowRevision5=profile=="r5-user",
        MaxInputBytes=131072,MaxPages=1,MaxIndirectObjects=128,MaxTokenBytes=8192,MaxCollectionEntries=1024,
        MaxDirectNesting=32,MaxReferenceTraversalDepth=32,MaxContentOperatorsPerPage=4096,MaxGraphicsStateDepth=16,
        MaxPasswordCodeUnits=4096,MaxEncryptionDictionaryBytes=4096,MaxCryptFilters=4,MaxPasswordHashRounds=288,
        MaxDecryptedBytesPerOperation=1048576,MaxLifetimeDecryptedBytes=4194304,
        MaxImageResources=8,MaxImageDimension=64,MaxImagePixels=4096,MaxImageEncodedBytes=65536,MaxImageDecodedBytes=16384,
        MaxAttachments=4,MaxAttachmentEncodedBytes=8192,MaxAttachmentDecodedBytes=8192,
        MaxAttachmentAggregateEncodedBytes=32768,MaxAttachmentAggregateBytes=32768,
        MaxContentBytesPerStream=131072,MaxLifetimeContentBytes=4194304,MaxAccountedStorageBytes=67108864,
        MaxWorkPerOperation=200000000,MaxLifetimeWork=500000000,Deadline=TimeSpan.FromSeconds(30)
    };
    private static PdfDocumentBuilder CreateBuilder()=>PdfDocumentBuilder.Create(new(){
        MaxPages=4,MaxIndirectObjects=512,MaxFonts=4,MaxImages=8,MaxContentCommandsPerPage=4096,
        MaxGraphicsStateDepth=16,MaxImageDimension=64,MaxImagePixels=4096,MaxImageEncodedBytes=65536,
        MaxImageDecodedBytes=16384,MaxLifetimeImageDecodedBytes=65536,
        MaxAttachments=4,MaxAttachmentEncodedBytes=8192,MaxAttachmentDecodedBytes=8192,
        MaxAttachmentAggregateEncodedBytes=32768,MaxAttachmentAggregateBytes=32768,
        MaxContentBytesPerStream=131072,MaxLifetimeContentBytes=4194304,
        MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=32000000,MaxLifetimeWork=180000000,
        Deadline=TimeSpan.FromSeconds(30)
    });

    // Caller-owned fixed-capacity plaintext destination; async journeys reject sync writes.
    private sealed class Output(byte[] bytes,bool asynchronous):Stream
    {
        private readonly MemoryStream inner=new(bytes,true);
        internal long Written {get;private set;}
        public override bool CanRead=>false;
        public override bool CanSeek=>false;
        public override bool CanWrite=>true;
        public override long Length=>Written;
        public override long Position{get=>Written;set=>throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {if(asynchronous)throw new InvalidOperationException("Async-only destination rejects synchronous writes.");inner.Write(buffer);Written+=buffer.Length;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();inner.Write(buffer.Span);Written+=buffer.Length;return ValueTask.CompletedTask;}
        public override Task WriteAsync(byte[] buffer,int offset,int count,CancellationToken token)
            =>WriteAsync(buffer.AsMemory(offset,count),token).AsTask();
        public override void Flush(){if(asynchronous)throw new InvalidOperationException("Async-only destination rejects synchronous flush.");}
        public override Task FlushAsync(CancellationToken token){token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        protected override void Dispose(bool disposing){if(disposing)inner.Dispose();base.Dispose(disposing);}
        public override async ValueTask DisposeAsync(){await inner.DisposeAsync();GC.SuppressFinalize(this);}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
