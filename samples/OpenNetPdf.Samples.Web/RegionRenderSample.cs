namespace OpenNetPdf.Samples.Web;

internal static partial class RegionRenderSample
{
    internal const string Status="Implemented — verification deferred";
    internal static readonly string[] Recipes=["box-media","box-crop","box-bleed","box-trim","box-art",
        "rotate-90","rotate-180","rotate-270","source-rotate-90","source-rotate-180","source-rotate-270","combined-rotation",
        "region-narrow","region-intersected","region-full","thumbnail-landscape","thumbnail-portrait","thumbnail-one-pixel",
        "thumbnail-rotated","thumbnail-narrow","paths","text","image","codec-fax","codec-jbig2","codec-jpx","codec-progressive",
        "inline","calculator","shading","mesh","tiling","transparency","layers-default","layers-override","appearances",
        "appearances-content-only","thumbnail-appearances","thumbnail-tiling","thumbnail-text"];
    internal static readonly string[] Controls=["outside-region","empty-region","nonfinite-region","invalid-dpi","invalid-rotation",
        "width-cap","pixels-cap","output-cap","work-cap","pre-cancel"];
    private const int SourceLimit=4194304;

    private static PdfOpenOptions OpenOptions()=>new(){
        LeaveOpen=true,MaxInputBytes=SourceLimit,MaxScratchBytes=SourceLimit,ScratchFactory=new ScratchFactory(),AsyncScratchFactory=new ScratchFactory(),
        MaxPages=8,MaxIndirectObjects=8192,MaxTokenBytes=65536,MaxCollectionEntries=32768,MaxDirectNesting=48,MaxReferenceTraversalDepth=48,
        MaxContentOperatorsPerPage=131072,MaxContentBytesPerStream=SourceLimit,MaxLifetimeContentBytes=33554432,
        MaxAnnotationsPerPage=64,MaxAnnotationNodes=131072,MaxAnnotationPoints=262144,MaxAnnotationAppearanceBytes=SourceLimit,
        MaxAnnotationTextBytes=262144,MaxAnnotationDepth=48,MaxOptionalContentGroups=16,MaxOptionalContentMemberships=32,
        MaxOptionalContentConfigurations=8,MaxOptionalContentNodes=4096,MaxOptionalContentDepth=16,MaxOptionalContentTextBytes=32768,
        MaxCalculatorProgramBytes=65536,MaxCalculatorInstructions=65536,MaxCalculatorStack=256,MaxCalculatorDepth=64,
        MaxPatterns=64,MaxShadings=64,MaxFunctions=128,MaxPatternDepth=24,MaxPatternInvocations=65536,MaxPatternDataBytes=SourceLimit,
        MaxTransparencyStates=128,MaxTransparencyGroups=64,MaxSoftMasks=32,MaxTransparencyDepth=16,MaxTransparencyInvocations=8192,
        MaxImageResources=32,MaxImageDimension=2048,MaxImagePixels=4194304,MaxImageEncodedBytes=SourceLimit,MaxImageDecodedBytes=33554432,
        MaxAccountedStorageBytes=134217728,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)
    };

    private static PdfRenderOptions Options(string recipe,PdfPageInfo info,PdfOptionalContentState? state,string? control=null)
    {
        var box=recipe switch{"box-media"=>PdfRenderPageBox.Media,"box-bleed"=>PdfRenderPageBox.Bleed,
            "box-trim"=>PdfRenderPageBox.Trim,"box-art"=>PdfRenderPageBox.Art,_=>PdfRenderPageBox.Crop};
        int rotation=recipe switch{"rotate-90" or "thumbnail-rotated"=>90,"rotate-180"=>180,"rotate-270" or "combined-rotation"=>270,_=>0};
        bool thumbnail=recipe.StartsWith("thumbnail-",StringComparison.Ordinal);
        PdfPageBox? region=recipe switch{
            "region-narrow" or "thumbnail-narrow"=>new(100,60,101,160),"region-intersected"=>new(-50,80,100,500),
            "region-full"=>new(30,40,230,180),
            "transparency"=>new(30,420,300,610),
            "paths" or "text" or "image" or "codec-fax" or "codec-jbig2" or "codec-jpx" or "codec-progressive" or "inline"
                or "calculator" or "shading" or "mesh" or "tiling" or "layers-default" or "layers-override"
                or "appearances" or "appearances-content-only"=>new(20,20,180,140),_=>null};
        int boundWidth=recipe=="thumbnail-portrait"?64:recipe=="thumbnail-one-pixel"?1:128;
        int boundHeight=recipe=="thumbnail-portrait"?128:recipe=="thumbnail-one-pixel"?1:96;
        double dpi=thumbnail?FitDpi(info,box,region,rotation,boundWidth,boundHeight):36;
        if(control=="outside-region")region=new(500,500,600,600);
        if(control=="empty-region")region=new(50,50,50,80);
        if(control=="nonfinite-region")region=new(double.NaN,50,100,80);
        if(control=="invalid-dpi")dpi=0;
        if(control=="invalid-rotation")rotation=45;
        return new(){Dpi=dpi,PageBox=box,Region=region,AdditionalRotation=rotation,OptionalContentState=state,
            AppearanceMode=recipe=="appearances-content-only"?PdfRenderAppearanceMode.ContentOnly:PdfRenderAppearanceMode.IncludeVisible,
            Limits=new(){MaxWidth=control=="width-cap"?1:thumbnail?boundWidth:512,MaxHeight=thumbnail?boundHeight:512,
                MaxPixels=control=="pixels-cap"?1:262144,MaxOutputBytes=control=="output-cap"?1:1048576,
                MaxAccountedStorageBytes=134217728,MaxDecodedBytes=33554432,MaxWork=control=="work-cap"?1:300000000,
                MaxCommands=262144,MaxPathSegments=524288,MaxGlyphs=16384,MaxGlyphPoints=1048576,MaxFontProgramBytes=4194304,
                MaxResourceDepth=48,MaxGroupDepth=16,MaxResourceInvocations=1000000,MaxFunctionEvaluations=1000000,
                MaxDiagnostics=128,Deadline=TimeSpan.FromSeconds(60)}};
    }

    // A sample-only DPI choice, not a second rasterizer or image resampler.
    // Half a pixel of headroom accommodates the public renderer's ceiling.
    private static double FitDpi(PdfPageInfo page,PdfRenderPageBox box,PdfPageBox? region,int additional,int width,int height)
    {
        if(width<=0||height<=0)throw new ArgumentOutOfRangeException(nameof(width));
        var media=page.MediaBox;var bounds=box switch{PdfRenderPageBox.Media=>media,
            PdfRenderPageBox.Bleed=>page.BleedBox??page.CropBox??media,PdfRenderPageBox.Trim=>page.TrimBox??page.CropBox??media,
            PdfRenderPageBox.Art=>page.ArtBox??page.CropBox??media,_=>page.CropBox??media};
        bounds=Intersect(bounds,media);if(region is not null)bounds=Intersect(bounds,region);
        double w=bounds.Right-bounds.Left,h=bounds.Top-bounds.Bottom;
        if((page.Rotation+additional)%360 is 90 or 270)(w,h)=(h,w);
        double dpi=Math.Min(2400,72*Math.Min((width-.5)/w,(height-.5)/h));
        if(!double.IsFinite(dpi)||dpi<=0)throw new ArgumentException("The fixed thumbnail geometry is not representable.",nameof(page));
        return dpi;
        static PdfPageBox Intersect(PdfPageBox a,PdfPageBox b)
        {var r=new PdfPageBox(Math.Max(a.Left,b.Left),Math.Max(a.Bottom,b.Bottom),Math.Min(a.Right,b.Right),Math.Min(a.Top,b.Top));
            if(!double.IsFinite(r.Left)||!double.IsFinite(r.Bottom)||!double.IsFinite(r.Right)||!double.IsFinite(r.Top)||r.Right<=r.Left||r.Top<=r.Bottom)
                throw new ArgumentException("The fixed thumbnail region is empty.",nameof(page));return r;}
    }

    internal static async Task<RasterPathsSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        var input=new RegionInput(await Source(recipe,asynchronous,token).ConfigureAwait(false),asynchronous);
        PdfDocument? document=null;PdfRenderedPage? pixels=null;Exception? primary=null;PdfPageInfo? info=null;PdfRenderOptions? options=null;
        try
        {
            try
            {
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                info=document.GetPageInfo(0,token);PdfOptionalContentState? state=null;
                if(recipe=="layers-override")
                {
                    var graph=asynchronous?await document.GetOptionalContentAsync(token).ConfigureAwait(false):document.GetOptionalContent(token);
                    state=graph.Evaluate(new(){Event=PdfOptionalContentEvent.View,Mode=PdfOptionalContentEvaluationMode.Initial,
                        Overrides=[new(graph.Groups[1].Id,true)],MaxWork=100000,MaxAccountedStorageBytes=1048576,Deadline=TimeSpan.FromSeconds(30)},token);
                }
                options=Options(recipe,info,state);
                pixels=asynchronous?await PdfRasterizer.RenderAsync(document,0,options,token).ConfigureAwait(false):PdfRasterizer.Render(document,0,options,token);
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();return new(pixels,new{status=Status,recipe,asynchronous,
                requestedBox=options!.PageBox.ToString(),requestedRegion=options.Region,requestedRotation=options.AdditionalRotation,
                sourceGeometry=info,pixels.Width,pixels.Height,pixels.Stride,pixels.Dpi,pixels.EffectiveRegion,pixels.EffectiveRotation,pixels.Report,
                format=pixels.Format.ToString(),sourceClosed=input.Closed,thumbnail=recipe.StartsWith("thumbnail-",StringComparison.Ordinal)
                    ?new{maxWidth=options.Limits.MaxWidth,maxHeight=options.Limits.MaxHeight,marginPixels=.5,dpiCeiling=2400}:null,
                qualification="Actual public Render/RenderAsync over original fixed sources. One scalar DPI preserves aspect ratio; thumbnail fitting may underfill and is not maximal-fill or resampling. Source closes before owned rows. Source generation, pixels, quotas, ownership and performance have not been checked."});
        }
        catch{pixels?.Dispose();throw;}
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        var input=new RegionInput(await Source("box-crop",asynchronous,token).ConfigureAwait(false),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        using var cancelled=new CancellationTokenSource();if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;string operation=asynchronous?"RenderAsync":"Render";
        string? limit=control switch{"width-cap"=>"MaxWidth","pixels-cap"=>"MaxPixels","output-cap"=>"MaxOutputBytes","work-cap"=>"MaxWork",_=>null};
        try
        {
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
            var options=Options("box-crop",document.GetPageInfo(0,token),null,control);
            try{using var result=asynchronous?await PdfRasterizer.RenderAsync(document,0,options,attempt).ConfigureAwait(false):PdfRasterizer.Render(document,0,options,attempt);}
            catch(PdfException error)when(limit is not null&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.Operation==operation&&error.LimitName==limit)
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.LimitName};}
            catch(ArgumentOutOfRangeException error)when((control is "invalid-dpi" or "invalid-rotation")&&error.ParamName=="options")
            {diagnostic=new{code="ArgumentOutOfRange",error.ParamName,operation};}
            catch(ArgumentException error)when(error is not ArgumentOutOfRangeException&&(control is "outside-region" or "empty-region" or "nonfinite-region")&&error.ParamName=="options")
            {diagnostic=new{code="ArgumentException",error.ParamName,operation};}
            catch(OperationCanceledException error)when(control=="pre-cancel"&&error.CancellationToken==attempt)
            {diagnostic=new{code="OperationCanceled",operation,originalToken=true};}
            if(diagnostic is null)throw new InvalidOperationException("The fixed region refusal did not occur.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();return new{status=Status,control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Valid source acquisition precedes narrow rendering catches. No automatic region repair, stretching or fallback. No consumer has run."};
    }
}
