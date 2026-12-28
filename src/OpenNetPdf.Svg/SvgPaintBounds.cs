namespace OpenNetPdf;

internal readonly record struct SvgRect(double Left,double Bottom,double Right,double Top)
{
    internal bool Empty=>Right<Left||Top<Bottom;
    internal static SvgRect None=>new(double.PositiveInfinity,double.PositiveInfinity,double.NegativeInfinity,double.NegativeInfinity);
    internal SvgRect Union(SvgRect b)=>b.Empty?this:Empty?b:new(Math.Min(Left,b.Left),Math.Min(Bottom,b.Bottom),Math.Max(Right,b.Right),Math.Max(Top,b.Top));
    internal SvgRect Intersect(SvgRect b)=>new(Math.Max(Left,b.Left),Math.Max(Bottom,b.Bottom),Math.Min(Right,b.Right),Math.Min(Top,b.Top));
    internal SvgRect Point(double x,double y)=>Union(new(x,y,x,y));
}

internal static class SvgPaintBounds
{
    private readonly record struct Matrix(double A,double B,double C,double D,double E,double F)
    {
        internal (double X,double Y) Point(double x,double y)=>(A*x+C*y+E,B*x+D*y+F);
        internal Matrix Concat(SvgNativeCommand m)=>new(A*(double)m.X+C*(double)m.Y,B*(double)m.X+D*(double)m.Y,
            A*(double)m.X2+C*(double)m.Y2,B*(double)m.X2+D*(double)m.Y2,A*(double)m.X3+C*(double)m.Y3+E,B*(double)m.X3+D*(double)m.Y3+F);
        internal double Norm=>Math.Sqrt(Math.Max(Math.Abs(A)+Math.Abs(B),Math.Abs(C)+Math.Abs(D))*Math.Max(Math.Abs(A)+Math.Abs(C),Math.Abs(B)+Math.Abs(D)));
    }
    private readonly record struct State(Matrix Matrix,SvgRect Clip,double Width,double Miter,int Join,int Cap);
    internal static SvgRect Calculate(IReadOnlyList<SvgNativeCommand> commands,SvgImportBudget b,int first=0,int end=-1,bool includePath=false)
    {
        int capacity=b.Options.MaxDepth+b.Options.MaxReferenceDepth+8;b.Reserve(128L+160L*capacity);
        var stack=new State[capacity];int depth=0;
        var state=new State(new(1,0,0,1,0,0),new(double.NegativeInfinity,double.NegativeInfinity,double.PositiveInfinity,double.PositiveInfinity),1,4,0,0);
        SvgRect path=SvgRect.None,paint=SvgRect.None;double px=0,py=0,sx=0,sy=0;
        if(end<0)end=commands.Count;
        for(int index=first;index<end;index++)
        {
            var c=commands[index];
            b.Work(32);
            switch(c.Verb)
            {
                case SvgNativeVerb.Save:if(depth==capacity)throw b.Limit("MaxDepth");stack[depth++]=state;break;
                case SvgNativeVerb.Restore:state=stack[--depth];break;
                case SvgNativeVerb.Transform:state=state with{Matrix=state.Matrix.Concat(c)};break;
                case SvgNativeVerb.Move:
                    (px,py)=state.Matrix.Point((double)c.X,(double)c.Y);sx=px;sy=py;path=path.Point(px,py);break;
                case SvgNativeVerb.Line:
                    (px,py)=state.Matrix.Point((double)c.X,(double)c.Y);path=path.Point(px,py);break;
                case SvgNativeVerb.Close:px=sx;py=sy;path=path.Point(px,py);break;
                case SvgNativeVerb.Cubic:
                    var p1=state.Matrix.Point((double)c.X,(double)c.Y);var p2=state.Matrix.Point((double)c.X2,(double)c.Y2);var endpoint=state.Matrix.Point((double)c.X3,(double)c.Y3);
                    path=path.Point(endpoint.X,endpoint.Y);Extrema(px,p1.X,p2.X,endpoint.X,true);Extrema(py,p1.Y,p2.Y,endpoint.Y,false);px=endpoint.X;py=endpoint.Y;break;
                case SvgNativeVerb.Clip:state=state with{Clip=state.Clip.Intersect(path)};path=SvgRect.None;break;
                case SvgNativeVerb.Fill:paint=paint.Union(path.Intersect(state.Clip));path=SvgRect.None;break;
                case SvgNativeVerb.Stroke:
                    if(!path.Empty)
                    {
                        double factor=state.Join==0?Math.Max(state.Miter,Math.Sqrt(2)):Math.Sqrt(2);
                        double radius=state.Width*.5*factor*state.Matrix.Norm;b.Work(24);
                        if(!double.IsFinite(radius))throw b.Unsupported("SvgBoundsRange");
                        paint=paint.Union(new SvgRect(path.Left-radius,path.Bottom-radius,path.Right+radius,path.Top+radius).Intersect(state.Clip));
                    }
                    path=SvgRect.None;break;
                case SvgNativeVerb.End:path=SvgRect.None;break;
                case SvgNativeVerb.LineWidth:state=state with{Width=(double)c.X};break;
                case SvgNativeVerb.MiterLimit:state=state with{Miter=(double)c.X};break;
                case SvgNativeVerb.LineJoin:state=state with{Join=(int)c.X};break;
                case SvgNativeVerb.LineCap:state=state with{Cap=(int)c.X};break;
                case SvgNativeVerb.Image:
                    SvgRect image=SvgRect.None;
                    for(int i=0;i<4;i++){b.Work(8);var p=state.Matrix.Point((double)c.X+((i&1)==0?0:(double)c.X2),(double)c.Y+((i&2)==0?0:(double)c.Y2));image=image.Point(p.X,p.Y);}
                    paint=paint.Union(image.Intersect(state.Clip));break;
                case SvgNativeVerb.Text:
                    if(c.Text is {ObjectBounds.Length:4} cells)
                    {
                        var box=cells.ObjectBounds.Span;for(int i=0;i<4;i++){b.Work(8);var p=state.Matrix.Point((double)box[(i&1)==0?0:2],(double)box[(i&2)==0?1:3]);paint=paint.Point(p.X,p.Y);}
                    }
                    else if(c.Text is { } source)foreach(var glyph in source.Glyphs.Span)
                    {
                        b.Work(32);if(glyph.Empty)continue;SvgRect ink=SvgRect.None;double scale=(double)glyph.Size/1000;
                        Corner((double)glyph.Left,(double)glyph.Bottom);Corner((double)glyph.Right,(double)glyph.Bottom);
                        Corner((double)glyph.Right,(double)glyph.Top);Corner((double)glyph.Left,(double)glyph.Top);
                        if(c.X is 1 or 2)
                        {double radius=state.Width*.5*Math.Max(state.Miter,Math.Sqrt(2))*state.Matrix.Norm;ink=new(ink.Left-radius,ink.Bottom-radius,ink.Right+radius,ink.Top+radius);}
                        paint=paint.Union(ink.Intersect(state.Clip));
                        void Corner(double x,double y)
                        {
                            var point=state.Matrix.Point((double)glyph.X+scale*((double)glyph.A*x+(double)glyph.C*y),
                                (double)glyph.Y+scale*((double)glyph.B*x+(double)glyph.D*y));ink=ink.Point(point.X,point.Y);
                        }
                    }
                    break;
            }
            if(!paint.Empty&&(!double.IsFinite(paint.Left)||!double.IsFinite(paint.Bottom)||!double.IsFinite(paint.Right)||!double.IsFinite(paint.Top)))throw b.Unsupported("SvgBoundsRange");

            void Extrema(double v0,double v1,double v2,double v3,bool xAxis)
            {
                b.Work(64);double a=-v0+3*v1-3*v2+v3,bb=2*(v0-2*v1+v2),cc=v1-v0;
                if(a==0){if(bb!=0)At(-cc/bb);return;}
                double discriminant=bb*bb-4*a*cc;if(discriminant<0)return;
                double root=Math.Sqrt(discriminant);At((-bb-root)/(2*a));At((-bb+root)/(2*a));
                void At(double t)
                {
                    if(t<=0||t>=1)return;b.Work(24);double u=1-t,value=u*u*u*v0+3*u*u*t*v1+3*u*t*t*v2+t*t*t*v3;
                    path=xAxis?new(Math.Min(path.Left,value),path.Bottom,Math.Max(path.Right,value),path.Top)
                        :new(path.Left,Math.Min(path.Bottom,value),path.Right,Math.Max(path.Top,value));
                }
            }
        }
        return includePath?paint.Union(path):paint;
    }
}
