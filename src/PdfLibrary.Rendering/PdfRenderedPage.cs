namespace PdfLibrary;

public sealed partial class PdfRenderedPage:IDisposable
{
    private byte[]? pixels;
    private int active;
    private long copyWork;
    private readonly long maximumWork;
    private readonly string operation;
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public double Dpi { get; }
    public int SourcePageIndex { get; }
    public PdfPageBox EffectiveRegion { get; }
    public int EffectiveRotation { get; }
    public PdfRenderedPixelFormat Format=>PdfRenderedPixelFormat.Rgba32StraightSrgb;
    public PdfRenderReport Report { get; }
    internal PdfRenderedPage(byte[] owned,RenderFrame frame,double dpi,int page,PdfRenderReport report,long work,long maximum,string operation)
    {pixels=owned;Width=frame.Width;Height=frame.Height;Stride=frame.Stride;Dpi=dpi;SourcePageIndex=page;EffectiveRegion=frame.Region;
        EffectiveRotation=frame.Rotation;Report=report;copyWork=work;maximumWork=maximum;this.operation=operation;}
    public void CopyPixels(Span<byte> destination)
    {
        Enter();try{var source=pixels??throw new ObjectDisposedException(nameof(PdfRenderedPage));if(destination.Length<source.Length)throw new ArgumentException("Destination is too small.",nameof(destination));
            Charge(source.Length);for(int at=0;at<source.Length;at+=1024){int n=Math.Min(1024,source.Length-at);source.AsSpan(at,n).CopyTo(destination.Slice(at,n));}}
        finally{Exit();}
    }
    public void CopyRow(int rowIndex,Span<byte> destination)
    {
        Enter();try{var source=pixels??throw new ObjectDisposedException(nameof(PdfRenderedPage));if((uint)rowIndex>=(uint)Height)throw new ArgumentOutOfRangeException(nameof(rowIndex));
            if(destination.Length<Stride)throw new ArgumentException("Destination is too small.",nameof(destination));Charge(Stride);int start=rowIndex*Stride;
            for(int at=0;at<Stride;at+=1024){int n=Math.Min(1024,Stride-at);source.AsSpan(start+at,n).CopyTo(destination.Slice(at,n));}}
        finally{Exit();}
    }
    private void Charge(long bytes,string? operationName=null){if(bytes>maximumWork-copyWork)throw new PdfException("ResourceLimitExceeded",operationName??operation,limitName:"MaxWork",featureId:"PDF-080");copyWork+=bytes;}
    private void Enter(){if(Interlocked.CompareExchange(ref active,1,0)!=0)throw new InvalidOperationException("A rendered-page operation is already active.");}
    private void Exit()=>Volatile.Write(ref active,0);
    public void Dispose(){Enter();try{if(pixels is { } owned){Array.Clear(owned);pixels=null;}}finally{Exit();}}
}
