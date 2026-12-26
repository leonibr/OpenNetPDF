namespace OpenNetPdf;

internal sealed partial class PdfRenderMeshGeometry
{
    private readonly IPdfRenderBudget budget;
    private readonly PdfRenderSource source;
    private readonly int channels;
    private RenderBuffer<Point>? points;
    private RenderBuffer<double>? colors;
    private RenderBuffer<Vertex>? vertices;
    private RenderBuffer<Patch>? patches;
    private RenderBuffer<Triangle>? triangles;
    private RenderBuffer<Edge>? edges;
    private RenderBuffer<Link>? links;
    private int[] heads=[];
    private int tileColumns,tileRows;
    private int viewportWidth,viewportHeight;
    private long headStorage;
    private bool disposed;
    private readonly record struct Point(double X,double Y,double Error=0);
    private readonly record struct Vertex(Point Point,int Color);
    private readonly record struct Patch(int Points,int Colors,bool Visible=true);
    private readonly record struct Edge(Point A,Point B,Point C,Point D);
    private readonly record struct Link(int Triangle,int Next);
    private readonly record struct Corner(Point Point,double U,double V,int Color=0);
    private readonly record struct Triangle(Corner A,Corner B,Corner C,int Patch,int Priority);

    private PdfRenderMeshGeometry(PdfRenderMeshProgram program,IPdfRenderBudget budget)
    {
        this.budget=budget;source=program.Source;channels=program.Channels;
    }

    internal static partial PdfRenderMeshGeometry Build(PdfRenderMeshProgram program,PdfRenderMatrix toDevice,
        int width,int height,IPdfRenderBudget budget)
    {
        budget.Check();budget.Reserve(256);
        PdfRenderMeshGeometry? result=null;
        try
        {
            result=new PdfRenderMeshGeometry(program,budget);
            result.points=new(budget,24);result.colors=new(budget,8);result.vertices=new(budget,32);
            result.patches=new(budget,16);result.triangles=new(budget,160);result.edges=new(budget,112);result.links=new(budget,8);
            if(program.Type is <4 or >7||program.Channels is <1 or >16||width<=0||height<=0
                ||program.Decode.Length!=4+2*program.Channels||program.Records<=0)
                throw budget.Unsupported("I48-mesh-descriptor",program.Source);
            result.viewportWidth=width;result.viewportHeight=height;
            result.Decode(program,toDevice);
            if(program.Type>=6)result.Tessellate();
            result.BuildBins(width,height);
            budget.Check();return result;
        }
        catch { if(result is null)budget.Release(256);else result.Dispose();throw; }
    }

    private void Decode(PdfRenderMeshProgram program,PdfRenderMatrix matrix)
    {
        var cursor=new Cursor(program.Payload.Span,budget,source);
        var decode=program.Decode.Span;
        int a=-1,b=-1,c=-1,pending=0,priority=0;
        for(int record=0;record<program.Records;record++)
        {
            budget.Work(1);
            if(program.Type<=5)
            {
                int flag=program.Type==4?(int)(cursor.Read(program.BitsPerFlag)&3):0;
                var point=ReadPoint(ref cursor,program,decode,matrix);
                int color=ReadColors(ref cursor,program,decode,1);
                vertices!.Add(new(point,color));int current=vertices.Count-1;
                cursor.Align();
                if(program.Type==5)
                {
                    int n=program.VerticesPerRow;
                    if(n<2)throw Invalid();
                    if(current>=n&&current%n!=0)
                    {
                        AddVertexTriangle(current-n-1,current-n,current-1,priority++);
                        AddVertexTriangle(current-n,current,current-1,priority++);
                    }
                }
                else if(pending!=0)
                {
                    if(pending==2)b=current;else {c=current;AddVertexTriangle(a,b,c,priority++);}
                    pending--;
                }
                else if(flag==0){a=current;pending=2;}
                else
                {
                    if(a<0||flag==3)throw Invalid();
                    if(flag==1)a=b;
                    b=c;c=current;AddVertexTriangle(a,b,c,priority++);
                }
            }
            else
            {
                int flag=(int)(cursor.Read(program.BitsPerFlag)&3);
                if(record==0&&flag!=0)throw Invalid();
                int offset=points!.Count,colorOffset=colors!.Count;
                // Retain the native boundary order separately from the tensor
                // order. Shared flags refer to precisely these original values.
                if(flag!=0)
                {
                    var prior=patches![patches.Count-1];
                    for(int i=0;i<4;i++){budget.Work(1);points.Add(points[prior.Points+(3*flag+i)%12]);}
                }
                int count=program.Type==6?12:16;
                for(int i=flag==0?0:4;i<count;i++)points.Add(ReadPoint(ref cursor,program,decode,matrix));
                if(flag!=0)
                {
                    var prior=patches![patches.Count-1];
                    for(int corner=0;corner<2;corner++)for(int k=0;k<channels;k++)
                    {budget.Work(1);colors.Add(colors[prior.Colors+((flag+corner)%4)*channels+k]);}
                }
                ReadColors(ref cursor,program,decode,flag==0?4:2);
                if(program.Type==6)for(int i=0;i<4;i++)points.Add(default);
                patches!.Add(new(offset,colorOffset));
            }
        }
        if(program.Type==4&&pending!=0||program.Type==5&&vertices!.Count%program.VerticesPerRow!=0)throw Invalid();
        cursor.Finish();
        if(program.Type==6)for(int i=0;i<patches!.Count;i++)Coons(patches[i]);
    }

