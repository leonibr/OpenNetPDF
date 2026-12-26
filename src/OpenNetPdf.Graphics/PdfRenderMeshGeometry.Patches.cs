namespace OpenNetPdf;

internal sealed partial class PdfRenderMeshGeometry
{
    private double maximumControlError;
    // Tensor indices: first u, then v. The first twelve stored points remain
    // the original clockwise perimeter, shared by Coons and tensor records.
    private static int TensorIndex(int u,int v)=>(u,v) switch
    {
        (0,0)=>0,(0,1)=>1,(0,2)=>2,(0,3)=>3,(1,3)=>4,(2,3)=>5,(3,3)=>6,
        (3,2)=>7,(3,1)=>8,(3,0)=>9,(2,0)=>10,(1,0)=>11,
        (1,1)=>12,(1,2)=>13,(2,2)=>14,(2,1)=>15,_=>throw new InvalidOperationException()
    };
    private Point Net(Patch patch,int u,int v)=>points![patch.Points+TensorIndex(u,v)];

    private void Coons(Patch patch)
    {
        for(int u=1;u<3;u++)for(int v=1;v<3;v++)
        {
            budget.Work(1);double a=u/3.0,b=v/3.0;
            // Degree elevation of the four boundary curves minus the bilinear
            // corner surface is the exact bicubic Coons tensor construction.
            var sides=Add(Blend(Net(patch,0,v),Net(patch,3,v),a),Blend(Net(patch,u,0),Net(patch,u,3),b));
            var corners=Blend(Blend(Net(patch,0,0),Net(patch,3,0),a),Blend(Net(patch,0,3),Net(patch,3,3),a),b);
            points![patch.Points+TensorIndex(u,v)]=Subtract(sides,corners);
        }
    }

    private void Tessellate()
    {
        int depth=0;
        for(int i=0;i<patches!.Count;i++)
        {
            var patch=patches[i];double uu=0,vv=0,uv=0,error=0;
            if(OutsidePatch(patch)){patches[i]=patch with{Visible=false};continue;}
            for(int u=0;u<4;u++)for(int v=0;v<4;v++)
            {
                budget.Work(1);error=Math.Max(error,Net(patch,u,v).Error);
                if(u<2)uu=Math.Max(uu,Length(Scale(Add(Subtract(Net(patch,u+2,v),Scale(Net(patch,u+1,v),2)),Net(patch,u,v)),6)));
                if(v<2)vv=Math.Max(vv,Length(Scale(Add(Subtract(Net(patch,u,v+2),Scale(Net(patch,u,v+1),2)),Net(patch,u,v)),6)));
                if(u<3&&v<3)uv=Math.Max(uv,Length(Scale(Add(Subtract(Net(patch,u+1,v+1),Net(patch,u+1,v)),Subtract(Net(patch,u,v),Net(patch,u,v+1))),9)));
            }
            // Linear interpolation on each axis: h²(max|Suu|+max|Svv|)/8.
            // Splitting the bilinear cell along its diagonal adds h²|maxSuv|/4.
            // Bernstein convex hulls bound all three derivative fields. L1
            // norms dominate Euclidean device distance. Keep half the permitted
            // 1/8px envelope for decoding/evaluation roundoff and edge sharing.
            double bound=Up(Up(uu/8+vv/8)+uv/4);int needed=0;
            if(error>1.0/128)throw budget.Limit("MaxCurveSubdivisionDepth");
            maximumControlError=Math.Max(maximumControlError,error);
            while(bound>1.0/16)
            {
                budget.Work(1);if(needed==32)throw budget.Limit("MaxCurveSubdivisionDepth");
                bound=Up(bound/4);needed++;
            }
            depth=Math.Max(depth,needed);
        }
        // A common dyadic partition is deliberate: separately adaptive boundary
        // meshes otherwise create T junctions. Hull clipping prunes offscreen
        // subtrees without changing the depth of any potentially visible cell.
        for(int p=0;p<patches.Count;p++)
        {
            if(patches[p].Visible)TessellatePatch(p,depth);
        }
    }

