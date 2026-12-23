using System.Numerics;

namespace PdfLibrary;

internal sealed class AnnotationQuadGeometryPlan(PdfPageBox rectangle,PdfAnnotationQuad[] owned)
{
    internal readonly PdfPageBox Rectangle=rectangle;
    internal readonly IReadOnlyList<PdfAnnotationQuad> Quads=Array.AsReadOnly(owned);
    // A Form need not have a zero-based BBox. The zero-translation frame keeps
    // every admitted coordinate exact, including tiny quads in a broad Rect.
    // Polygon clipping avoids any potentially out-of-range width operand.
    internal double OriginX=>0;
    internal double OriginY=>0;
    internal PdfPageBox LocalRectangle=>Rectangle;
    internal IReadOnlyList<PdfAnnotationQuad> LocalQuads=>Quads;
    internal double LocalLeft=>LocalRectangle.Left;
    internal double LocalBottom=>LocalRectangle.Bottom;
    internal double LocalRight=>LocalRectangle.Right;
    internal double LocalTop=>LocalRectangle.Top;
}

internal static class AnnotationMarkupQuadGeometry
{
    internal const long OrientationScratchStorage=32768;

    internal static AnnotationQuadGeometryPlan CaptureAuthoring(PdfPageBox rectangle,IReadOnlyList<PdfAnnotationQuad> quads,
        Action<long> reserve,Action<long> release,Action<long> work,Action<long> points)
    {
        ArgumentNullException.ThrowIfNull(rectangle,"annotation");ArgumentNullException.ThrowIfNull(quads,"annotation");
        if(!Coordinate(rectangle.Left)||!Coordinate(rectangle.Bottom)||!Coordinate(rectangle.Right)||!Coordinate(rectangle.Top)
            ||rectangle.Left>=rectangle.Right||rectangle.Bottom>=rectangle.Top)throw Bad();
        int count=quads.Count;if(count<=0||count>Array.MaxLength/8)throw Bad();points(checked(4L*count));
        reserve(checked(256L+8L*count));work(count);var owned=new PdfAnnotationQuad[count];
        reserve(OrientationScratchStorage);
        try
        {
            for(int i=0;i<count;i++)
            {
                work(1);var quad=quads[i]??throw Bad();var a=Point(quad.P1);var b=Point(quad.P2);var c=Point(quad.P3);var d=Point(quad.P4);
                if(Orientation(a,b,c,work)<=0||Orientation(b,c,d,work)<=0||Orientation(c,d,a,work)<=0||Orientation(d,a,b,work)<=0)throw Bad();
                reserve(64);owned[i]=new(a,b,c,d);
            }
        }
        finally{release(OrientationScratchStorage);}
        reserve(128);return new(new(rectangle.Left,rectangle.Bottom,rectangle.Right,rectangle.Top),owned);
        PdfAnnotationPoint Point(PdfAnnotationPoint? point)
        {
            work(1);if(point is null||!Coordinate(point.X)||!Coordinate(point.Y)||point.X<rectangle.Left||point.X>rectangle.Right||point.Y<rectangle.Bottom||point.Y>rectangle.Top)throw Bad();
            reserve(64);return new(point.X,point.Y);
        }
    }

    // The owner resolves numeric COS types first. Producer ordering is retained
    // exactly: this does not confer canonical paint geometry on a native quad.
    internal static PdfAnnotationQuad[] CaptureNative(double[] raw,Action<long> reserve,Action<long> release,
        Action<long> work,Action<long> points,Func<Exception> malformed,Func<Exception> unsupported,Action<long>? scratchReserve=null)
    {
        if((raw.Length&7)!=0)throw malformed();if(raw.Length==0)throw unsupported();int count=raw.Length/8;
        points(checked(4L*count));reserve(checked(96L+8L*count));work(count);var result=new PdfAnnotationQuad[count];
        (scratchReserve??reserve)(OrientationScratchStorage);
        try
        {
            for(int i=0;i<count;i++)
            {
                int start=i*8;var a=Point(start);var b=Point(start+2);var c=Point(start+4);var d=Point(start+6);
                if(Same(a,b)||Same(a,c)||Same(a,d)||Same(b,c)||Same(b,d)||Same(c,d)
                    ||Orientation(a,b,c,work)==0&&Orientation(a,b,d,work)==0)throw unsupported();
                reserve(64);result[i]=new(a,b,c,d);
            }
        }
        finally{release(OrientationScratchStorage);}
        return result;
        PdfAnnotationPoint Point(int at)
        {
            work(1);double x=raw[at],y=raw[at+1];if(!double.IsFinite(x)||!double.IsFinite(y))throw malformed();
            if(!Coordinate(x)||!Coordinate(y))throw unsupported();reserve(64);return new(x,y);
        }
        bool Same(PdfAnnotationPoint left,PdfAnnotationPoint right){work(1);return left.X==right.X&&left.Y==right.Y;}
    }
    private static bool Coordinate(double value)=>double.IsFinite(value)&&value is >=-1_000_000 and <=1_000_000;
    private static ArgumentException Bad()=>new("A finite nonempty convex counterclockwise quad inside the annotation rectangle is required.","annotation");

    private static int Orientation(PdfAnnotationPoint a,PdfAnnotationPoint b,PdfAnnotationPoint c,Action<long> work)
    {
        work(32);double left=(a.X-c.X)*(b.Y-c.Y),right=(a.Y-c.Y)*(b.X-c.X),determinant=left-right,sum=Math.Abs(left)+Math.Abs(right);
        // The error bound applies only above the subnormal arithmetic region.
        // Ambiguous cases use bounded exact dyadic integers, not an epsilon that
        // could turn a concave or degenerate quad into an admitted polygon.
        if(sum>=Math.ScaleB(1,-969)&&Math.Abs(determinant)>3.3306690738754716e-16*sum)return Math.Sign(determinant);
        var ax=Exact(a.X);var ay=Exact(a.Y);var bx=Exact(b.X);var by=Exact(b.Y);var cx=Exact(c.X);var cy=Exact(c.Y);
        work(1024);var x=ax-cx;work(1024);var y=by-cy;work(1024);var u=ay-cy;work(1024);var v=bx-cx;
        work(1024);var p=x*y;work(1024);var q=u*v;work(1024);return (p-q).Sign;
        BigInteger Exact(double value)
        {
            work(128);ulong bits=BitConverter.DoubleToUInt64Bits(value),fraction=bits&0x000f_ffff_ffff_ffffUL;int exponent=(int)((bits>>52)&2047);
            BigInteger number=exponent==0?new BigInteger(fraction):new BigInteger(fraction|(1UL<<52))<<(exponent-1);
            return (bits>>63)==0?number:-number;
        }
    }
}
