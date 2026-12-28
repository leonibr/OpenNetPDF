using System.Numerics;

namespace OpenNetPdf;

internal sealed class AnnotationLinePath(PdfAnnotationPoint[] owned,bool closed,bool cubic,bool fillable)
{
    internal readonly IReadOnlyList<PdfAnnotationPoint> Points=Array.AsReadOnly(owned);
    internal readonly bool Closed=closed,Cubic=cubic,Fillable=fillable;
}

internal sealed class AnnotationLineGeometryPlan(PdfPageBox rectangle,PdfAnnotationPoint start,PdfAnnotationPoint end,
    PdfAnnotationBorder border,PdfLineEndingStyle startEnding,PdfLineEndingStyle endEnding,AnnotationLinePath[] owned)
{
    internal readonly PdfPageBox Rectangle=rectangle;
    internal readonly PdfAnnotationPoint Start=start,End=end;
    internal readonly PdfAnnotationBorder Border=border;
    internal readonly PdfLineEndingStyle StartEnding=startEnding,EndEnding=endEnding;
    internal readonly IReadOnlyList<AnnotationLinePath> Paths=Array.AsReadOnly(owned);
}

internal static class AnnotationLineGeometry
{
    internal const long BoundsScratchStorage=65_536;

    internal static AnnotationLineGeometryPlan CaptureAuthoring(PdfPageBox rectangle,PdfAnnotationPoint start,
        PdfAnnotationPoint end,PdfAnnotationBorder border,PdfLineEndingStyle startEnding,PdfLineEndingStyle endEnding,
        Action<long> reserve,Action<long> release,Action<long> work,Action<long> points)
    {
        if(start is null||end is null||start.X==end.X&&start.Y==end.Y)throw Bad();
        reserve(80);return CapturePathAuthoring(rectangle,[start,end],false,border,startEnding,endEnding,reserve,release,work,points);
    }

