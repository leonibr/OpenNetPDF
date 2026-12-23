namespace PdfLibrary;

internal sealed partial class SvgExportSink
{
    private PdfRenderColor PaintColor(PdfRenderColorSelection? selection,PdfRenderSource source)
    {
        if(selection is not { } value)throw budget.Unsupported("SvgMissingColor",source);
        if(value.Space.Kind==PdfRenderColorSpaceKind.Pattern)throw budget.Unsupported("SvgPaintServerProfile",source);
        return colors!.Convert(value.Space,value.Components.Span,intent,value.Source);
    }
    private void Color(PdfRenderColor value)
    {
        plan.Text("rgb(");plan.Number(Finite(value.R*100,default));plan.Text("%,");plan.Number(Finite(value.G*100,default));
        plan.Text("%,");plan.Number(Finite(value.B*100,default));plan.Text("%)");
    }
    private void ClipAttribute(int id)
    {if(id!=0){plan.Text(" clip-path=\"url(#c");plan.Integer(id);plan.Text(")\"");}}
    private void Rule(bool evenOdd){plan.Text(evenOdd?"evenodd":"nonzero");}
    private void PaintFill(bool evenOdd,PdfRenderSource source,bool supplementDegenerate=true)
    {
        if(fill is { } selected&&(selected.Shading is not null||selected.Tiling is not null))
        {PaintServer(selected,false,evenOdd,source,supplementDegenerate);return;}
        var color=PaintColor(fill,source);if(color.NoPaint)return;
        Element();plan.Text("<path fill=\"");Color(color);plan.Text("\" fill-rule=\"");Rule(evenOdd);plan.Text("\"");ClipAttribute(clip);
        plan.Text(" d=\"");PathData(frame!.PageToSvg,source);plan.Text("\"/>");
        if(supplementDegenerate)DegenerateFill(evenOdd,source,clip,color,false);
    }
    private void PaintStroke(PdfRenderSource source)
    {
        if(stroke is { } selected&&(selected.Shading is not null||selected.Tiling is not null))
        {PaintServer(selected,true,false,source);return;}
        var color=PaintColor(stroke,source);if(color.NoPaint)return;
        var effective=matrix.Then(frame!.PageToSvg);Validate(effective,source);
        double determinant=Finite(matrix.A*matrix.D-matrix.B*matrix.C,source);
        if(determinant==0)throw budget.Unsupported("SingularRenderStrokeTransform",source);
        bool geometry=line.Width==0;
        foreach(double entry in line.Dash.Span){budget.Work(1);if(entry==0)geometry=true;}
        // SVG square caps on a closed point differ from PDF's round-only rule.
        // The same Graphics engine also handles zero-length dash directions.
        PdfRenderPoint? first=null;bool hasDifferent=false,hasSegment=false;
        foreach(var segment in path!.Span)
        {
            budget.Work(2);if(segment.Verb==PdfRenderPathVerb.Move)
            {if(hasSegment&&!hasDifferent)geometry=true;first=segment.End;hasSegment=hasDifferent=false;continue;}
            hasSegment=true;
            if(first is { } point&&(segment.End!=point
                ||(segment.Verb is PdfRenderPathVerb.Cubic or PdfRenderPathVerb.Quadratic)&&segment.Control1!=point
                ||segment.Verb==PdfRenderPathVerb.Cubic&&segment.Control2!=point))hasDifferent=true;
        }
        if(hasSegment&&!hasDifferent)geometry=true;
        if(geometry)
        {
            if(line.Width==0)Notice(PdfSvgExportReason.HairlineAtExportScale,source);
            else Notice(PdfSvgExportReason.StrokeOutlinedAtExportScale,source);
            double scale=settings.Dpi/72;var device=frame.PageToSvg.Then(new(scale,0,0,scale,0,0));Validate(device,source);
            // The shared engine normalizes component winding. One nonzero SVG
            // path computes the union, avoiding internal antialiased seams.
            Element();plan.Text("<path fill=\"");Color(color);plan.Text("\"");ClipAttribute(clip);plan.Text(" d=\"");
            PdfGraphicsCanvas.EmitSvgStroke(path.Span,matrix,device,line,budget,source,
                (points,transform)=>
                {
                    for(int i=0;i<points.Length;i++)
                    {
                        budget.Work(12);var point=Point(transform,points[i],source);
                        plan.Text(i==0?"M":"L");plan.Number(Finite(point.X/scale,source));plan.Text(" ");plan.Number(Finite(point.Y/scale,source));
                    }
                    plan.Text("Z");
                });
            plan.Text("\"/>");
            return;
        }
        // An inverse paint map, not an inverse construction map, establishes
        // width/dash units while preserving the actual constructed locations.
        var inverse=new PdfRenderMatrix(matrix.D/determinant,-matrix.B/determinant,-matrix.C/determinant,matrix.A/determinant,0,0);
        Validate(inverse,source);Element();plan.Text("<g");ClipAttribute(clip);plan.Text(">");
        Element();plan.Text("<path fill=\"none\" stroke=\"");Color(color);plan.Text("\" stroke-width=\"");plan.Number(line.Width);
        plan.Text("\" stroke-linecap=\"");plan.Text(line.Cap switch{0=>"butt",1=>"round",_=>"square"});
        plan.Text("\" stroke-linejoin=\"");plan.Text(line.Join switch{0=>"miter",1=>"round",_=>"bevel"});
        plan.Text("\" stroke-miterlimit=\"");plan.Number(line.MiterLimit);plan.Text("\"");
        if(!line.Dash.IsEmpty)
        {
            plan.Text(" stroke-dasharray=\"");foreach(double entry in line.Dash.Span){budget.Work(1);plan.Number(entry);plan.Text(" ");}
            plan.Text("\" stroke-dashoffset=\"");plan.Number(line.DashPhase);plan.Text("\"");
        }
        // The page-space clip belongs to the wrapper, outside the local transform.
        plan.Text(" transform=\"");MatrixData(effective);plan.Text("\" d=\"");
        PathData(inverse,source,matrix.E,matrix.F);plan.Text("\"/></g>");
    }
    private void MatrixData(PdfRenderMatrix value)
    {
        plan.Text("matrix(");plan.Number(value.A);plan.Text(" ");plan.Number(value.B);plan.Text(" ");plan.Number(value.C);plan.Text(" ");
        plan.Number(value.D);plan.Text(" ");plan.Number(value.E);plan.Text(" ");plan.Number(value.F);plan.Text(")");
    }
    private void PathData(PdfRenderMatrix transform,PdfRenderSource source,double subtractX=0,double subtractY=0)
        =>SegmentData(path!.Span,transform,source,subtractX,subtractY);
    private void SegmentData(ReadOnlySpan<PdfRenderPathSegment> segments,PdfRenderMatrix transform,PdfRenderSource source,double subtractX=0,double subtractY=0)
    {
        foreach(var segment in segments)
        {
            budget.Work(16);
            void Coordinates(PdfRenderPoint point)
            {
                point=new(Finite(point.X-subtractX,source),Finite(point.Y-subtractY,source));
                point=Point(transform,point,source);plan.Number(point.X);plan.Text(" ");plan.Number(point.Y);plan.Text(" ");
            }
            switch(segment.Verb)
            {
                case PdfRenderPathVerb.Move:plan.Text("M");Coordinates(segment.End);break;
                case PdfRenderPathVerb.Line:plan.Text("L");Coordinates(segment.End);break;
                case PdfRenderPathVerb.Quadratic:plan.Text("Q");Coordinates(segment.Control1);Coordinates(segment.End);break;
                case PdfRenderPathVerb.Cubic:plan.Text("C");Coordinates(segment.Control1);Coordinates(segment.Control2);Coordinates(segment.End);break;
                case PdfRenderPathVerb.Close:plan.Text("Z");break;
                default:throw budget.Unsupported("SvgPathVerb",source);
            }
        }
    }
    private void ApplyClip(PdfRenderSource source)
    {
        if(clipDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        int next=budget.Resource();Element();Element();Element();
        plan.Text("<defs><clipPath id=\"c");plan.Integer(next);plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><path clip-rule=\"");Rule(pendingEvenOdd);plan.Text("\"");ClipAttribute(clip);
        plan.Text(" d=\"");PathData(frame!.PageToSvg,source);plan.Text("\"/>");
        DegenerateFill(pendingEvenOdd,source,clip,default,true);
        plan.Text("</clipPath></defs>");clip=next;clipDepth++;
    }
    private void DegenerateFill(bool evenOdd,PdfRenderSource source,int currentClip,PdfRenderColor color,bool clipping)
    {
        double scale=settings.Dpi/72;var device=frame!.PageToSvg.Then(new(scale,0,0,scale,0,0));
        double dw=Math.Ceiling(frame.Width*scale),dh=Math.Ceiling(frame.Height*scale);
        bool representable=double.IsFinite(dw)&&double.IsFinite(dh)&&dw<=int.MaxValue&&dh<=int.MaxValue&&dw*dh<=int.MaxValue;
        int width=representable?Math.Max(1,(int)dw):0,height=representable?Math.Max(1,(int)dh):0;
        bool any=PdfGraphicsCanvas.EmitSvgDegenerateFill(path!.Span,device,width,height,evenOdd,budget,source,
            (pixel,samples,full)=>
            {
                int x=pixel%width,y=pixel/width;
                if(full){Rectangle(x/scale,y/scale,1/scale,1/scale);return;}
                for(int sample=0;sample<16;sample++)
                {budget.Work(1);if((samples&(1<<sample))!=0)Rectangle((x+(sample&3)/4d)/scale,(y+(sample>>2)/4d)/scale,.25/scale,.25/scale);}
            });
        if(any)Notice(PdfSvgExportReason.DegenerateFillAtExportScale,source);
        void Rectangle(double x,double y,double width,double height)
        {
            budget.PathSegments(4);Element();plan.Text("<rect x=\"");plan.Number(x);plan.Text("\" y=\"");plan.Number(y);plan.Text("\" width=\"");plan.Number(width);
            plan.Text("\" height=\"");plan.Number(height);plan.Text("\"");ClipAttribute(currentClip);
            if(!clipping){plan.Text(" fill=\"");Color(color);plan.Text("\"");}plan.Text("/>");
        }
    }
}
