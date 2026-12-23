using System.Numerics;

namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    private readonly record struct TileBasis(double A,double B,double C,double D,double? IntegerDeterminant=null);
    private readonly record struct TileRange(long MinX,long MaxX,long MinY,long MaxY)
    {
        internal bool Empty=>MinX>MaxX||MinY>MaxY;
        internal long Count(IPdfRenderBudget budget)
        {
            if(Empty)return 0;
            long x=MaxX-MinX+1,y=MaxY-MinY+1;
            if(x>long.MaxValue/y)throw budget.Limit("MaxPatternInvocations");
            return x*y;
        }
    }
    private TileRange TilingRange(PdfRenderTilingProgram program,PdfRenderMatrix geometry,TileBasis basis,
        double anchorX,double anchorY,double left,double bottom,double right,double top,double expand)
    {
        budget.Work(64);
        var det=basis.IntegerDeterminant is { } known?TBounds(known):TSub(TMul(TExact(basis.A),TExact(basis.D)),TMul(TExact(basis.B),TExact(basis.C)));
        if(det.Low<=0&&det.High>=0)det=ExactTileDeterminant(basis,program.Source);
        TileInterval a=TDiv(TExact(basis.D),det),b=TDiv(TExact(-basis.B),det),c=TDiv(TExact(-basis.C),det),d=TDiv(TExact(basis.A),det);
        double minX=double.PositiveInfinity,maxX=double.NegativeInfinity,minY=minX,maxY=maxX;
        double cellMinX=minX,cellMaxX=maxX,cellMinY=minX,cellMaxY=maxX;
        for(int corner=0;corner<4;corner++)
        {
            budget.Work(32);
            var x=TSub((corner&1)==0?TSub(TExact(left),TExact(expand)):TAdd(TExact(right),TExact(expand)),TExact(anchorX));
            var y=TSub((corner&2)==0?TSub(TExact(bottom),TExact(expand)):TAdd(TExact(top),TExact(expand)),TExact(anchorY));
            var u=TAdd(TMul(a,x),TMul(c,y));var v=TAdd(TMul(b,x),TMul(d,y));
            minX=Math.Min(minX,u.Low);maxX=Math.Max(maxX,u.High);minY=Math.Min(minY,v.Low);maxY=Math.Max(maxY,v.High);
            var box=program.Box;double px=(corner&1)==0?box.Left:box.Right,py=(corner&2)==0?box.Bottom:box.Top;
            x=TAdd(TMul(TExact(geometry.A),TExact(px)),TMul(TExact(geometry.C),TExact(py)));
            y=TAdd(TMul(TExact(geometry.B),TExact(px)),TMul(TExact(geometry.D),TExact(py)));
            u=TAdd(TMul(a,x),TMul(c,y));v=TAdd(TMul(b,x),TMul(d,y));
            cellMinX=Math.Min(cellMinX,u.Low);cellMaxX=Math.Max(cellMaxX,u.High);cellMinY=Math.Min(cellMinY,v.Low);cellMaxY=Math.Max(cellMaxY,v.High);
        }
        // Directed interval arithmetic includes source-map/inverse rounding;
        // one further index includes touching cell/BBox boundary ownership.
        return new(Index(Math.Ceiling(TSub(TExact(minX),TExact(cellMaxX)).Low)-1,program.Source),Index(Math.Floor(TSub(TExact(maxX),TExact(cellMinX)).High)+1,program.Source),
            Index(Math.Ceiling(TSub(TExact(minY),TExact(cellMaxY)).Low)-1,program.Source),Index(Math.Floor(TSub(TExact(maxY),TExact(cellMinY)).High)+1,program.Source));
    }
    private long Index(double value,PdfRenderSource source)
    {
        if(!double.IsFinite(value)||Math.Abs(value)>9007199254740991d)throw budget.Unsupported("I48-tiling-integer-profile",source);
        return (long)value;
    }
    private double GridRound(double value,PdfRenderSource source)
    {Index(value,source);return Math.Round(value,MidpointRounding.ToEven);}
    private TileBasis IntegerLattice(TileBasis original,PdfRenderSource source)
    {
        Index(original.A,source);Index(original.B,source);Index(original.C,source);Index(original.D,source);
        const long scratch=4096;budget.Reserve(scratch);
        try
        {
            bool found=false;TileBasis best=default;double score=double.PositiveInfinity;
            for(int candidate=0;candidate<16;candidate++)
            {
                budget.Work(512);
                var value=new TileBasis((candidate&1)==0?Math.Floor(original.A):Math.Ceiling(original.A),
                    (candidate&2)==0?Math.Floor(original.B):Math.Ceiling(original.B),
                    (candidate&4)==0?Math.Floor(original.C):Math.Ceiling(original.C),
                    (candidate&8)==0?Math.Floor(original.D):Math.Ceiling(original.D));
                BigInteger det=new BigInteger(value.A)*new BigInteger(value.D)-new BigInteger(value.B)*new BigInteger(value.C);
                if(det.IsZero)continue;
                double da=value.A-original.A,db=value.B-original.B,dc=value.C-original.C,dd=value.D-original.D;
                double distance=Finite(da*da+db*db+dc*dc+dd*dd);
                if(!found||distance<score||distance==score&&Lexical(value,best))
                {best=value with{IntegerDeterminant=(double)det};score=distance;found=true;}
            }
            if(!found)throw budget.Unsupported("I48-tiling-integer-profile",source);
            return best;
        }
        finally {budget.Release(scratch);}
    }
    private static bool Lexical(TileBasis a,TileBasis b)=>a.A!=b.A?a.A<b.A:a.B!=b.B?a.B<b.B:a.C!=b.C?a.C<b.C:a.D<b.D;

    private readonly record struct TileInterval(double Low,double High);
    private TileInterval TExact(double value)=>new(Finite(value),Finite(value));
    private TileInterval TBounds(double value)=>new(Finite(Math.BitDecrement(value)),Finite(Math.BitIncrement(value)));
    private TileInterval TAdd(TileInterval a,TileInterval b)
    {budget.Work(2);return new(Finite(Math.BitDecrement(Finite(a.Low+b.Low))),Finite(Math.BitIncrement(Finite(a.High+b.High))));}
    private TileInterval TSub(TileInterval a,TileInterval b)=>TAdd(a,new(-b.High,-b.Low));
    private TileInterval TMul(TileInterval a,TileInterval b)
    {
        budget.Work(8);double x=Finite(a.Low*b.Low),y=Finite(a.Low*b.High),z=Finite(a.High*b.Low),w=Finite(a.High*b.High);
        return new(Finite(Math.BitDecrement(Math.Min(Math.Min(x,y),Math.Min(z,w)))),Finite(Math.BitIncrement(Math.Max(Math.Max(x,y),Math.Max(z,w)))));
    }
    private TileInterval TDiv(TileInterval a,TileInterval b)
    {
        if(b.Low<=0&&b.High>=0)throw budget.Unsupported("I48-tiling-integer-profile",source);
        budget.Work(4);return TMul(a,new(Finite(Math.BitDecrement(Finite(1/b.High))),Finite(Math.BitIncrement(Finite(1/b.Low)))));
    }
    private readonly record struct TileDyadic(long Mantissa,int Exponent);
    private static TileDyadic TileParts(double value)
    {
        long bits=BitConverter.DoubleToInt64Bits(value);int exponent=(int)((bits>>52)&2047);long mantissa=bits&0xFFFFFFFFFFFFFL;
        if(exponent!=0)mantissa|=1L<<52;if(bits<0)mantissa=-mantissa;
        return new(mantissa,exponent==0?-1074:exponent-1075);
    }
    private TileInterval ExactTileDeterminant(TileBasis basis,PdfRenderSource origin)
    {
        const long scratch=32768;budget.Reserve(scratch);
        try
        {
            for(int i=0;i<16;i++)budget.Work(1024);
            var a=TileParts(basis.A);var b=TileParts(basis.B);var c=TileParts(basis.C);var d=TileParts(basis.D);
            int exponent=Math.Min(Math.Min(a.Exponent,b.Exponent),Math.Min(c.Exponent,d.Exponent));
            BigInteger ax=new BigInteger(a.Mantissa)<<(a.Exponent-exponent),bx=new BigInteger(b.Mantissa)<<(b.Exponent-exponent);
            BigInteger cx=new BigInteger(c.Mantissa)<<(c.Exponent-exponent),dx=new BigInteger(d.Mantissa)<<(d.Exponent-exponent);
            BigInteger determinant=ax*dx-bx*cx;
            if(determinant.IsZero)throw budget.Unsupported("I48-tiling-singular-transform",origin);
            int sign=determinant.Sign;var magnitude=BigInteger.Abs(determinant);int shift=(int)Math.Max(0,magnitude.GetBitLength()-53);
            double approximate=Math.ScaleB((double)(magnitude>>shift),2*exponent+shift);
            if(!double.IsFinite(approximate)||approximate==0)throw budget.Unsupported("I48-tiling-integer-profile",origin);
            // Truncating to53bits loses less than one ulp; two outward steps
            // also cover the final normal/subnormal ScaleB rounding.
            double low=Math.BitDecrement(Math.BitDecrement(approximate)),high=Math.BitIncrement(Math.BitIncrement(approximate));
            return sign<0?new(-high,-low):new(low,high);
        }
        finally {budget.Release(scratch);}
    }
}
