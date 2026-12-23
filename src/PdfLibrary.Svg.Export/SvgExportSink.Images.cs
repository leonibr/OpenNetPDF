namespace PdfLibrary;

internal sealed partial class SvgExportSink
{
    private int imageResources;
    private long normalizedImagePixels;

    public void Image(PdfRenderImagePlane image,PdfRenderMatrix imageToPage,PdfRenderSource source)
    {
        Active();if(frame is null)throw new InvalidOperationException("An SVG image requires a page frame.");
        if(image.IsStencil&&fill is { } paint&&(paint.Tiling is not null||paint.Shading is not null))
        {PaintServerStencil(image,imageToPage,paint,source);return;}
        if(patternDepth>0&&(image.Mask is not null||!image.ColorKey.IsEmpty||image.IsStencil&&image.Interpolate))
            throw budget.Unsupported("SvgPaintServerProfile",source);
        ValidateComposite(composite,true,false,source);
        var sampler=new PdfRenderImageSampler(budget,colors!,source);sampler.Validate(image);
        Validate(imageToPage,source);
        // PNG rows are top-down. Its unit image must first reverse PDF's image
        // y-axis, then use the actual invocation and selected page-frame matrix.
        var placement=new PdfRenderMatrix(1,0,0,-1,0,1).Then(imageToPage).Then(frame.PageToSvg);
        Validate(placement,source);budget.Work(16);
        if(Finite(placement.A*placement.D-placement.B*placement.C,source)==0)
            throw budget.Unsupported("SingularRenderImageTransform",source);
        long count=(long)image.Width*image.Height;
        long byteCount=checked(count*4);
        if(byteCount>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
        int stride=checked(image.Width*4);
        var stencil=image.IsStencil?StencilColor(source):default;
        long storage=checked(1024+byteCount);
        budget.Reserve(storage);byte[]? rgba=null;
        try
        {
            budget.Work(checked(2*byteCount)); // Actual allocation and failure-safe eventual clearing.
            rgba=new byte[(int)byteCount];
            var matte=image.Mask is { } mask&&!mask.Matte.IsEmpty?mask:null;
            var space=image.ColorSpace?.Kind==PdfRenderColorSpaceKind.Indexed?image.ColorSpace.Base:image.ColorSpace;
            if(!image.IsStencil&&(space is null||space.Components is <1 or >16))throw budget.Unsupported("I47-image-color-space",source);
            Span<double> components=stackalloc double[16];
            for(int y=0;y<image.Height;y++)
            {
                budget.Check();
                for(int x=0;x<image.Width;x++)
                {
                    budget.Work(24);
                    var native=sampler.ImageTexel(image,x,y,matte);
                    double alpha=native.Opacity;
                    PdfRenderColor color;
                    if(image.IsStencil)
                    {color=stencil;alpha*=1-Math.Clamp(native.First,0,1);}
                    else
                    {
                        if(image.Mask is { } imageMask)
                        {
                            double u=(x+.5)/image.Width,v=1-(y+.5)/image.Height;
                            double coefficient=Math.Clamp(sampler.SamplePlane(imageMask,u,v).First,0,1);
                            if(imageMask.IsStencil)coefficient=1-coefficient;
                            alpha*=coefficient;
                        }
                        if(alpha==0)color=default;
                        else
                        {
                            for(int i=0;i<space!.Components;i++){budget.Work(1);components[i]=native.Values[i];}
                            color=colors!.Convert(space,components[..space.Components],image.RenderingIntent??intent,image.Source);
                        }
                    }
                    alpha=color.NoPaint?0:Finite(alpha*color.A,source);
                    int at=y*stride+x*4;
                    if(alpha!=0)
                    {rgba[at]=Channel(color.R);rgba[at+1]=Channel(color.G);rgba[at+2]=Channel(color.B);rgba[at+3]=Channel(alpha);}
                }
            }
            bool opacity=BeginObject(true,false,source);
            WriteImage(rgba,image,placement,source);EndObject(opacity);
            imageResources++;normalizedImagePixels=checked(normalizedImagePixels+count);
            Notice(PdfSvgExportReason.ImageSamplesNormalized,source);
            Notice(PdfSvgExportReason.ImageSamplingViewerDependent,source);
            if(image.IsStencil||image.Mask is not null||!image.ColorKey.IsEmpty)Notice(PdfSvgExportReason.ImageMaskBaked,source);
            if(image.Mask is { } different&&(different.Width!=image.Width||different.Height!=image.Height))
                Notice(PdfSvgExportReason.ImageMaskResampled,source);
        }
        finally
        {
            if(rgba is not null)Array.Clear(rgba);
            budget.Release(storage);
        }
        byte Channel(double value)
        {budget.Work(8);return (byte)Math.Floor(Math.Clamp(Finite(value,source),0,1)*255+.5);}
    }

    private PdfRenderColor StencilColor(PdfRenderSource source)
    {
        if(fill is not { } selected)throw budget.Unsupported("SvgMissingColor",source);
        if(selected.Space.Kind==PdfRenderColorSpaceKind.Pattern||selected.Shading is not null||selected.Tiling is not null)
            throw budget.Unsupported("SvgPaintServerProfile",source);
        return colors!.Convert(selected.Space,selected.Components.Span,intent,selected.Source);
    }

    private void WriteImage(byte[] rgba,PdfRenderImagePlane image,PdfRenderMatrix placement,PdfRenderSource source)
    {
        long remaining=budget.Limits.MaxOutputBytes-plan.Length;
        if(remaining<=0)throw budget.Limit("MaxOutputBytes");
        var settings=new PngWriteSettings(true,remaining,budget.Limits.MaxAccountedStorageBytes,budget.Limits.MaxWork,
            budget.Limits.Deadline,PdfPngPixelMode.Rgba8,null);
        var pngBudget=new PngWriteBudget(settings,0,budget.Token,budget.Operation,budget);
        var pngPlan=PngWritePlan.Create(image.Width,image.Height,checked(image.Width*4),rgba.Length,this.settings.Dpi,settings,false,pngBudget);
        long encoded=checked(((pngPlan.OutputBytes+2)/3)*4);
        if(encoded>remaining)throw budget.Limit("MaxOutputBytes");
        int identity=budget.Resource();Element();Element();
        plan.Text("<g");ClipAttribute(clip);plan.Text("><image id=\"i");plan.Integer(identity);
        plan.Text("\" x=\"0\" y=\"0\" width=\"1\" height=\"1\" preserveAspectRatio=\"none\" transform=\"matrix(");
        plan.Number(placement.A);plan.Text(" ");plan.Number(placement.B);plan.Text(" ");plan.Number(placement.C);plan.Text(" ");
        plan.Number(placement.D);plan.Text(" ");plan.Number(placement.E);plan.Text(" ");plan.Number(placement.F);
        plan.Text(")\" image-rendering=\"");plan.Text(image.Interpolate?"optimizeQuality":"optimizeSpeed");
        plan.Text("\" xlink:href=\"data:image/png;base64,");
        using(var destination=new SvgExportBase64Stream(plan,budget))
        using(var encoder=new PngStoredEncoder(destination,rgba,pngPlan,pngBudget))
        {
            // This synchronous callback does CPU-only encoding into our private
            // staged XML. The public async writer still awaits actual source and
            // final caller-destination I/O under the one outer operation.
            var pending=encoder.WriteAsync(false);
            if(!pending.IsCompleted)throw new InvalidOperationException("Private PNG staging suspended.");
            _=pending.GetAwaiter().GetResult();destination.Complete();
        }
        plan.Text("\"/></g>");
    }
}
