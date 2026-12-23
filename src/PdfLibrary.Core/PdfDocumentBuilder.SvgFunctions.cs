using System.Globalization;
using System.Text;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // A closed generator, not a calculator-source API. The only varying tokens
    // are validated numeric stop facts. The branch tree has logarithmic depth.
    private byte[] SvgGradientProgram(SvgNativeGradientSource gradient,bool alpha,Action<long> work,Action<long> reserve)
    {
        var stops=gradient.Stops;
        if(stops.Length<2)throw new ArgumentException("A native gradient requires two stops.");
        RequireCapacity(options.MaxGradientStops,stops.Length,"MaxGradientStops","ImportSvg");
        work(stops.Length*8L);reserve(256L+4L*stops.Length);
        var segments=new int[stops.Length-1];int count=0;decimal previous=-1;
        for(int i=0;i<stops.Length;i++)
        {
            work(8);var s=stops.Span[i];
            if(s.Offset<previous||s.Offset<0||s.Offset>1||s.R<0||s.R>1||s.G<0||s.G>1||s.B<0||s.B>1||s.Alpha<0||s.Alpha>1)throw new ArgumentOutOfRangeException(nameof(gradient));
            previous=s.Offset;if(i>0&&s.Offset>stops.Span[i-1].Offset)segments[count++]=i-1;
        }
        
        reserve(256);var text=new StringBuilder();
        Emit("{ ");
        if(gradient.RequiresAnalyticRadial)
        {
            var c=gradient.Coordinates.Span;if(!gradient.Radial||c.Length!=6)throw new ArgumentException("Analytic radial coordinates require six scalars.");
            // (x,y) -> (wx,wy) -> (N=|w|²,D=2*w·(C-F)).
            Number(c[1]);Emit("sub exch ");Number(c[0]);Emit("sub exch 2 copy dup mul exch dup mul add 3 1 roll ");
            Number(c[4]-c[1]);Emit("mul exch ");Number(c[3]-c[0]);Emit("mul add 2 mul ");
            Emit("1 index 0 eq { pop pop ");
            var focal=stops.Span[0];for(int i=1;i<stops.Length&&stops.Span[i].Offset==0;i++){work(1);focal=stops.Span[i];}
            Constant(focal);Emit("} { dup 0 gt { ");
            if(gradient.Spread==SvgNativeSpread.Pad)Emit("2 copy ge { pop pop 1 } { div } ifelse ");
            else
            {
                if(gradient.Spread==SvgNativeSpread.Reflect)Emit("2 mul ");
                else if(gradient.Spread!=SvgNativeSpread.Repeat)throw new ArgumentOutOfRangeException(nameof(gradient));
                // State (period,numerator,scale). Each doubled scale is <= N;
                // subtraction is guarded, and the final denominator stays >0.
                Emit("dup 3 1 roll ");
                for(int i=0;i<2048;i++)Emit("2 copy exch 2 div le { 2 mul } if ");
                for(int i=0;i<2048;i++)Emit("dup 3 index ge { 2 copy ge { dup 3 1 roll sub exch } if 2 div } if ");
                Emit("pop exch div ");Clamp();
                if(gradient.Spread==SvgNativeSpread.Reflect)Emit("2 mul 1 sub abs 1 exch sub ");
            }
            Ramp();Emit("} { pop pop ");if(alpha)Emit("0 ");else Emit("0 0 0 ");Emit("} ifelse } ifelse }");
        }
        else
        {
            switch(gradient.Spread)
            {
                case SvgNativeSpread.Pad:Clamp();break;
                case SvgNativeSpread.Repeat:Emit("dup floor sub ");break;
                case SvgNativeSpread.Reflect:Emit("dup 2 div floor 2 mul sub 1 sub abs 1 exch sub ");break;
                default:throw new ArgumentOutOfRangeException(nameof(gradient));
            }
            Ramp();Emit("}");
        }
        void Ramp()
        {
            Emit("dup ");Number(stops.Span[^1].Offset);Emit("ge { pop ");Constant(stops.Span[^1]);Emit("} { dup ");
            Number(stops.Span[0].Offset);Emit("lt { pop ");Constant(stops.Span[0]);Emit("} { ");
            if(count==0){Emit("pop ");Constant(stops.Span[^1]);}else Branch(0,count,0);
            Emit("} ifelse } ifelse ");
        }
        work(text.Length);reserve(128L+4L*text.Length);string program=text.ToString();return Encoding.ASCII.GetBytes(program);

        void Emit(string literal)
        {
            work(literal.Length+1L);RequireCapacity(options.MaxPatternDataBytes,text.Length+(long)literal.Length,"MaxPatternDataBytes","ImportSvg");
            int needed=checked(text.Length+literal.Length);
            if(needed>text.Capacity)
            {
                int capacity=(int)Math.Min(options.MaxPatternDataBytes,Math.Max((long)needed,2L*text.Capacity));
                reserve(128L+2L*capacity);work(text.Length);text.EnsureCapacity(capacity);
            }
            text.Append(literal);
        }
        void Number(decimal number)
        {
            work(64);if(number< -1000000000000000000000000m||number>1000000000000000000000000m)throw ContentLimit("MaxGradientDomain","ImportSvg");
            reserve(192);Emit(number.ToString("0.############################",CultureInfo.InvariantCulture));Emit(" ");
        }
        void Constant(SvgNativeStop stop)
        {if(alpha)Number(stop.Alpha);else{Number(stop.R);Number(stop.G);Number(stop.B);}}
        void Branch(int first,int end,int depth)
        {
            work(16);if(depth>32)throw ContentLimit("MaxGradientStops","ImportSvg");
            if(end-first==1){Segment(stops.Span[segments[first]],stops.Span[segments[first]+1]);return;}
            int middle=first+(end-first)/2;Emit("dup ");Number(stops.Span[segments[middle]].Offset);Emit("lt { ");
            Branch(first,middle,depth+1);Emit("} { ");Branch(middle,end,depth+1);Emit("} ifelse ");
        }
        void Segment(SvgNativeStop a,SvgNativeStop z)
        {
            Emit(" ");Number(a.Offset);Emit("sub ");Number(z.Offset-a.Offset);Emit("div ");
            if(alpha){Component(a.Alpha,z.Alpha,false);return;}
            Emit("dup ");Component(a.R,z.R,gradient.LinearRgb);Emit("exch dup ");
            Component(a.G,z.G,gradient.LinearRgb);Emit("exch ");Component(a.B,z.B,gradient.LinearRgb);
        }
        void Component(decimal first,decimal last,bool linear)
        {
            if(linear){first=Linear(first);last=Linear(last);}
            Number(last-first);Emit("mul ");Number(first);Emit("add ");
            if(linear){Clamp();Emit("dup 0.0031308 le { 12.92 mul } { 0.4166666666666666666666666667 exp 1.055 mul 0.055 sub } ifelse ");}
        }
        void Clamp()=>Emit("dup 0 lt { pop 0 } if dup 1 gt { pop 1 } if ");
        decimal Linear(decimal value)
        {work(64);double n=(double)value;return (decimal)(n<=.04045?n/12.92:Math.Pow((n+.055)/1.055,2.4));}
    }
}
