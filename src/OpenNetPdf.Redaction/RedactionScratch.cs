using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed class RedactionScratch : Stream
{
    private readonly IPdfScratchLease lease;
    private readonly Stream inner;
    private readonly RedactionBudget budget;
    private readonly bool asynchronous;
    private readonly long maximum;
    private byte[]? buffer;
    private long extent;
    private bool closed;
    private RedactionScratch(IPdfScratchLease lease,Stream inner,RedactionBudget budget,bool asynchronous,long maximum)
    {this.lease=lease;this.inner=inner;this.budget=budget;this.asynchronous=asynchronous;this.maximum=maximum;}

    internal static async ValueTask<RedactionScratch> Create(PdfRedactionOptions options,RedactionBudget budget,
        bool asynchronous,PdfRedactionCandidate candidate)
    {
        budget.Reserve(512);budget.Work(16);budget.Check();
        IPdfScratchLease? lease=asynchronous
            ?await options.AsyncScratchFactory!.CreateAsync(new(options.Limits.MaxScratchBytes),budget.Token).ConfigureAwait(false)
            :options.ScratchFactory!.Create(new(options.Limits.MaxScratchBytes),budget.Token);
        RedactionScratch? scratch=null;Exception? primary=null;
        try
        {
            budget.Check();
            if(lease is null)throw new ArgumentException("Scratch factory returned no lease.","ScratchFactory");
            var stream=lease.Stream;long maximum=lease.MaximumBytes;
            if(stream is not null&&candidate.IsScratchAlias(stream))
            {
                // A hostile/incorrect lease cannot acquire ownership of caller source/output.
                lease=null;throw new ArgumentException("Scratch must not alias source or destination.","ScratchFactory");
            }
            if(stream is null||!stream.CanRead||!stream.CanWrite||!stream.CanSeek||maximum<=0
                ||maximum>options.Limits.MaxScratchBytes||stream.Length!=0||stream.Position!=0)
                throw new ArgumentException("Scratch must be empty, readable, writable, seekable and bounded.","ScratchFactory");
            candidate.ValidateScratch(stream);
            budget.Work(1024); // extra pre-wipe before zeroing the private scratch extent
            scratch=new(lease,stream,budget,asynchronous,maximum);scratch.buffer=budget.Bytes(1024);
            int read=asynchronous?await stream.ReadAsync(scratch.buffer.AsMemory(0,1),budget.Token).ConfigureAwait(false)
                :stream.Read(scratch.buffer,0,1);
            budget.Check();if(read!=0)throw new ArgumentException("Empty scratch returned content.","ScratchFactory");
            stream.Position=0;return scratch;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            if(primary is not null&&lease is not null)
            {
                try{if(scratch is not null)await scratch.DisposeAsync().ConfigureAwait(false);
                    else if(asynchronous)await lease.DisposeAsync().ConfigureAwait(false);else lease.Dispose();}
                catch{try{primary.Data["PdfLibrary.CleanupFailed"]=true;}catch{}}
            }
        }
    }
    public override bool CanRead=>!closed;
    public override bool CanSeek=>!closed;
    public override bool CanWrite=>!closed;
    public override long Length {get{Active();return inner.Length;}}
    public override long Position {get{Active();return inner.Position;}set{Active();budget.Work(1);if(value<0||value>extent)throw new IOException("Scratch seek exceeds staged extent.");inner.Position=value;}}
    public override long Seek(long offset,SeekOrigin origin)
    {
        long basis=origin switch{SeekOrigin.Begin=>0,SeekOrigin.Current=>Position,SeekOrigin.End=>Length,_=>throw new ArgumentOutOfRangeException(nameof(origin))};
        Position=checked(basis+offset);return Position;
    }
    public override void SetLength(long value)
    {Active();if(value<0||value>maximum)throw budget.Limit("MaxScratchBytes");budget.Work(1);inner.SetLength(value);extent=Math.Max(extent,value);}
    private void AdmitWrite(int count)
    {
        Active();long position=inner.Position;
        if(position<0||count>maximum-position)throw budget.Limit("MaxScratchBytes");
        if(count>budget.Limits.MaxOutputBytes-position)throw budget.Limit("MaxOutputBytes");
        budget.Work(checked(2L*count+1));extent=Math.Max(extent,checked(position+count));
    }
    public override void Write(byte[] bytes,int offset,int count)=>Write(bytes.AsSpan(offset,count));
    public override void Write(ReadOnlySpan<byte> bytes)
    {AdmitWrite(bytes.Length);inner.Write(bytes);budget.Check();}
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes,CancellationToken token=default)
    {AdmitWrite(bytes.Length);await inner.WriteAsync(bytes,budget.Token).ConfigureAwait(false);budget.Check();}
    public override Task WriteAsync(byte[] bytes,int offset,int count,CancellationToken token)
        =>WriteAsync(bytes.AsMemory(offset,count),token).AsTask();
    public override int Read(byte[] bytes,int offset,int count)=>Read(bytes.AsSpan(offset,count));
    public override int Read(Span<byte> bytes)
    {Active();budget.Work(bytes.Length);int count=inner.Read(bytes);budget.Check();return count;}
    public override async ValueTask<int> ReadAsync(Memory<byte> bytes,CancellationToken token=default)
    {Active();budget.Work(bytes.Length);int count=await inner.ReadAsync(bytes,budget.Token).ConfigureAwait(false);budget.Check();return count;}
    public override void Flush(){Active();budget.Check();inner.Flush();budget.Check();}
    public override async Task FlushAsync(CancellationToken token)
    {Active();budget.Check();await inner.FlushAsync(budget.Token).ConfigureAwait(false);budget.Check();}
    internal async ValueTask CopyCandidate(Stream destination,bool asynchronous)
    {
        long remaining=Length;Position=0;
        while(remaining!=0)
        {
            int take=(int)Math.Min(buffer!.Length,remaining);
            int count=asynchronous?await ReadAsync(buffer.AsMemory(0,take),budget.Token).ConfigureAwait(false):Read(buffer,0,take);
            if(count<=0||count>take)throw new IOException("Candidate scratch ended before its frozen extent.");
            budget.Work(count);
            if(asynchronous)await destination.WriteAsync(buffer.AsMemory(0,count),budget.Token).ConfigureAwait(false);
            else destination.Write(buffer,0,count);
            budget.Check();remaining-=count;
        }
        if(asynchronous)await destination.FlushAsync(budget.Token).ConfigureAwait(false);else destination.Flush();
        budget.Check();
    }
    public override async ValueTask DisposeAsync()
    {
        if(closed)return;closed=true;Exception? primary=null;
        try
        {
            if(buffer is not null)CryptographicOperations.ZeroMemory(buffer);
            if(extent!=0)
            {
                inner.Position=0;long left=extent;
                while(left!=0)
                {
                    int count=(int)Math.Min(buffer!.Length,left);
                    if(asynchronous)await inner.WriteAsync(buffer.AsMemory(0,count),CancellationToken.None).ConfigureAwait(false);
                    else inner.Write(buffer,0,count);
                    left-=count;
                }
                inner.SetLength(0);
                if(asynchronous)await inner.FlushAsync(CancellationToken.None).ConfigureAwait(false);else inner.Flush();
            }
        }
        catch(Exception error){primary=error;}
        finally
        {
            try{if(asynchronous)await lease.DisposeAsync().ConfigureAwait(false);else lease.Dispose();}
            catch(Exception error){primary??=error;}
            finally{budget.Clear(buffer);buffer=null;budget.Release(512);}
        }
        if(primary is not null)ExceptionDispatchInfo.Capture(primary).Throw();
        GC.SuppressFinalize(this);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            var pending=DisposeAsync();if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous scratch disposal suspended.");
            pending.GetAwaiter().GetResult();
        }
        base.Dispose(disposing);
    }
    private void Active()=>ObjectDisposedException.ThrowIf(closed,this);
}
