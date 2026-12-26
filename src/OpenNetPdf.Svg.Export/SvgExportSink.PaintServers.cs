namespace OpenNetPdf;

internal sealed partial class SvgExportSink
{
    private int patternDepth;

    private void PaintServer(PdfRenderColorSelection selected,bool stroke,bool evenOdd,PdfRenderSource source,bool supplementDegenerate=true)
    {
        int previous=clip,depth=clipDepth;
        try
        {
            var bounds=PaintServerClip(stroke,evenOdd,source,supplementDegenerate);clipDepth++;
            if(bounds.Left>=bounds.Right||bounds.Bottom>=bounds.Top)return;
            if(selected.Tiling is { } tiling)PaintTiles(tiling,bounds,source);
            else if(selected.Shading is { } shading)DrawShading(shading,source);
            else throw budget.Unsupported("SvgPaintServerProfile",source);
        }
        finally{clip=previous;clipDepth=depth;}
    }

    private PdfRenderRectangle PaintServerClip(bool stroke,bool evenOdd,PdfRenderSource source,bool supplementDegenerate)
    {
        if(clipDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        int id=budget.Resource();Element();Element();Element();
        plan.Text("<defs><clipPath id=\"c");plan.Integer(id);plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><path");
        ClipAttribute(clip);plan.Text(" clip-rule=\"");Rule(stroke?false:evenOdd);plan.Text("\" d=\"");
        double left=double.PositiveInfinity,right=double.NegativeInfinity,bottom=left,top=right;
        if(stroke)
        {
            Notice(PdfSvgExportReason.StrokeOutlinedAtExportScale,source);
            if(line.Width==0)Notice(PdfSvgExportReason.HairlineAtExportScale,source);
            double scale=settings.Dpi/72;var device=frame!.PageToSvg.Then(new(scale,0,0,scale,0,0));
            PdfGraphicsCanvas.EmitSvgStroke(path!.Span,matrix,device,line,budget,source,(points,transform)=>
            {
                for(int i=0;i<points.Length;i++)
                {
                    budget.Work(12);var point=Point(transform,points[i],source);
                    point=new(Finite(point.X/scale,source),Finite(point.Y/scale,source));Track(point);
                    plan.Text(i==0?"M":"L");plan.Number(point.X);plan.Text(" ");plan.Number(point.Y);
                }
                plan.Text("Z");
            });
        }
        else
        {
            PathData(frame!.PageToSvg,source);
            foreach(var segment in path!.Span)
            {
                budget.Work(1);if(segment.Verb==PdfRenderPathVerb.Close)continue;
                Track(Point(frame.PageToSvg,segment.End,source));
                if(segment.Verb is PdfRenderPathVerb.Cubic or PdfRenderPathVerb.Quadratic)Track(Point(frame.PageToSvg,segment.Control1,source));
                if(segment.Verb==PdfRenderPathVerb.Cubic)Track(Point(frame.PageToSvg,segment.Control2,source));
            }
        }
        plan.Text("\"/>");
        if(!stroke&&supplementDegenerate)DegenerateFill(evenOdd,source,clip,default,true);
        plan.Text("</clipPath></defs>");clip=id;
        if(!stroke&&supplementDegenerate&&double.IsFinite(left))
        {double extra=72/settings.Dpi;left=Finite(left-extra,source);right=Finite(right+extra,source);bottom=Finite(bottom-extra,source);top=Finite(top+extra,source);}
        return new(Math.Max(0,left),Math.Max(0,bottom),Math.Min(frame!.Width,right),Math.Min(frame.Height,top));
        void Track(PdfRenderPoint p)
        {budget.Work(4);left=Math.Min(left,p.X);right=Math.Max(right,p.X);bottom=Math.Min(bottom,p.Y);top=Math.Max(top,p.Y);}
    }

    private void PaintTiles(PdfRenderTilingProgram program,PdfRenderRectangle bounds,PdfRenderSource source)
    {
        if(patternDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        if(groupDepth>=budget.MaxGroupDepth)throw budget.Limit("MaxGroupDepth");
        if(program.Inner.Blend!=PdfBlendMode.Normal||program.Inner.Mask is not null||program.Inner.AlphaIsShape
            ||program.Inner.Fill!=1||program.Inner.Stroke!=1)throw budget.Unsupported("SvgPaintServerProfile",source);
        double scale=settings.Dpi/72;
        var device=frame!.PageToSvg.Then(new(scale,0,0,scale,0,0));
        Notice(PdfSvgExportReason.PatternAtExportScale,program.Source);
        // Opaque Normal cell marks have the same knockout result as ordered
        // replacement. Fractional cell alpha/masks are refused at actual paint;
        // they cannot silently become ordinary per-cell source-over groups.
        var region=frame.Region;
        var outer=new PdfRenderGroup(false,false,false,null,new(region.Left,region.Bottom,region.Right,region.Top),PdfRenderMatrix.Identity,source);
        BeginForm(outer,null,PdfRenderCompositeState.Initial);patternDepth++;groupDepth++;
        try
        {
            intent=program.Intent;
            PdfGraphicsCanvas.ReplaySvgTiling(program,device,bounds.Left*scale,bounds.Bottom*scale,
                bounds.Right*scale,bounds.Top*scale,budget,tile=>
                {
                    BeginForm(new(false,false,false,null,program.Box,tile,program.Source),null,program.Inner);
                    program.Replay(tile);EndForm();
                });
            EndForm();
        }
        finally{patternDepth--;groupDepth--;}
    }

    private int PolygonClip(ReadOnlySpan<PdfRenderPoint> points,PdfRenderSource source)
    {
        if(clipDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        int id=budget.Resource();Element();Element();Element();
        plan.Text("<defs><clipPath id=\"c");plan.Integer(id);plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><path");ClipAttribute(clip);plan.Text(" d=\"");
        for(int i=0;i<points.Length;i++)
        {budget.Work(4);plan.Text(i==0?"M":"L");plan.Number(Finite(points[i].X,source));plan.Text(" ");plan.Number(Finite(points[i].Y,source));}
        plan.Text("Z\"/></clipPath></defs>");clipDepth++;return id;
    }

    private void ShadingRectangle(int paint,PdfRenderColor? solid=null)
    {
        Element();plan.Text("<rect x=\"0\" y=\"0\" width=\"");plan.Number(frame!.Width);plan.Text("\" height=\"");plan.Number(frame.Height);
        plan.Text("\" fill=\"");if(solid is { } color)Color(color);else{plan.Text("url(#p");plan.Integer(paint);plan.Text(")");}
        plan.Text("\"");ClipAttribute(clip);plan.Text("/>");
    }
}
