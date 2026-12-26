namespace OpenNetPdf;

internal sealed partial class SvgExportSink
{
    public void Shading(PdfRenderShadingPaint shading,PdfRenderSource source)
    {
        Active();bool opacity=BeginObject(true,false,source);
        DrawShading(shading,source);EndObject(opacity);
    }

    private void DrawShading(PdfRenderShadingPaint paint,PdfRenderSource source)
    {
        var program=paint.Program;var coords=program.Coordinates.Span;
        if(program.Space.Kind!=PdfRenderColorSpaceKind.DeviceRgb||program.Space.Components!=3
            ||program.Type is not(2 or 3)||program.Domain.Length!=2
            ||program.Functions.Length!=(program.FunctionArray?3:1))throw budget.Unsupported("SvgPaintServerProfile",source);
        if(paint.CompositeOverride is { } inner&&(inner.Blend!=PdfBlendMode.Normal||inner.Mask is not null||inner.AlphaIsShape
            ||inner.Fill!=1||inner.Stroke!=1))throw budget.Unsupported("SvgPaintServerProfile",source);
        foreach(var function in program.Functions)
        {
            budget.Work(8);
            if(function.Type!=2||function.Exponent!=1||function.Inputs!=1||function.Outputs!=(program.FunctionArray?1:3)
                ||function.Domain.Length!=2)throw budget.Unsupported("SvgPaintServerProfile",source);
        }
        if(program.Type==3&&(coords.Length!=6||coords[0]!=coords[3]||coords[1]!=coords[4]||coords[2]!=0
            ||coords[5]<=0||!program.ExtendStart||!program.ExtendEnd))throw budget.Unsupported("SvgPaintServerProfile",source);
        if(program.Type==2&&(coords.Length!=4||coords[0]==coords[2]&&coords[1]==coords[3]))throw budget.Unsupported("SvgPaintServerProfile",source);
        var toSvg=paint.ToPage.Then(frame!.PageToSvg);Validate(toSvg,source);
        _=GradientInverse(toSvg,source);
        int previous=clip,depth=clipDepth;
        const long scratch=4096;budget.Reserve(scratch);
        try
        {
            Span<PdfRenderPoint> polygon=stackalloc PdfRenderPoint[4];
            if(program.Box is { } box)
            {
                polygon[0]=Point(toSvg,new(box.Left,box.Bottom),source);polygon[1]=Point(toSvg,new(box.Right,box.Bottom),source);
                polygon[2]=Point(toSvg,new(box.Right,box.Top),source);polygon[3]=Point(toSvg,new(box.Left,box.Top),source);
                clip=PolygonClip(polygon,source);
            }
            // Direct sh ignores Background. A shading pattern's background is
            // inside its implicit group and precedes the actual shaded support.
            if(paint.Pattern&&!program.Background.IsEmpty)
            {
                var background=colors!.Convert(program.Space,program.Background.Span,paint.IntentOverride??intent,program.Source);
                if(!background.NoPaint)ShadingRectangle(0,background);
            }
            if(program.Type==2&&(!program.ExtendStart||!program.ExtendEnd))
            {
                double dx=Finite(coords[2]-coords[0],source),dy=Finite(coords[3]-coords[1],source);
                var strip=new PdfRenderMatrix(dx,dy,-dy,dx,coords[0],coords[1]).Then(toSvg);
                var inverse=GradientInverse(strip,source);
                double lo=double.PositiveInfinity,hi=double.NegativeInfinity,low=lo,high=hi;
                for(int corner=0;corner<4;corner++)
                {
                    var p=Point(inverse,new((corner&1)==0?0:frame.Width,(corner&2)==0?0:frame.Height),source);
                    lo=Math.Min(lo,p.X);hi=Math.Max(hi,p.X);low=Math.Min(low,p.Y);high=Math.Max(high,p.Y);
                }
                lo=program.ExtendStart?Finite(Math.BitDecrement(lo),source):0;
                hi=program.ExtendEnd?Finite(Math.BitIncrement(hi),source):1;
                low=Finite(Math.BitDecrement(low),source);high=Finite(Math.BitIncrement(high),source);
                polygon[0]=Point(strip,new(lo,low),source);polygon[1]=Point(strip,new(hi,low),source);
                polygon[2]=Point(strip,new(hi,high),source);polygon[3]=Point(strip,new(lo,high),source);
                clip=PolygonClip(polygon,source);
            }
            int id=budget.Resource();Element();Element();
            plan.Text(program.Type==2?"<defs><linearGradient id=\"p":"<defs><radialGradient id=\"p");plan.Integer(id);
            plan.Text("\" gradientUnits=\"userSpaceOnUse\" color-interpolation=\"sRGB\" spreadMethod=\"pad\"");
            if(program.Type==2)
            {
                Attribute("x1",coords[0]);Attribute("y1",coords[1]);Attribute("x2",coords[2]);Attribute("y2",coords[3]);
            }
            else{Attribute("cx",coords[3]);Attribute("cy",coords[4]);Attribute("r",coords[5]);Attribute("fx",coords[0]);Attribute("fy",coords[1]);}
            plan.Text(" gradientTransform=\"");MatrixData(toSvg);plan.Text("\">");
            EmitGradientStops(program,paint.IntentOverride??intent,source);
            plan.Text(program.Type==2?"</linearGradient></defs>":"</radialGradient></defs>");
            ShadingRectangle(id);
        }
        finally{clip=previous;clipDepth=depth;budget.Release(scratch);}
        void Attribute(string name,double value){plan.Text(" ");plan.Text(name);plan.Text("=\"");plan.Number(Finite(value,source));plan.Text("\"");}
    }

