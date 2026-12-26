using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private long lifetimeImageDecodedBytes;

    public PdfImage AddPng(Stream source, PdfPngOptions? options = null, CancellationToken cancellationToken = default)
    {
        var snapshot = SnapshotPng(source, options); EnterOperation(access: AuthorizationAccess.General);
        return RegisterPng(source, snapshot, cancellationToken, false).GetAwaiter().GetResult();
    }

    public Task<PdfImage> AddPngAsync(Stream source, PdfPngOptions? options = null, CancellationToken cancellationToken = default)
    {
        var snapshot = SnapshotPng(source, options); EnterOperation(access: AuthorizationAccess.General);
        return RegisterPng(source, snapshot, cancellationToken, true);
    }

    private static PdfPngOptions SnapshotPng(Stream source, PdfPngOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source); options ??= new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxChunks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInflatedBytes);
        return new PdfPngOptions { LeaveOpen=options.LeaveOpen, MaxInputBytes=options.MaxInputBytes,
            MaxDimension=options.MaxDimension, MaxPixels=options.MaxPixels, MaxChunks=options.MaxChunks,
            MaxDecodedBytes=options.MaxDecodedBytes, MaxInflatedBytes=options.MaxInflatedBytes };
    }

    private async Task<PdfImage> RegisterPng(Stream source, PdfPngOptions png, CancellationToken token, bool asynchronous)
    {
        var operation=asynchronous?"AddPngAsync":"AddPng"; var started=Stopwatch.GetTimestamp();
        long work=0, ownedStorage=0; var acquired=false; var sourceDisposed=false; var committed=false;
        Exception? primary=null; PdfImage? image=null; byte[] encoded=[]; PdfImage[]? nextImages=null;
        try
        {
            ThrowIfDisposed(); Check();
            if(!source.CanRead) throw new ArgumentException("PNG source must be readable.",nameof(source)); acquired=true;
            if(images.Length+copiedImageCount>=this.options.MaxImages || images.Length>=Array.MaxLength) throw Limit("MaxImages");
            // Transaction/callback/snapshot owners plus optional suspended asynchronous context.
            Reserve(asynchronous?8192:4096); Reserve(ArrayStorage(1)); var probe=new byte[1];
            var length=0;
            while(true)
            {
                Check();
                if(length==png.MaxInputBytes)
                {
                    Charge(1); var extra=asynchronous ? await source.ReadAsync(probe.AsMemory(),token).ConfigureAwait(false):source.Read(probe.AsSpan()); Check();
                    if(extra is <0 or >1) throw new IOException("Invalid PNG source read count.");
                    if(extra!=0) throw Limit("MaxInputBytes"); break;
                }
                if(length==encoded.Length)
                {
                    var capacity=(int)Math.Min(Math.Min(png.MaxInputBytes,Array.MaxLength),Math.Max(1024L,2L*encoded.Length));
                    if(capacity<=encoded.Length) throw Limit("MaxInputBytes");
                    Reserve(ArrayStorage(capacity)); Charge(capacity); var next=new byte[capacity];
                    for(var at=0;at<length;) {var n=Math.Min(1024,length-at);Charge(n);encoded.AsSpan(at,n).CopyTo(next.AsSpan(at));at+=n;}
                    var old=encoded.Length; encoded=next; if(old!=0) Release(ArrayStorage(old));
                }
                var requested=(int)Math.Min(Math.Min(1024,encoded.Length-length),png.MaxInputBytes-length);
                Charge(requested);
                var read=asynchronous ? await source.ReadAsync(encoded.AsMemory(length,requested),token).ConfigureAwait(false):source.Read(encoded.AsSpan(length,requested)); Check();
                if(read<0 || read>requested) throw new IOException("Invalid PNG source read count."); if(read==0) break; length+=read;
            }
            var planes=PngStructure.Read(encoded,length,png,Charge,Reserve,Release,Decoded,operation,asynchronous);
            var encodedCapacity=encoded.Length; encoded=[]; Release(ArrayStorage(encodedCapacity));
            probe=[]; Release(ArrayStorage(1));
            Reserve(ImageStorage); Charge(1);
            image=new PdfImage(this,planes.Width,planes.Height,planes.Components,planes.Color,planes.HasAlpha?planes.Alpha:null);
            planes.Color=[];planes.Alpha=[];
            Reserve(ArrayStorage(images.Length+1,8)); Charge(images.Length+1L); nextImages=new PdfImage[images.Length+1];
            for(var i=0;i<images.Length;i++) {Charge(1);nextImages[i]=images[i];} nextImages[^1]=image;
            if(!png.LeaveOpen)
            {
                sourceDisposed=true;
                if(asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose();
            }
            Check(); Charge(1);
            var retained=ImageStorage+ArrayStorage(image.Length)+(image.HasAlpha?ArrayStorage(image.Alpha.Length):0)+ArrayStorage(nextImages.Length,8);
            var oldSlots=images.Length==0?0:ArrayStorage(images.Length,8);
            images=nextImages; liveStorage-=oldSlots; ownedStorage-=retained; committed=true; return image;
        }
        catch(Exception error) {primary=error;throw;}
        finally
        {
            try
            {
                if(acquired && !png.LeaveOpen && !sourceDisposed)
                {
                    sourceDisposed=true;
                    try {if(asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose();}
                    catch(Exception) when(primary is not null) {try {primary.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){}}
                }
            }
            finally
            {
                if(!committed) image?.Release(); image=null; nextImages=null; encoded=[]; source=null!;
                liveStorage-=ownedStorage; ExitOperation();
            }
        }
        void Check() {token.ThrowIfCancellationRequested();if(Stopwatch.GetElapsedTime(started)>=this.options.Deadline) throw Limit("Deadline");}
        void Charge(long n) {Check();if(n>this.options.MaxWorkPerOperation-work) throw Limit("MaxWorkPerOperation");if(n>this.options.MaxLifetimeWork-lifetimeWork) throw Limit("MaxLifetimeWork");work=checked(work+n);lifetimeWork=checked(lifetimeWork+n);}
        void Reserve(long n) {Check();if(n>this.options.MaxAccountedStorageBytes-liveStorage) throw Limit("MaxAccountedStorageBytes");liveStorage+=n;ownedStorage+=n;}
        void Release(long n) {liveStorage-=n;ownedStorage-=n;}
        void Decoded(long n)
        {
            var remaining=this.options.MaxLifetimeImageDecodedBytes-lifetimeImageDecodedBytes;
            // Preserve reached prefixes even if the following checkpoint cancels the attempt.
            lifetimeImageDecodedBytes+=Math.Min(n,remaining);Check();
            if(n>remaining) throw Limit("MaxLifetimeImageDecodedBytes");
        }
        PdfException Limit(string name)=>new("ResourceLimitExceeded",operation,name,"PDF-080");
    }
}
