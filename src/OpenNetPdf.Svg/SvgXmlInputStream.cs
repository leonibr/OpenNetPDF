namespace OpenNetPdf;

// Only an owned byte array is exposed to XmlReader. A large XML token still
// crosses budget/cancellation checkpoints every <=1024 source bytes.
internal sealed class SvgXmlInputStream(byte[] bytes,int length,SvgImportBudget budget):Stream
{
    private int position;
    public override bool CanRead=>true;
    public override bool CanSeek=>false;
    public override bool CanWrite=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
    public override int Read(Span<byte> buffer)
    {
        int n=Math.Min(1024,Math.Min(buffer.Length,length-position));budget.Work(32L*n+1);
        bytes.AsSpan(position,n).CopyTo(buffer);position+=n;return n;
    }
    public override void Flush()=>throw new NotSupportedException();
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
}
