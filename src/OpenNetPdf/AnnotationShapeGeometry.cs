using System.Numerics;

namespace OpenNetPdf;

internal sealed class AnnotationShapeGeometryPlan(PdfPageBox rectangle,bool ellipse,PdfAnnotationBorder border,PdfAnnotationPoint[] owned)
{
    internal readonly PdfPageBox Rectangle=rectangle;
    internal readonly bool Ellipse=ellipse;
    internal readonly PdfAnnotationBorder Border=border;
    internal readonly IReadOnlyList<PdfAnnotationPoint> Points=Array.AsReadOnly(owned);
}

internal static class AnnotationShapeGeometry
{
    internal const long BoundsScratchStorage=8192;

    internal static AnnotationShapeGeometryPlan CaptureAuthoring(PdfPageBox rectangle,PdfAnnotationBorder border,bool ellipse,
        Action<long> reserve,Action<long> release,Action<long> work,Action<long> points)
    {
        if(rectangle is null||border is null)throw Bad();
        if(!Coordinate(rectangle.Left)||!Coordinate(rectangle.Bottom)||!Coordinate(rectangle.Right)||!Coordinate(rectangle.Top)
            ||rectangle.Left>=rectangle.Right||rectangle.Bottom>=rectangle.Top)throw Bad();
        if(border.Style is not(PdfAnnotationBorderStyle.Solid or PdfAnnotationBorderStyle.Dashed))
            throw new ArgumentException("Shape authoring requires a solid or dashed border.","annotation");
        if(border.Style!=PdfAnnotationBorderStyle.Dashed&&border.DashPattern is not null)
            throw new ArgumentException("Only a dashed shape border accepts dash data.","annotation");
        reserve(768);var rect=new PdfPageBox(rectangle.Left,rectangle.Bottom,rectangle.Right,rectangle.Top);
        decimal[]? dash=null;
        if(border.DashPattern is { } source)
        {
            int count=source.Count;if(count<=0||count>Array.MaxLength)throw Bad();points(count);
            reserve(checked(64L+16L*count));dash=new decimal[count];bool positive=false;
            for(int i=0;i<count;i++){work(1);decimal n=source[i];if(n<0||n>1000)throw Bad();positive|=n>0;dash[i]=n;}
            if(!positive)throw Bad();
        }
        else if(border.Style==PdfAnnotationBorderStyle.Dashed)
        {points(1);reserve(80);work(1);dash=[3];}
        var ownedBorder=new PdfAnnotationBorder(border.Width,border.Style,dash);
        double width=(double)border.Width,half=width/2;int size=ellipse?13:4;
        points(size);reserve(checked(96L+72L*size));reserve(BoundsScratchStorage);
        try
        {
            // The generated center path is inset by half the actual emitted
            // binary64 width. Directed rounding chooses the nearest safe inward
            // representation when an exact half-width sum is between doubles.
            double left=Inset(rect.Left,true),right=Inset(rect.Right,false),bottom=Inset(rect.Bottom,true),top=Inset(rect.Top,false);
            if(left>=right||bottom>=top)throw Bad();
            PdfAnnotationPoint[] path;
            if(!ellipse)path=[P(left,bottom),P(right,bottom),P(right,top),P(left,top)];
            else
            {
                double cx=left+(right-left)/2,cy=bottom+(top-bottom)/2,rx=(right-left)/2,ry=(top-bottom)/2;
                if(cx<=left||cx>=right||cy<=bottom||cy>=top)throw Bad();
                const double k=.5522847498307936;double x=rx*k,y=ry*k;
                path=[P(right,cy),P(right,cy+y),P(cx+x,top),P(cx,top),P(cx-x,top),P(left,cy+y),P(left,cy),
                    P(left,cy-y),P(cx-x,bottom),P(cx,bottom),P(cx+x,bottom),P(right,cy-y),P(right,cy)];
            }
            return new(rect,ellipse,ownedBorder,path);

            PdfAnnotationPoint P(double x,double y)
            {
                work(8);if(!Coordinate(x)||!Coordinate(y)||x<left||x>right||y<bottom||y>top)throw Bad();
                return new(x,y);
            }
        }
        finally{release(BoundsScratchStorage);}

        double Inset(double edge,bool lower)
        {
            work(8);double value=lower?edge+half:edge-half;
            var bound=Exact(edge,work)<<1;var w=Exact(width,work);var actual=Exact(value,work)<<1;
            work(128);var ideal=lower?bound+w:bound-w;
            if(lower?actual<ideal:actual>ideal)value=lower?Math.BitIncrement(value):Math.BitDecrement(value);
            if(!Coordinate(value))throw Bad();return value;
        }
    }

    // Standard Table177 RD facts. Validation uses exact sums of the stored
    // finite binary64 values; no rounded subtraction can erase a narrow inset.
    internal static void ValidateNativeDifferences(PdfPageBox rectangle,double[] values,Action<long> reserve,
        Action<long> release,Action<long> work,Func<Exception> malformed,Func<Exception> unsupported)
    {
        if(values.Length!=4)throw malformed();
        foreach(double n in values){work(1);if(!double.IsFinite(n)||n<0)throw malformed();}
        reserve(BoundsScratchStorage);
        try
        {
            var left=Exact(values[0],work);var top=Exact(values[1],work);var right=Exact(values[2],work);var bottom=Exact(values[3],work);
            var x1=Exact(rectangle.Left,work);var x2=Exact(rectangle.Right,work);var y1=Exact(rectangle.Bottom,work);var y2=Exact(rectangle.Top,work);
            work(1024);if(left+right>=x2-x1||top+bottom>=y2-y1)throw unsupported();
        }
        finally{release(BoundsScratchStorage);}
    }

    private static BigInteger Exact(double n,Action<long> work)
    {
        work(128);ulong bits=BitConverter.DoubleToUInt64Bits(n),fraction=bits&0x000f_ffff_ffff_ffffUL;int exponent=(int)((bits>>52)&2047);
        BigInteger result=exponent==0?new BigInteger(fraction):new BigInteger(fraction|(1UL<<52))<<(exponent-1);
        return (bits>>63)==0?result:-result;
    }
    private static bool Coordinate(double n)=>double.IsFinite(n)&&n is >=-1_000_000 and <=1_000_000;
    private static ArgumentException Bad()=>new("A positive finite rectangle must contain the complete inset shape and stroke.","annotation");
}