    private PdfRenderMatrix GradientInverse(PdfRenderMatrix value,PdfRenderSource source)
    {
        double det=Finite(Finite(value.A*value.D,source)-Finite(value.B*value.C,source),source);
        if(det==0)throw budget.Unsupported("SvgPaintServerProfile",source);
        var inverse=new PdfRenderMatrix(value.D/det,-value.B/det,-value.C/det,value.A/det,0,0);
        Validate(inverse,source);
        return inverse with{E=Finite(-inverse.A*value.E-inverse.C*value.F,source),F=Finite(-inverse.B*value.E-inverse.D*value.F,source)};
    }

    private void EmitGradientStops(PdfRenderShadingProgram program,PdfRenderingIntent renderingIntent,PdfRenderSource source)
    {
        // Domain and Range clamps can introduce exact linear breakpoints. Their
        // finite analytic locations become stops; no sampled approximation or
        // independent function evaluator is introduced.
        Span<double> knots=stackalloc double[32];int count=2;knots[0]=0;knots[1]=1;
        double first=program.Domain.Span[0],last=program.Domain.Span[1],span=Finite(last-first,source);
        if(span<=0)throw budget.Unsupported("SvgPaintServerProfile",source);
        foreach(var function in program.Functions)
        {
            AddGradientKnot(knots,ref count,function.Domain.Span[0],first,last,span,source);
            AddGradientKnot(knots,ref count,function.Domain.Span[1],first,last,span,source);
            for(int component=0;component<function.Outputs;component++)
            {
                budget.Work(12);double c0=function.C0.IsEmpty?0:function.C0.Span[component];
                double c1=function.C1.IsEmpty?1:function.C1.Span[component];double slope=Finite(c1-c0,source);
                if(slope==0)continue;
                for(int boundary=0;boundary<(function.Range.IsEmpty?2:4);boundary++)
                {
                    double value=boundary<2?boundary:function.Range.Span[2*component+boundary-2];
                    double at=Finite(Finite(value-c0,source)/slope,source);
                    if(at>function.Domain.Span[0]&&at<function.Domain.Span[1])
                        AddGradientKnot(knots,ref count,at,first,last,span,source);
                }
            }
        }
        Span<double> input=stackalloc double[1];Span<double> values=stackalloc double[3];
        for(int stop=0;stop<count;stop++)
        {
            budget.Work(8);double offset=knots[stop];input[0]=Finite(first+offset*span,source);
            if(program.FunctionArray)
                for(int c=0;c<3;c++)colors!.EvaluateFunction(program.Functions[c],input,values.Slice(c,1),source);
            else colors!.EvaluateFunction(program.Functions[0],input,values,source);
            var color=colors!.Convert(program.Space,values,renderingIntent,program.Source);
            Element();plan.Text("<stop offset=\"");plan.Number(offset);plan.Text("\" stop-color=\"");Color(color);plan.Text("\"/>");
        }
    }
    private void AddGradientKnot(Span<double> knots,ref int count,double at,double first,double last,double span,PdfRenderSource source)
    {
        budget.Work(4);if(at<=first||at>=last)return;
        double normalized=Finite((at-first)/span,source);int where=0;
        while(where<count&&knots[where]<normalized){budget.Work(1);where++;}
        if(where<count&&knots[where]==normalized)return;
        if(count>=knots.Length)throw budget.Unsupported("SvgPaintServerProfile",source);
        for(int i=count;i>where;i--){budget.Work(1);knots[i]=knots[i-1];}knots[where]=normalized;count++;
    }
}
