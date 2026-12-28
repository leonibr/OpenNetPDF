using System.Numerics;

namespace OpenNetPdf;

internal sealed partial class PdfRenderMeshGeometry
{
    private double ExactOrient(Point a,Point b,Point p)
    {
        // Six finite binary64 coordinates share a dyadic denominator. Their
        // integers need at most 2098 bits and the determinant at most 4198.
        // Reserve every live BigInteger intermediate and rounding scratch before
        // allocation; the fixed allowance includes multiplication overlap.
        const long scratch=65536;budget.Reserve(scratch);
        try
        {
            budget.Work(512);
            var ax=Parts(a.X);var ay=Parts(a.Y);var bx=Parts(b.X);var by=Parts(b.Y);var px=Parts(p.X);var py=Parts(p.Y);
            int exponent=Math.Min(Math.Min(Math.Min(ax.Exponent,ay.Exponent),Math.Min(bx.Exponent,by.Exponent)),Math.Min(px.Exponent,py.Exponent));
            BigInteger x1=Scaled(bx,exponent)-Scaled(ax,exponent),y1=Scaled(by,exponent)-Scaled(ay,exponent);
            BigInteger x2=Scaled(px,exponent)-Scaled(ax,exponent),y2=Scaled(py,exponent)-Scaled(ay,exponent);
            ChargeBits(x1.GetBitLength()+y1.GetBitLength()+x2.GetBitLength()+y2.GetBitLength());
            BigInteger determinant=x1*y2-y1*x2;
            if(determinant.IsZero)return 0;
            int sign=determinant.Sign;BigInteger magnitude=BigInteger.Abs(determinant);
            int shift=(int)Math.Max(0,magnitude.GetBitLength()-53);
            BigInteger top=magnitude>>shift;
            if(shift!=0)
            {
                ChargeBits(2L*shift);
                BigInteger remainder=magnitude-(top<<shift),half=BigInteger.One<<(shift-1);
                if(remainder>half||remainder==half&&!top.IsEven)top++;
            }
            budget.Work(8);double value=Math.ScaleB((double)top,2*exponent+shift);
            if(!double.IsFinite(value)||value==0)throw budget.Limit("MaxCurveSubdivisionDepth");
            return sign<0?-value:value;
        }
        finally {budget.Release(scratch);}
    }
    private readonly record struct Dyadic(long Mantissa,int Exponent);
    private static Dyadic Parts(double value)
    {
        long bits=BitConverter.DoubleToInt64Bits(value);int exponent=(int)((bits>>52)&2047);
        long mantissa=bits&0xFFFFFFFFFFFFFL;
        if(exponent!=0)mantissa|=1L<<52;
        if(bits<0)mantissa=-mantissa;
        return new(mantissa,exponent==0?-1074:exponent-1075);
    }
    private BigInteger Scaled(Dyadic value,int exponent)
    {budget.Work(8);return new BigInteger(value.Mantissa)<<(value.Exponent-exponent);}
    private void ChargeBits(long count)
    {while(count>0){long step=Math.Min(1024,count);budget.Work(step);count-=step;}}
}
