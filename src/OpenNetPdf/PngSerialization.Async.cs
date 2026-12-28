
namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private async ValueTask WriteAsyncPngPlane(BlankAsyncWriter writer, SavedImage saved, bool mask, long[] offsets, byte[] raw)
    {
        ReadOnlyMemory<byte> plane=mask?saved.Use.Image.Alpha:saved.Use.Image.Payload;
        AsyncEncryptedStreamScope? encrypted=null; Exception? primary=null;
        try
        {
            writer.Check();ChargeContentWork(256,ref writer.Work,"SaveAsync");
            offsets[saved.Object+(mask?1:0)]=writer.BytesWritten;
            var length=FormatPngObject(saved,mask,writer.Characters!,out var imageSlots);
            RecordLinearizationImageHeader(imageSlots,writer.BytesWritten);
            await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length))).ConfigureAwait(false);
            encrypted=await BeginEncryptedStreamAsync(mask?saved.AlphaLength:saved.ColorLength,writer).ConfigureAwait(false);
            if(saved.Compressed)
            {
                var encoded=await EncodeAsyncImagePlane(writer,plane,encrypted).ConfigureAwait(false);
                if(encoded.Bytes!=(mask?saved.AlphaLength:saved.ColorLength) || encoded.Trailer!=(mask?saved.AlphaTrailer:saved.ColorTrailer))
                    throw new InvalidOperationException("Image formatting length mismatch.");
            }
            else for(var at=0;at<plane.Length;)
            {
                var n=Math.Min(1024,plane.Length-at);writer.Check();ChargeContentWork(n,ref writer.Work,"SaveAsync");
                plane.Span.Slice(at,n).CopyTo(raw);
                if(encrypted is null) await WriteAsyncRawFont(writer,raw,n).ConfigureAwait(false);
                else await encrypted.WriteAsync(raw.AsMemory(0,n)).ConfigureAwait(false); at+=n;
            }
            if(encrypted is not null) {await encrypted.CompleteAsync().ConfigureAwait(false);encrypted.Dispose();encrypted=null;}
            await WriteAsyncLiteral(writer,"\nendstream\nendobj\n").ConfigureAwait(false);
        }
        catch(Exception error) {primary=error;throw;}
        finally {try{encrypted?.Dispose(primary);}finally{encrypted=null;plane=default;writer=null!;saved=default;offsets=null!;raw=null!;}}
    }

    private async ValueTask<EncodedContent> EncodeAsyncImagePlane(BlankAsyncWriter writer, ReadOnlyMemory<byte> plane,
        AsyncEncryptedStreamScope? output=null)
    {
        const long storage=397312;
        writer.Check();CheckAsyncFlateHost(writer.Token,writer.Started,writer.Deadline);
        if(storage>options.MaxAccountedStorageBytes-liveStorage) throw ContentLimit("MaxAccountedStorageBytes","SaveAsync");
        liveStorage+=storage; AsyncCompressionSink? sink=null;PortableZlibEncoderStream? codec=null;Exception? primary=null;
        try
        {
            if(plane.Length>options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream","SaveAsync");
            sink=new AsyncCompressionSink(writer,output);codec=new PortableZlibEncoderStream(sink,leaveOpen:true,checkpoint:writer.Check);
            for(var at=0;at<plane.Length;)
            {
                var n=Math.Min(1024,plane.Length-at);writer.Check();ChargeContentWork(n,ref writer.Work,"SaveAsync");
                if(n>options.MaxLifetimeContentBytes-lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes","SaveAsync");
                lifetimeContentBytes+=n;
                await codec.WriteAsync(plane.Slice(at,n),writer.Token).ConfigureAwait(false);writer.Check();at+=n;
            }
            var completing=codec;codec=null;await completing.DisposeAsync().ConfigureAwait(false);writer.Check();
            return new EncodedContent(sink.Bytes,sink.Trailer);
        }
        catch(Exception error) {primary=error;codec?.Abort();sink?.Invalidate();throw;}
        finally
        {
            try {if(codec is not null) {try{await codec.DisposeAsync().ConfigureAwait(false);}catch(Exception) when(primary is not null){MarkAsyncCleanupFailure(primary);}}}
            finally {sink?.Invalidate();sink=null;codec=null;plane=default;output=null;writer=null!;liveStorage-=storage;}
        }
    }
}
