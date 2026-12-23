namespace PdfLibrary;

// The renderer owns pixels; the export owns its sole aggregate budget and XML.
// Nothing is published as a PdfRenderedPage or given a fresh copy/work allowance.
internal sealed class SvgRasterizedPage:IDisposable
{
    private readonly SvgExportSettings settings;
    private readonly SvgExportBudget budget;
    private readonly SvgExportPlan plan;
    private readonly int page;
    private RenderBuffer<Exclusion>? exclusions;
    private bool disposed;
    private readonly record struct Exclusion(PdfRenderSource Source,long Count);
    internal PdfRasterizer.RenderingSink Sink{get;}
    internal SvgRasterizedPage(SvgExportSettings settings,SvgExportBudget budget,SvgExportPlan plan,int page)
    {
        this.settings=settings;this.budget=budget;this.plan=plan;this.page=page;
        budget.Work(64);budget.Reserve(2048);
        try
        {
            var limits=new PdfRenderLimits{MaxWidth=budget.Limits.MaxRasterWidth,MaxHeight=budget.Limits.MaxRasterHeight,
                MaxPixels=budget.Limits.MaxRasterPixels,MaxOutputBytes=long.MaxValue,MaxDiagnostics=budget.Limits.MaxDiagnostics};
            var options=new RenderOptionsSnapshot(settings.Dpi,settings.Box,settings.Region,settings.Rotation,
                settings.Background??new PdfRgba32(0,0,0,0),[])
                {OptionalContentState=settings.OptionalContentState,
                    AppearanceMode=settings.Appearances==PdfSvgAppearanceMode.Include?PdfRenderAppearanceMode.IncludeVisible:PdfRenderAppearanceMode.ContentOnly};
            Sink=new(options,budget,page,limits,svgRaster:true);
        }
        catch{budget.Release(2048);throw;}
    }
    internal void AppearanceExcluded(PdfRenderSource source)
    {
        Sink.AppearanceExcluded(source);
        exclusions??=new(budget,96);
        for(int i=0;i<exclusions.Count;i++)
        {
            budget.Work(1);var entry=exclusions[i];
            if(entry.Source==source){exclusions[i]=entry with{Count=checked(entry.Count+1)};return;}
        }
        if(exclusions.Count>=budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        exclusions.Add(new(source,1));
    }
    internal PdfSvgExportReport Stage()
    {
        var (pixels,raster)=Sink.BorrowCompletedPixels();
        double w=raster.Region.Right-raster.Region.Left,h=raster.Region.Top-raster.Region.Bottom;
        if(raster.Rotation is 90 or 270)(w,h)=(h,w);
        double physicalWidth=raster.Width*72d/settings.Dpi,physicalHeight=raster.Height*72d/settings.Dpi;
        if(!double.IsFinite(physicalWidth)||!double.IsFinite(physicalHeight)||physicalWidth<=0||physicalHeight<=0)
            throw budget.Unsupported("SvgRasterGeometry");
        var frame=new SvgExportFrame(raster.Region,raster.Rotation,w,h,PdfRenderMatrix.Identity);
        budget.Reserve(1024);budget.Work(64);
        int clip=budget.Resource();budget.Resource();
        for(int i=0;i<5;i++)budget.Element();
        plan.Text("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" version=\"1.1\" width=\"");
        plan.Number(w);plan.Text("pt\" height=\"");plan.Number(h);plan.Text("pt\" viewBox=\"0 0 ");plan.Number(w);plan.Text(" ");plan.Number(h);
        plan.Text("\" overflow=\"hidden\"><defs><clipPath id=\"c");plan.Integer(clip);
        plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"");plan.Number(w);
        plan.Text("\" height=\"");plan.Number(h);plan.Text("\"/></clipPath></defs><image x=\"0\" y=\"0\" width=\"");
        // Ceil padding is clipped. Mapping the bitmap to w/h would stretch the
        // entire image and move every pixel center at nonintegral dimensions.
        plan.Number(physicalWidth);plan.Text("\" height=\"");plan.Number(physicalHeight);
        plan.Text("\" preserveAspectRatio=\"none\" clip-path=\"url(#c");plan.Integer(clip);
        plan.Text(")\" xlink:href=\"data:image/png;base64,");
        long remaining=budget.Limits.MaxOutputBytes-plan.Length;
        if(remaining<=0)throw budget.Limit("MaxOutputBytes");
        var pngSettings=new PngWriteSettings(true,remaining,budget.Limits.MaxAccountedStorageBytes,budget.Limits.MaxWork,
            budget.Limits.Deadline,PdfPngPixelMode.Rgba8,null);
        var pngBudget=new PngWriteBudget(pngSettings,0,budget.Token,budget.Operation,budget);
        var pngPlan=PngWritePlan.Create(raster.Width,raster.Height,raster.Stride,pixels.Length,settings.Dpi,pngSettings,false,pngBudget);
        if(checked(((pngPlan.OutputBytes+2)/3)*4)>remaining)throw budget.Limit("MaxOutputBytes");
        using(var destination=new SvgExportBase64Stream(plan,budget))
        using(var encoder=new PngStoredEncoder(destination,pixels,pngPlan,pngBudget))
        {
            var pending=encoder.WriteAsync(false);
            if(!pending.IsCompleted)throw new InvalidOperationException("Private raster PNG staging suspended.");
            _=pending.GetAwaiter().GetResult();destination.Complete();
        }
        plan.Text("\"/></svg>");
        int count=exclusions?.Count??0;
        budget.Reserve(1024L+192L*count);budget.Work(8L+count);
        if(Sink.DiagnosticCount>budget.Limits.MaxDiagnostics-3-count)throw budget.Limit("MaxDiagnostics");
        var entries=new PdfSvgExportReportEntry[3+count];
        entries[0]=new(PdfSvgExportReason.VisualSnapshot,default,1);
        entries[1]=new(PdfSvgExportReason.ViewerAntialiasing,default,1);
        entries[2]=new(PdfSvgExportReason.PageRasterized,default,1);
        for(int i=0;i<count;i++)
        {budget.Work(1);var entry=exclusions![i];entries[3+i]=new(PdfSvgExportReason.RequestedAppearanceExclusion,entry.Source,entry.Count);}
        var renderReport=Sink.CreateReport();budget.Check();
        return new(page,frame,settings.Dpi,plan.Length,0,0,0,0,entries,PdfSvgExportMode.RasterizedPage,raster.Width,raster.Height,renderReport);
    }
    public void Dispose()
    {if(disposed)return;disposed=true;try{Sink.Dispose();}finally{exclusions?.Dispose();exclusions=null;budget.Release(2048);}}
}