    private readonly record struct Cell(long U,long V,long Size,int Depth);
    private void TessellatePatch(int index,int depth)
    {
        var patch=patches![index];long n=1L<<depth;
        int e0=EdgeFor(patch,0),e1=EdgeFor(patch,1),e2=EdgeFor(patch,2),e3=EdgeFor(patch,3);
        // Depth-first quadtree: at most three pending siblings per level.
        const int capacity=97;
        const long storage=256+capacity*32L+capacity*16L*24+32L*24;
        budget.Reserve(storage);Point[]? nets=null,scratch=null;Cell[]? stack=null;
        try
        {
            budget.Work(2L*(capacity*16+32+capacity));
            nets=new Point[capacity*16];scratch=new Point[32];stack=new Cell[capacity];
            for(int u=0;u<4;u++)for(int v=0;v<4;v++){budget.Work(1);nets[4*u+v]=Net(patch,u,v);}
            int count=1;stack[0]=new(0,0,n,0);
            while(count!=0)
            {
                budget.Work(1);int slot=--count;var cell=stack[slot];var net=nets.AsSpan(16*slot,16);
                if(OutsideNet(net))continue;
                if(cell.Depth==depth)
                {
                    budget.PathSegments(6);double u0=cell.U/(double)n,u1=(cell.U+1)/(double)n,v0=cell.V/(double)n,v1=(cell.V+1)/(double)n;
                    var a=new Corner(Grid(cell.U,cell.V),u0,v0);var b=new Corner(Grid(cell.U,cell.V+1),u0,v1);
                    var c=new Corner(Grid(cell.U+1,cell.V+1),u1,v1);var d=new Corner(Grid(cell.U+1,cell.V),u1,v0);
                    triangles!.Add(new(a,b,c,index,index));triangles.Add(new(a,c,d,index,index));
                    continue;
                }
                if(cell.Depth>=32||count>capacity-4)throw budget.Limit("MaxCurveSubdivisionDepth");
                SplitSurface(net,scratch.AsSpan(0,16),scratch.AsSpan(16,16),true);
                SplitSurface(scratch.AsSpan(0,16),nets.AsSpan(16*count,16),nets.AsSpan(16*(count+1),16),false);
                SplitSurface(scratch.AsSpan(16,16),nets.AsSpan(16*(count+2),16),nets.AsSpan(16*(count+3),16),false);
                long half=cell.Size/2;int next=cell.Depth+1;
                stack[count++]=new(cell.U,cell.V,half,next);
                stack[count++]=new(cell.U,cell.V+half,half,next);
                stack[count++]=new(cell.U+half,cell.V,half,next);
                stack[count++]=new(cell.U+half,cell.V+half,half,next);
            }
        }
        finally {if(nets is not null)Array.Clear(nets);if(scratch is not null)Array.Clear(scratch);if(stack is not null)Array.Clear(stack);budget.Release(storage);}

        Point Grid(long u,long v)
        {
            budget.Work(1);Point point;
            if(u==0)point=EdgePoint(e0,v,n);
            else if(v==n)point=EdgePoint(e1,u,n);
            else if(u==n)point=EdgePoint(e2,n-v,n);
            else if(v==0)point=EdgePoint(e3,n-u,n);
            else
            {
                double a=u/(double)n,b=v/(double)n;
                point=Bezier(Bezier(Net(patch,0,0),Net(patch,0,1),Net(patch,0,2),Net(patch,0,3),b),
                    Bezier(Net(patch,1,0),Net(patch,1,1),Net(patch,1,2),Net(patch,1,3),b),
                    Bezier(Net(patch,2,0),Net(patch,2,1),Net(patch,2,2),Net(patch,2,3),b),
                    Bezier(Net(patch,3,0),Net(patch,3,1),Net(patch,3,2),Net(patch,3,3),b),a);
            }
            if(point.Error>1.0/64)throw budget.Limit("MaxCurveSubdivisionDepth");
            return point;
        }
    }

    // A negative encoded edge index means reverse the canonical sample order.
    private int EdgeFor(Patch patch,int edge)
    {
        var a=points![patch.Points+3*edge];var b=points[patch.Points+(3*edge+1)%12];
        var c=points[patch.Points+(3*edge+2)%12];var d=points[patch.Points+(3*edge+3)%12];
        for(int i=0;i<edges!.Count;i++)
        {
            budget.Work(8);var prior=edges[i];
            if(Same(a,prior.A)&&Same(b,prior.B)&&Same(c,prior.C)&&Same(d,prior.D))return i;
            if(Same(a,prior.D)&&Same(b,prior.C)&&Same(c,prior.B)&&Same(d,prior.A))return ~i;
        }
        edges.Add(new(a,b,c,d));return edges.Count-1;
    }
    private Point EdgePoint(int encoded,long index,long n)
    {
        budget.Work(1);bool reverse=encoded<0;var edge=edges![reverse?~encoded:encoded];
        var point=Bezier(edge.A,edge.B,edge.C,edge.D,(reverse?n-index:index)/(double)n);
        // Equal rounded controls may have different exact source enclosures.
        return point with{Error=Up(point.Error+maximumControlError)};
    }
    private static bool Same(Point a,Point b)=>a.X==b.X&&a.Y==b.Y;
    private Point Bezier(Point a,Point b,Point c,Point d,double t)
    {
        var ab=Blend(a,b,t);var bc=Blend(b,c,t);var cd=Blend(c,d,t);
        return Blend(Blend(ab,bc,t),Blend(bc,cd,t),t);
    }

