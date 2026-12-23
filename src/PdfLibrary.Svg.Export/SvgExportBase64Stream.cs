namespace PdfLibrary;

// The PNG encoder writes only into the guarded, bounded private XML plan.
// No whole-PNG/base64 string, external stream or borrowed source escapes.
internal sealed class SvgExportBase64Stream:Stream
{
    private const long Storage=2560;
    private readonly SvgExportPlan plan;
    private readonly SvgExportBudget budget;
    private char[] characters=[];
    private byte[] pending=[];
    private int count;
    private bool disposed,complete;
    internal SvgExportBase64Stream(SvgExportPlan plan,SvgExportBudget budget)
    {
        this.plan=plan;this.budget=budget;budget.Reserve(Storage);
        try{budget.Work(2054);characters=new char[1024];pending=new byte[3];}
        catch{Dispose();throw;}
    }
    public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!disposed&&!complete;
    public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Write(byte[] bytes,int offset,int length)=>Write(bytes.AsSpan(offset,length));
    public override void Write(ReadOnlySpan<byte> bytes)
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(complete)throw new InvalidOperationException("The private base64 stream is complete.");
        while(!bytes.IsEmpty)
        {
            budget.Check();
            if(count!=0)
            {
                int take=Math.Min(3-count,bytes.Length);budget.Work(take);bytes[..take].CopyTo(pending.AsSpan(count));count+=take;bytes=bytes[take..];
                if(count==3){Encode(pending);count=0;}
                continue;
            }
            int length=Math.Min(768,bytes.Length);length-=length%3;
            if(length==0){budget.Work(bytes.Length);bytes.CopyTo(pending);count=bytes.Length;return;}
            Encode(bytes[..length]);bytes=bytes[length..];
        }
    }
    private void Encode(ReadOnlySpan<byte> bytes)
    {
        budget.Work(3L*bytes.Length+8);
        if(!Convert.TryToBase64Chars(bytes,characters,out int written))throw new InvalidOperationException("Bounded base64 output did not fit.");
        budget.Check();plan.Text(characters.AsSpan(0,written));
    }
    internal void Complete()
    {
        ObjectDisposedException.ThrowIf(disposed,this);if(complete)return;
        if(count!=0){Encode(pending.AsSpan(0,count));count=0;}
        complete=true;
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!disposed)
        {disposed=true;Array.Clear(characters);Array.Clear(pending);characters=[];pending=[];count=0;budget.Release(Storage);}
        base.Dispose(disposing);
    }
    public override void Flush()=>budget.Check();
    public override int Read(byte[] bytes,int offset,int length)=>throw new NotSupportedException();
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
}