    // Line, Polygon and PolyLine share the actual ending vectors and certified
    // butt-stroke fit. The caller selects closure; vertex order is never changed.
    internal static AnnotationLineGeometryPlan CapturePathAuthoring(PdfPageBox rectangle,IReadOnlyList<PdfAnnotationPoint> vertices,
        bool closed,PdfAnnotationBorder border,PdfLineEndingStyle startEnding,PdfLineEndingStyle endEnding,
        Action<long> reserve,Action<long> release,Action<long> work,Action<long> points)
    {
        if(rectangle is null||vertices is null||border is null)throw Bad();
        if(!Coordinate(rectangle.Left)||!Coordinate(rectangle.Bottom)||!Coordinate(rectangle.Right)||!Coordinate(rectangle.Top)
            ||rectangle.Left>=rectangle.Right||rectangle.Bottom>=rectangle.Top)throw Bad();
        if(!Enum.IsDefined(startEnding)||!Enum.IsDefined(endEnding))throw Bad();
        if(border.Style is not(PdfAnnotationBorderStyle.Solid or PdfAnnotationBorderStyle.Dashed))
            throw new ArgumentException("Line authoring requires a solid or dashed border.","annotation");
        reserve(768);var rect=new PdfPageBox(rectangle.Left,rectangle.Bottom,rectangle.Right,rectangle.Top);
        int vertexCount=vertices.Count;if(vertexCount<(closed?3:2)||vertexCount>Array.MaxLength)throw Bad();
        points(vertexCount);reserve(checked(64L+8L*vertexCount));var main=new PdfAnnotationPoint[vertexCount];
        for(int i=0;i<main.Length;i++){work(1);if(vertices[i] is not { } point)throw Bad();main[i]=Copy(point);}
        PdfAnnotationPoint a=main[0],b=main[^1];
        var dash=border.DashPattern;decimal[]? ownedDash=null;
        if(border.Style!=PdfAnnotationBorderStyle.Dashed&&dash is not null)throw Bad();
        if(border.Style==PdfAnnotationBorderStyle.Dashed&&dash is null)
        {points(1);reserve(80);ownedDash=[3];}
        if(dash is not null)
        {
            int count=dash.Count;if(count<=0||count>Array.MaxLength)throw Bad();points(count);
            reserve(checked(64L+16L*count));ownedDash=new decimal[count];bool positive=false;
            for(int i=0;i<count;i++){work(1);decimal n=dash[i];if(n<0||n>1000)throw Bad();ownedDash[i]=n;positive|=n>0;}
            if(!positive)throw Bad();
        }
        var ownedBorder=new PdfAnnotationBorder(border.Width,border.Style,ownedDash);
        double width=(double)border.Width,length=Math.Max(3,3*width),radius=length/2;

        int pathCount=1+(startEnding==PdfLineEndingStyle.None?0:1)+(endEnding==PdfLineEndingStyle.None?0:1);
        long generatedPoints=checked((long)vertexCount+EndingPoints(startEnding)+EndingPoints(endEnding));
        points(generatedPoints);reserve(checked(64L+8L*pathCount+64L*pathCount+8L*generatedPoints));
        var paths=new AnnotationLinePath[pathCount];int at=0;
        reserve(BoundsScratchStorage);
        try
        {
            paths[at++]=Path(main,closed,false,closed);
            if(startEnding!=PdfLineEndingStyle.None){var t=Tangent(true);paths[at++]=Ending(a,t.X,t.Y,startEnding);}
            if(endEnding!=PdfLineEndingStyle.None){var t=Tangent(false);paths[at++]=Ending(b,t.X,t.Y,endEnding);}
        }
        finally{release(BoundsScratchStorage);}
        return new(rect,a,b,ownedBorder,startEnding,endEnding,paths);

        (double X,double Y) Tangent(bool first)
        {
            var endpoint=first?a:b;int index=first?1:main.Length-2;
            while(index>=0&&index<main.Length)
            {
                work(1);var next=main[index];double dx=next.X-endpoint.X,dy=next.Y-endpoint.Y;
                if(dx!=0||dy!=0){double scale=Math.Max(Math.Abs(dx),Math.Abs(dy)),nx=dx/scale,ny=dy/scale,norm=Math.Sqrt(nx*nx+ny*ny);return(nx/norm,ny/norm);}
                index+=first?1:-1;
            }
            throw Bad();
        }
        PdfAnnotationPoint Copy(PdfAnnotationPoint point)
        {work(1);if(!Coordinate(point.X)||!Coordinate(point.Y))throw Bad();reserve(64);return new(point.X,point.Y);}
        int EndingPoints(PdfLineEndingStyle style)=>style switch
        {PdfLineEndingStyle.None=>0,PdfLineEndingStyle.Circle=>13,PdfLineEndingStyle.Square or PdfLineEndingStyle.Diamond=>4,
            PdfLineEndingStyle.Butt or PdfLineEndingStyle.Slash=>2,_=>3};
        AnnotationLinePath Ending(PdfAnnotationPoint center,double tx,double ty,PdfLineEndingStyle style)
        {
            work(32);double px=-ty,py=tx;
            if(style is PdfLineEndingStyle.ReverseOpenArrow or PdfLineEndingStyle.ReverseClosedArrow){tx=-tx;ty=-ty;}
            PdfAnnotationPoint P(double tangent,double normal)
            {work(8);double x=center.X+tangent*tx+normal*px,y=center.Y+tangent*ty+normal*py;if(!Coordinate(x)||!Coordinate(y))throw Bad();reserve(64);return new(x,y);}
            switch(style)
            {
                case PdfLineEndingStyle.Square:return Path([P(-radius,-radius),P(radius,-radius),P(radius,radius),P(-radius,radius)],true,false,true);
                case PdfLineEndingStyle.Diamond:return Path([P(-radius,0),P(0,-radius),P(radius,0),P(0,radius)],true,false,true);
                case PdfLineEndingStyle.Circle:
                    // Four cubic arcs with their actual control hull; no font or host drawing resource.
                    const double k=.5522847498307936;double r=radius,t=r*k;
                    return Path([C(r,0),C(r,t),C(t,r),C(0,r),C(-t,r),C(-r,t),C(-r,0),C(-r,-t),C(-t,-r),C(0,-r),C(t,-r),C(r,-t),C(r,0)],true,true,true);
                case PdfLineEndingStyle.OpenArrow:case PdfLineEndingStyle.ReverseOpenArrow:
                    return Path([P(length,-radius),P(0,0),P(length,radius)],false,false,false);
                case PdfLineEndingStyle.ClosedArrow:case PdfLineEndingStyle.ReverseClosedArrow:
                    return Path([P(0,0),P(length,-radius),P(length,radius)],true,false,true);
                case PdfLineEndingStyle.Butt:return Path([P(0,-radius),P(0,radius)],false,false,false);
                case PdfLineEndingStyle.Slash:
                    double c=Math.Sqrt(3)/2;return Path([P(-radius/2,-radius*c),P(radius/2,radius*c)],false,false,false);
                default:throw Bad();
            }
            PdfAnnotationPoint C(double x,double y)
            {work(4);x+=center.X;y+=center.Y;if(!Coordinate(x)||!Coordinate(y))throw Bad();reserve(64);return new(x,y);}
        }
        AnnotationLinePath Path(PdfAnnotationPoint[] owned,bool closed,bool cubic,bool fillable)
        {
            reserve(160);work(owned.Length);
            foreach(var p in owned)if(p.X<rect.Left||p.X>rect.Right||p.Y<rect.Bottom||p.Y>rect.Top)throw Bad();
            if(cubic)
            {
                // Axis extrema occur at the four cardinal endpoints. The full
                // Bezier hull plus the half-width disk lies inside this box.
                foreach(var p in owned){work(1);FitsAxis(p.X,rect.Left,rect.Right);FitsAxis(p.Y,rect.Bottom,rect.Top);}
            }
            else
            {
                for(int i=1;i<owned.Length;i++)FitsSegment(owned[i-1],owned[i]);
                if(closed)FitsSegment(owned[^1],owned[0]);
            }
            return new(owned,closed,cubic,fillable);
        }
        void FitsAxis(double value,double lower,double upper)
        {
            var n=Exact(value);var fullWidth=Exact(width);
            work(1024);if(((n-Exact(lower))<<1)<fullWidth||((Exact(upper)-n)<<1)<fullWidth)throw Bad();
        }
        void FitsSegment(PdfAnnotationPoint p,PdfAnnotationPoint q)
        {
            var x1=Exact(p.X);var y1=Exact(p.Y);var x2=Exact(q.X);var y2=Exact(q.Y);
            work(1024);var x=x2-x1;work(1024);var y=y2-y1;
            work(1024);var x2v=x*x;work(1024);var y2v=y*y;work(1024);var len=x2v+y2v;
            if(len.IsZero)return;
            var w=Exact(width);work(1024);var w2=w*w;work(1024);var requiredX=w2*y2v;work(1024);var requiredY=w2*x2v;
            Margin(x1-Exact(rect.Left),requiredX);Margin(x2-Exact(rect.Left),requiredX);
            Margin(Exact(rect.Right)-x1,requiredX);Margin(Exact(rect.Right)-x2,requiredX);
            Margin(y1-Exact(rect.Bottom),requiredY);Margin(y2-Exact(rect.Bottom),requiredY);
            Margin(Exact(rect.Top)-y1,requiredY);Margin(Exact(rect.Top)-y2,requiredY);
            void Margin(BigInteger gap,BigInteger required)
            {if(gap.Sign<0)throw Bad();work(1024);var squared=gap*gap;work(1024);var available=squared*len;work(1024);if((available<<2)<required)throw Bad();}
        }
        BigInteger Exact(double value)
        {
            work(128);ulong bits=BitConverter.DoubleToUInt64Bits(value),fraction=bits&0x000f_ffff_ffff_ffffUL;int exponent=(int)((bits>>52)&2047);
            BigInteger n=exponent==0?new BigInteger(fraction):new BigInteger(fraction|(1UL<<52))<<(exponent-1);
            return (bits>>63)==0?n:-n;
        }
    }

    internal static (PdfAnnotationPoint Start,PdfAnnotationPoint End) CaptureNative(double[] raw,
        Action<long> reserve,Action<long> work,Action<long> points,Func<Exception> malformed,Func<Exception> unsupported)
    {
        if(raw.Length!=4)throw malformed();points(2);reserve(128);
        for(int i=0;i<4;i++){work(1);if(!double.IsFinite(raw[i]))throw malformed();if(!Coordinate(raw[i]))throw unsupported();}
        if(raw[0]==raw[2]&&raw[1]==raw[3])throw unsupported();return(new(raw[0],raw[1]),new(raw[2],raw[3]));
    }
    private static bool Coordinate(double n)=>double.IsFinite(n)&&n is >=-1_000_000 and <=1_000_000;
    private static ArgumentException Bad()=>new("The distinct line endpoints and complete ending/stroke geometry must fit the finite annotation rectangle.","annotation");
}
