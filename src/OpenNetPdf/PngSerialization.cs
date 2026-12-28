
namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private SavedImage PrepareImage(SavedImage saved, PdfContentCompression compression, Action<long> charge, string operation="Save")
    {
        var image=saved.Use.Image;
        if(!image.IsPng) return saved;
        if(image.Length>options.MaxContentBytesPerStream || image.HasAlpha && image.Alpha.Length>options.MaxContentBytesPerStream)
            throw ContentLimit("MaxContentBytesPerStream",operation);
        if(compression==PdfContentCompression.None) return saved with {ColorLength=image.Length,AlphaLength=image.HasAlpha?image.Alpha.Length:0};
        var color=EncodeImagePlane(image.Payload,null,charge,operation);
        var alpha=image.HasAlpha?EncodeImagePlane(image.Alpha,null,charge,operation):default;
        return saved with {Compressed=true,ColorLength=color.Bytes,ColorTrailer=color.Trailer,AlphaLength=alpha.Bytes,AlphaTrailer=alpha.Trailer};
    }

    private EncodedContent EncodeImagePlane(ReadOnlyMemory<byte> plane, ByteFragment? output, Action<long> charge, string operation)
    {
        charge(1);
        const long storage=393216;
        if(storage>options.MaxAccountedStorageBytes-liveStorage) throw ContentLimit("MaxAccountedStorageBytes",operation);
        var comparisonPlan=OptimizationPlaintextComparison?optimizationPlan:null;
        if(comparisonPlan is null)liveStorage+=storage;else comparisonPlan.Reserve(storage);
        PngEncodeSink? sink=null; PortableZlibEncoderStream? codec=null; Exception? primary=null;
        try
        {
            if(plane.Length>options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream",operation);
            sink=new PngEncodeSink(output,charge); codec=new PortableZlibEncoderStream(sink,leaveOpen:true,checkpoint:()=>charge(0));
            for(var at=0;at<plane.Length;)
            {
                var n=Math.Min(1024,plane.Length-at);charge(n);
                if(n>options.MaxLifetimeContentBytes-lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes",operation);
                lifetimeContentBytes+=n;comparisonPlan?.Decoded(n); codec.Write(plane.Span.Slice(at,n));charge(1);at+=n;
            }
            var completing=codec;codec=null;completing.Dispose();charge(1);
            comparisonPlan?.Encoded(sink.Bytes);return new EncodedContent(sink.Bytes,sink.Trailer);
        }
        catch(Exception error) {primary=error;codec?.Abort();sink?.Invalidate();throw;}
        finally
        {
            try {if(codec is not null) {try{codec.Dispose();}catch(Exception) when(primary is not null){MarkAsyncCleanupFailure(primary);}}}
            finally {sink?.Invalidate();codec=null;sink=null;plane=default;if(comparisonPlan is null)liveStorage-=storage;else comparisonPlan.Release(storage);}
        }
    }

    private sealed class PngEncodeSink(ByteFragment? output, Action<long> charge):Stream
    {
        internal long Bytes; internal uint Trailer; private bool invalid;
        internal void Invalidate(){invalid=true;output=null;}
        public override void Write(ReadOnlySpan<byte> bytes)
        {
            ObjectDisposedException.ThrowIf(invalid,this);
            for(var at=0;at<bytes.Length;)
            {var n=Math.Min(1024,bytes.Length-at);charge(n);var part=bytes.Slice(at,n);foreach(var value in part) Trailer=(Trailer<<8)|value;output?.Invoke(part);Bytes=checked(Bytes+n);at+=n;}
        }
        public override void Write(byte[] b,int o,int n)=>Write(b.AsSpan(o,n));
        public override void Flush()=>charge(1);public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!invalid;
        public override long Length=>Bytes;public override long Position{get=>Bytes;set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
