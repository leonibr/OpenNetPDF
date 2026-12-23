namespace PdfLibrary;

internal sealed record RenderOptionsSnapshot(double Dpi,PdfRenderPageBox Box,PdfPageBox? Region,int Rotation,
    PdfRgba32 Background,PdfRenderFontBinding[] Bindings):IDisposable
{
    internal PdfOptionalContentState? OptionalContentState {get;init;}
    internal PdfRenderAppearanceMode AppearanceMode {get;init;}
    public void Dispose()
    {
        foreach(var binding in Bindings)
            if(binding is not null&&System.Runtime.InteropServices.MemoryMarshal.TryGetArray(binding.Program,out ArraySegment<byte> owned)
                &&owned.Array is { } bytes)System.Array.Clear(bytes,owned.Offset,owned.Count);
        System.Array.Clear(Bindings);
    }
    internal static PdfRenderLimits Limits(PdfRenderOptions? options)
    {
        var x=options?.Limits??new PdfRenderLimits();
        if(options is { Limits:null })throw new ArgumentException("Render limits are required.",nameof(options));
        var limits=new PdfRenderLimits {
            MaxWidth=x.MaxWidth,MaxHeight=x.MaxHeight,MaxPixels=x.MaxPixels,MaxOutputBytes=x.MaxOutputBytes,
            MaxAccountedStorageBytes=x.MaxAccountedStorageBytes,MaxDecodedBytes=x.MaxDecodedBytes,MaxWork=x.MaxWork,
            MaxCommands=x.MaxCommands,MaxPathSegments=x.MaxPathSegments,MaxGlyphs=x.MaxGlyphs,MaxGlyphPoints=x.MaxGlyphPoints,
            MaxResourceDepth=x.MaxResourceDepth,MaxGroupDepth=x.MaxGroupDepth,MaxResourceInvocations=x.MaxResourceInvocations,
            MaxFunctionEvaluations=x.MaxFunctionEvaluations,MaxDiagnostics=x.MaxDiagnostics,MaxFontProgramBytes=x.MaxFontProgramBytes,Deadline=x.Deadline
        };
        if(limits.MaxWidth<=0||limits.MaxHeight<=0||limits.MaxPixels<=0||limits.MaxOutputBytes<=0||limits.MaxAccountedStorageBytes<=0
            ||limits.MaxDecodedBytes<=0||limits.MaxWork<=0||limits.MaxCommands<=0||limits.MaxPathSegments<=0||limits.MaxGlyphs<=0
            ||limits.MaxGlyphPoints<=0||limits.MaxResourceDepth<=0||limits.MaxGroupDepth<=0||limits.MaxResourceInvocations<=0
            ||limits.MaxFunctionEvaluations<=0||limits.MaxDiagnostics<=0||limits.MaxFontProgramBytes<=0||limits.Deadline<=TimeSpan.Zero
            ||limits.Deadline==Timeout.InfiniteTimeSpan)throw new ArgumentOutOfRangeException(nameof(options));
        return limits;
    }
    internal static RenderOptionsSnapshot Create(PdfRenderOptions? options,RenderBudget budget)
    {
        options??=new();budget.Check();budget.Reserve(1024);
        double dpi=options.Dpi;int rotation=options.AdditionalRotation;var box=options.PageBox;var background=options.Background;var appearances=options.AppearanceMode;
        if(!double.IsFinite(dpi)||dpi<=0||dpi>2400||!Enum.IsDefined(box)||!Enum.IsDefined(appearances)||rotation is not(0 or 90 or 180 or 270))
            throw new ArgumentOutOfRangeException(nameof(options));
        PdfPageBox? region=null;
        if(options.Region is { } raw){region=new(raw.Left,raw.Bottom,raw.Right,raw.Top);if(!Valid(region))throw new ArgumentException("A finite positive region is required.",nameof(options));}
        var source=options.FontBindings??throw new ArgumentException("Font bindings are required.",nameof(options));
        int count=source.Count;if(count>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
        budget.Reserve(96L+8L*count);budget.Work(2L*count);var bindings=new PdfRenderFontBinding[count];
        try{for(int i=0;i<count;i++){
            budget.Work(1);var item=source[i]??throw new ArgumentException("Font bindings cannot contain null.",nameof(options));
            ArgumentNullException.ThrowIfNull(item.SourceFont);var input=item.Program;
            if(input.Length==0)throw new ArgumentException("An explicit font program is required.",nameof(options));
            for(int j=0;j<i;j++){budget.Work(1);if(ReferenceEquals(bindings[j].SourceFont,item.SourceFont))throw new ArgumentException("Duplicate source font binding.",nameof(options));}
            budget.FontProgram(input.Length);budget.Reserve(128L+input.Length);budget.Work(2L*input.Length);var bytes=new byte[input.Length];
            bindings[i]=new(item.SourceFont,bytes);
            for(int at=0;at<bytes.Length;at+=1024){int n=Math.Min(1024,bytes.Length-at);budget.Work(n);input.Span.Slice(at,n).CopyTo(bytes.AsSpan(at,n));}
        }
        return new(dpi,box,region,rotation,background,bindings){OptionalContentState=options.OptionalContentState,AppearanceMode=appearances};}
        catch{foreach(var binding in bindings)if(binding is not null&&System.Runtime.InteropServices.MemoryMarshal.TryGetArray(binding.Program,out ArraySegment<byte> owned)&&owned.Array is { } bytes)System.Array.Clear(bytes,owned.Offset,owned.Count);System.Array.Clear(bindings);throw;}
    }
    internal static bool Valid(PdfPageBox box)=>double.IsFinite(box.Left)&&double.IsFinite(box.Bottom)&&double.IsFinite(box.Right)
        &&double.IsFinite(box.Top)&&box.Right>box.Left&&box.Top>box.Bottom;
}

internal sealed record RenderFrame(int Width,int Height,int Stride,int Bytes,PdfPageBox Region,int Rotation,PdfRenderMatrix PageToDevice)
{
    internal static RenderFrame Create(PdfPageInfo page,RenderOptionsSnapshot options,RenderBudget budget)
        =>Create(page,options,budget,budget.Limits);
    internal static RenderFrame Create(PdfPageInfo page,RenderOptionsSnapshot options,IPdfRenderBudget budget,PdfRenderLimits limits,bool svgRaster=false)
    {
        budget.Check();var media=page.MediaBox;
        var selected=options.Box switch{PdfRenderPageBox.Crop=>page.CropBox??media,PdfRenderPageBox.Bleed=>page.BleedBox??page.CropBox??media,
            PdfRenderPageBox.Trim=>page.TrimBox??page.CropBox??media,PdfRenderPageBox.Art=>page.ArtBox??page.CropBox??media,_=>media};
        if(!RenderOptionsSnapshot.Valid(media)||!RenderOptionsSnapshot.Valid(selected))throw budget.Unsupported("PageGeometry");
        var region=Intersect(selected,media);if(options.Region is { } requested)region=Intersect(region,requested);
        int rotation=(page.Rotation+options.Rotation)%360;double scale=options.Dpi/72;
        double width=region.Right-region.Left,height=region.Top-region.Bottom;
        if(!double.IsFinite(width)||!double.IsFinite(height)||scale<=0||width*scale<=0||height*scale<=0)
            throw new ArgumentException("The selected render transform is not representable.","options");
        double dw=Math.Ceiling((rotation is 90 or 270?height:width)*scale),dh=Math.Ceiling((rotation is 90 or 270?width:height)*scale);
        if(!double.IsFinite(dw)||dw>limits.MaxWidth)throw budget.Limit(svgRaster?"MaxRasterWidth":"MaxWidth");
        if(!double.IsFinite(dh)||dh>limits.MaxHeight)throw budget.Limit(svgRaster?"MaxRasterHeight":"MaxHeight");
        int w=Math.Max(1,checked((int)dw)),h=Math.Max(1,checked((int)dh));long pixels=(long)w*h,bytes=pixels*4;
        if(pixels>limits.MaxPixels)throw budget.Limit(svgRaster?"MaxRasterPixels":"MaxPixels");
        if(bytes>limits.MaxOutputBytes)throw budget.Limit("MaxOutputBytes");
        if(bytes>Array.MaxLength||(long)w*4>int.MaxValue)throw budget.Limit("MaxAccountedStorageBytes");
        var matrix=rotation switch{
            0=>new PdfRenderMatrix(scale,0,0,-scale,-region.Left*scale,region.Top*scale),
            90=>new(0,scale,scale,0,-region.Bottom*scale,-region.Left*scale),
            180=>new(-scale,0,0,scale,region.Right*scale,-region.Bottom*scale),
            270=>new(0,-scale,-scale,0,region.Top*scale,region.Right*scale),_=>throw budget.Unsupported("PageRotation")};
        if(!double.IsFinite(matrix.E)||!double.IsFinite(matrix.F))throw budget.Unsupported("PageGeometry");
        budget.Reserve(256);return new(w,h,w*4,(int)bytes,region,rotation,matrix);
        static PdfPageBox Intersect(PdfPageBox a,PdfPageBox b){var result=new PdfPageBox(Math.Max(a.Left,b.Left),Math.Max(a.Bottom,b.Bottom),Math.Min(a.Right,b.Right),Math.Min(a.Top,b.Top));
            if(!RenderOptionsSnapshot.Valid(result))throw new ArgumentException("The selected page region has no positive intersection.","options");return result;}
    }
}
