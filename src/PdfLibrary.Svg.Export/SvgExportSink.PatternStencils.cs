namespace PdfLibrary;

internal sealed partial class SvgExportSink
{
    private void PaintServerStencil(PdfRenderImagePlane image,PdfRenderMatrix toPage,
        PdfRenderColorSelection paint,PdfRenderSource source)
    {
        if(image.Interpolate)throw budget.Unsupported("SvgPaintServerProfile",source);
        var sampler=new PdfRenderImageSampler(budget,colors!,source);sampler.Validate(image);
        Validate(toPage,source);_=GradientInverse(toPage,source);
        bool opacity=BeginObject(true,false,source);int previous=clip,depth=clipDepth;
        const long scratch=512;budget.Reserve(scratch);
        try
        {
            if(clipDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
            int id=budget.Resource();Element();Element();Element();
            plan.Text("<defs><clipPath id=\"c");plan.Integer(id);plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><path");
            ClipAttribute(clip);plan.Text(" d=\"");
            var map=toPage.Then(frame!.PageToSvg);bool any=false;
            Span<PdfRenderPoint> points=stackalloc PdfRenderPoint[4];
            double left=double.PositiveInfinity,bottom=left,right=double.NegativeInfinity,top=right;
            for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++)
            {
                budget.Work(8);if(sampler.ImageTexel(image,x,y,null).First!=0)continue;
                budget.PathSegments(4);any=true;
                double l=(double)x/image.Width,r=(double)(x+1)/image.Width,
                    b=1-(double)(y+1)/image.Height,t=1-(double)y/image.Height;
                points[0]=Point(map,new(l,b),source);points[1]=Point(map,new(r,b),source);
                points[2]=Point(map,new(r,t),source);points[3]=Point(map,new(l,t),source);
                for(int i=0;i<4;i++)
                {
                    budget.Work(8);var p=points[i];left=Math.Min(left,p.X);right=Math.Max(right,p.X);bottom=Math.Min(bottom,p.Y);top=Math.Max(top,p.Y);
                    plan.Text(i==0?"M":"L");plan.Number(p.X);plan.Text(" ");plan.Number(p.Y);
                }
                plan.Text("Z");
            }
            plan.Text("\"/></clipPath></defs>");clip=id;clipDepth++;
            if(any)
            {
                var bounds=new PdfRenderRectangle(Math.Max(0,left),Math.Max(0,bottom),Math.Min(frame.Width,right),Math.Min(frame.Height,top));
                if(bounds.Left<bounds.Right&&bounds.Bottom<bounds.Top)
                {if(paint.Tiling is { } tiling)PaintTiles(tiling,bounds,source);else DrawShading(paint.Shading!,source);}
            }
        }
        finally{clip=previous;clipDepth=depth;budget.Release(scratch);}
        EndObject(opacity);
    }
}