    private void SplitSurface(ReadOnlySpan<Point> input,Span<Point> first,Span<Point> second,bool alongU)
    {
        for(int fixedAxis=0;fixedAxis<4;fixedAxis++)
        {
            budget.Work(1);
            int a=alongU?fixedAxis:4*fixedAxis;
            int step=alongU?4:1;
            var p0=input[a];var p1=input[a+step];var p2=input[a+2*step];var p3=input[a+3*step];
            var p01=Blend(p0,p1,.5);var p12=Blend(p1,p2,.5);var p23=Blend(p2,p3,.5);
            var p012=Blend(p01,p12,.5);var p123=Blend(p12,p23,.5);var middle=Blend(p012,p123,.5);
            first[a]=p0;first[a+step]=p01;first[a+2*step]=p012;first[a+3*step]=middle;
            second[a]=middle;second[a+step]=p123;second[a+2*step]=p23;second[a+3*step]=p3;
        }
    }
    private bool OutsidePatch(Patch patch)
    {
        double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
        for(int i=0;i<16;i++)Include(points![patch.Points+i],ref left,ref bottom,ref right,ref top);
        return OutsideBox(left,bottom,right,top);
    }
    private bool OutsideNet(ReadOnlySpan<Point> net)
    {
        double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
        foreach(var point in net)Include(point,ref left,ref bottom,ref right,ref top);
        return OutsideBox(left,bottom,right,top);
    }
    private bool Outside(Point a,Point b,Point c)
    {
        double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
        Include(a,ref left,ref bottom,ref right,ref top);Include(b,ref left,ref bottom,ref right,ref top);Include(c,ref left,ref bottom,ref right,ref top);
        return OutsideBox(left,bottom,right,top);
    }
    private void Include(Point point,ref double left,ref double bottom,ref double right,ref double top)
    {
        budget.Work(8);left=Math.Min(left,Down(point.X-point.Error));right=Math.Max(right,Up(point.X+point.Error));
        bottom=Math.Min(bottom,Down(point.Y-point.Error));top=Math.Max(top,Up(point.Y+point.Error));
    }
    private bool OutsideBox(double left,double bottom,double right,double top)
    {
        budget.Work(4);
        // Include the permitted tessellation envelope when pruning; a rounded
        // boundary cell must not disappear merely because its true hull is just
        // outside the viewport.
        return right<-.125||top<-.125||left>viewportWidth+.125||bottom>viewportHeight+.125;
    }

    private readonly record struct Interval(double Low,double High);
    private Interval Exact(double value)=>new(Finite(value),Finite(value));
    private double Up(double value)=>Finite(Math.BitIncrement(Finite(value)));
    private double Down(double value)=>Finite(Math.BitDecrement(Finite(value)));
    private Interval Plus(Interval a,Interval b)
    {budget.Work(2);return new(Down(a.Low+b.Low),Up(a.High+b.High));}
    private Interval Negate(Interval a)=>new(-a.High,-a.Low);
    private Interval Times(Interval a,Interval b)
    {
        budget.Work(8);double x=Finite(a.Low*b.Low),y=Finite(a.Low*b.High),z=Finite(a.High*b.Low),w=Finite(a.High*b.High);
        return new(Down(Math.Min(Math.Min(x,y),Math.Min(z,w))),Up(Math.Max(Math.Max(x,y),Math.Max(z,w))));
    }
    private Interval Around(double value,double error)=>error==0?Exact(value):new(Down(value-error),Up(value+error));
    private Point Enclosed(double x,double y,Interval ix,Interval iy)
    {
        budget.Work(6);double error=Math.Max(Math.Max(Math.Abs(x-ix.Low),Math.Abs(ix.High-x)),Math.Max(Math.Abs(y-iy.Low),Math.Abs(iy.High-y)));
        return new(Finite(x),Finite(y),Up(error));
    }
    private Point Add(Point a,Point b)=>Enclosed(Finite(a.X+b.X),Finite(a.Y+b.Y),Plus(Around(a.X,a.Error),Around(b.X,b.Error)),Plus(Around(a.Y,a.Error),Around(b.Y,b.Error)));
    private Point Subtract(Point a,Point b)=>Add(a,new(-b.X,-b.Y,b.Error));
    private Point Scale(Point a,double value)=>Enclosed(Finite(a.X*value),Finite(a.Y*value),Times(Around(a.X,a.Error),Exact(value)),Times(Around(a.Y,a.Error),Exact(value)));
    private Point Blend(Point a,Point b,double t)
    {
        // Dyadic parameters are exact. Coons degree elevation uses thirds;
        // enclosing t by one ulp also encloses the exact rational thirds.
        var it=t is 0 or 1?Exact(t):new Interval(Down(t),Up(t));var one=Plus(Exact(1),Negate(it));
        return Enclosed(Finite(a.X*(1-t)+b.X*t),Finite(a.Y*(1-t)+b.Y*t),
            Plus(Times(Around(a.X,a.Error),one),Times(Around(b.X,b.Error),it)),
            Plus(Times(Around(a.Y,a.Error),one),Times(Around(b.Y,b.Error),it)));
    }
    private double Length(Point point)=>Up(Up(Math.Abs(point.X)+Math.Abs(point.Y))+2*point.Error);
    private Interval DecodedInterval(uint value,int bits,double left,double right)
    {
        double denominator=bits==32?uint.MaxValue:(1UL<<bits)-1;
        if(left==right||value==0)return Exact(left);if(value==denominator)return Exact(right);
        double t=value/denominator;
        var it=value==0?Exact(0):value==denominator?Exact(1):new Interval(Down(t),Up(t));
        return Plus(Times(Exact(left),Plus(Exact(1),Negate(it))),Times(Exact(right),it));
    }
}