    private Point ReadPoint(ref Cursor cursor,PdfRenderMeshProgram program,ReadOnlySpan<double> decode,PdfRenderMatrix matrix)
    {
        uint rawX=cursor.Read(program.BitsPerCoordinate),rawY=cursor.Read(program.BitsPerCoordinate);
        double x=Decoded(rawX,program.BitsPerCoordinate,decode[0],decode[1]);
        double y=Decoded(rawY,program.BitsPerCoordinate,decode[2],decode[3]);
        var ix=DecodedInterval(rawX,program.BitsPerCoordinate,decode[0],decode[1]);
        var iy=DecodedInterval(rawY,program.BitsPerCoordinate,decode[2],decode[3]);
        budget.Work(12);var point=matrix.Point(x,y);
        var dx=Plus(Plus(Times(Exact(matrix.A),ix),Times(Exact(matrix.C),iy)),Exact(matrix.E));
        var dy=Plus(Plus(Times(Exact(matrix.B),ix),Times(Exact(matrix.D),iy)),Exact(matrix.F));
        return Enclosed(Finite(point.X),Finite(point.Y),dx,dy);
    }
    private int ReadColors(ref Cursor cursor,PdfRenderMeshProgram program,ReadOnlySpan<double> decode,int count)
    {
        int offset=colors!.Count;
        for(int i=0;i<count;i++)for(int k=0;k<channels;k++)
            colors.Add(Decoded(cursor.Read(program.BitsPerComponent),program.BitsPerComponent,decode[4+2*k],decode[5+2*k]));
        return offset;
    }
    private double Decoded(uint value,int bits,double left,double right)
    {
        budget.Work(8);double maximum=bits==32?(double)uint.MaxValue:(1UL<<bits)-1;
        if(left==right||value==0)return Finite(left);if(value==maximum)return Finite(right);
        double t=value/maximum;
        return Finite(left*(1-t)+right*t);
    }
    private void AddVertexTriangle(int a,int b,int c,int priority)
    {
        var first=vertices![a];var second=vertices[b];var third=vertices[c];
        if(Outside(first.Point,second.Point,third.Point))return;
        if(Math.Max(first.Point.Error,Math.Max(second.Point.Error,third.Point.Error))>1.0/16)
            throw budget.Limit("MaxCurveSubdivisionDepth");
        budget.PathSegments(3);
        triangles!.Add(new(new(first.Point,0,0,first.Color),new(second.Point,0,0,second.Color),
            new(third.Point,0,0,third.Color),-1,priority));
    }
    private double Finite(double value)
    {if(!double.IsFinite(value))throw budget.Unsupported("I48-mesh-numeric-profile",source);return value;}
    private PdfException Invalid()=>budget.Unsupported("I48-mesh-descriptor",source);

    private ref struct Cursor
    {
        private readonly ReadOnlySpan<byte> bytes;
        private readonly IPdfRenderBudget budget;
        private readonly PdfRenderSource source;
        private long bit;
        internal Cursor(ReadOnlySpan<byte> bytes,IPdfRenderBudget budget,PdfRenderSource source)
        {this.bytes=bytes;this.budget=budget;this.source=source;bit=0;}
        internal uint Read(int count)
        {
            if(count is <1 or >32||count>8L*bytes.Length-bit)throw budget.Unsupported("I48-mesh-descriptor",source);
            budget.Work(count);uint value=0;
            for(int i=0;i<count;i++,bit++)value=value<<1|(uint)(bytes[(int)(bit>>3)]>>(7-(int)(bit&7))&1);
            return value;
        }
        internal void Align(){int count=(int)((8-(bit&7))&7);if(count!=0)_=Read(count);}
        internal void Finish(){long remaining=8L*bytes.Length-bit;if(remaining>7)throw budget.Unsupported("I48-mesh-descriptor",source);if(remaining!=0)_=Read((int)remaining);}
    }

    public partial void Dispose()
    {
        if(disposed)return;disposed=true;
        points?.Dispose();colors?.Dispose();vertices?.Dispose();patches?.Dispose();triangles?.Dispose();
        edges?.Dispose();links?.Dispose();
        Array.Clear(heads);heads=[];if(headStorage!=0){budget.Release(headStorage);headStorage=0;}
        budget.Release(256);
    }
}
