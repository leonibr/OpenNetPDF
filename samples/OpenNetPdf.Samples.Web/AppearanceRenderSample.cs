namespace OpenNetPdf.Samples.Web;

internal static partial class AppearanceRenderSample
{
    internal const string Status="Implemented — verification deferred";
    internal static string StatusFor(string recipe)=>Status;
    internal static readonly string[] Recipes;
    internal static readonly string[] Controls;
    static AppearanceRenderSample(){Recipes=[..NativeRecipes,..AuthoredRecipes];Controls=[..NativeControls,"pixels-cap","work-cap","pre-cancel"];}
    private const int SourceLimit=4194304;
    private static PdfOpenOptions OpenOptions()=>new(){
        LeaveOpen=true,MaxInputBytes=SourceLimit,MaxScratchBytes=SourceLimit,
        ScratchFactory=new BoundedScratch(),AsyncScratchFactory=new BoundedScratch(),
        MaxPages=4,MaxIndirectObjects=8192,MaxTokenBytes=65536,MaxCollectionEntries=32768,
        MaxDirectNesting=48,MaxReferenceTraversalDepth=48,MaxContentOperatorsPerPage=65536,
        MaxContentBytesPerStream=SourceLimit,MaxLifetimeContentBytes=16777216,
        MaxAnnotationsPerPage=64,MaxAnnotationNodes=131072,MaxAnnotationPoints=65536,
        MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=SourceLimit,MaxAnnotationDepth=48,
        MaxOptionalContentGroups=8,MaxOptionalContentMemberships=16,MaxOptionalContentConfigurations=4,
        MaxOptionalContentNodes=2048,MaxOptionalContentDepth=16,MaxOptionalContentTextBytes=32768,
        MaxPatterns=16,MaxPatternDepth=16,MaxPatternDataBytes=SourceLimit,MaxPatternInvocations=16384,
        MaxTransparencyStates=64,MaxTransparencyGroups=32,MaxSoftMasks=16,
        MaxTransparencyDepth=16,MaxTransparencyInvocations=4096,
        MaxImageResources=16,MaxImageDimension=1024,MaxImagePixels=1048576,
        MaxImageEncodedBytes=SourceLimit,MaxImageDecodedBytes=16777216,
        MaxAccountedStorageBytes=134217728,MaxWorkPerOperation=300000000,
        MaxLifetimeWork=1000000000,Deadline=TimeSpan.FromSeconds(60)
    };
    private static PdfRenderOptions RenderOptions(string recipe,string? control=null)=>new(){
        Dpi=recipe=="native-nozoom"?37:18,
        AdditionalRotation=recipe=="native-additional-rotation"?90:0,
        AppearanceMode=recipe.StartsWith("native-content-only",StringComparison.Ordinal)?PdfRenderAppearanceMode.ContentOnly:PdfRenderAppearanceMode.IncludeVisible,
        Limits=new(){MaxWidth=512,MaxHeight=512,MaxPixels=control=="pixels-cap"?1:262144,
            MaxOutputBytes=1048576,MaxAccountedStorageBytes=134217728,MaxDecodedBytes=16777216,
            MaxWork=control=="work-cap"?1:300000000,MaxCommands=131072,MaxPathSegments=262144,
            MaxGlyphs=4096,MaxGlyphPoints=262144,MaxFontProgramBytes=4194304,
            MaxResourceDepth=48,MaxGroupDepth=16,MaxResourceInvocations=1000000,
            MaxFunctionEvaluations=1000000,MaxDiagnostics=128,Deadline=TimeSpan.FromSeconds(60)}
    };
    internal static async Task<RasterPathsSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        var input=new AppearanceInput(await Source(recipe,asynchronous,token).ConfigureAwait(false),asynchronous);
        PdfDocument? document=null;PdfRenderedPage? pixels=null;Exception? primary=null;
        var options=RenderOptions(recipe);
        try{
            try{
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                pixels=asynchronous?await PdfRasterizer.RenderAsync(document,0,options,token).ConfigureAwait(false):PdfRasterizer.Render(document,0,options,token);
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();
            return new(pixels,new{status=Status,recipe,asynchronous,pixels.Width,pixels.Height,pixels.Stride,pixels.Dpi,
                pixels.EffectiveRegion,pixels.EffectiveRotation,pixels.SourcePageIndex,pixels.Report,
                appearanceMode=options.AppearanceMode.ToString(),sourceClosed=input.Closed,
                qualification="Actual selected normal APs in Annots order after page content; exact state, native flags, mapping and original program/resources. Widget values and annotation icon/style metadata do not replace artwork. ContentOnly is explicit, never a fallback. Original native and existing author/fill sources are unexecuted teaching cases, not pixel oracles. Source closes before owned row access; no checks ran."});
        }
        catch{pixels?.Dispose();throw;}
    }
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;token.ThrowIfCancellationRequested();
        bool appearance=Array.IndexOf(NativeControls,control)>=0;
        string recipe=appearance?control:"native-normal";
        var input=new AppearanceInput(await Source(recipe,asynchronous,token).ConfigureAwait(false),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        using var cancelled=new CancellationTokenSource();if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;
        string operation=asynchronous?"RenderAsync":"Render";
        string? limit=control=="pixels-cap"?"MaxPixels":control=="work-cap"?"MaxWork":null;
        try{
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
            try{using var page=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(recipe,control),attempt).ConfigureAwait(false):PdfRasterizer.Render(document,0,RenderOptions(recipe,control),attempt);}
            catch(PdfException error) when(error.Operation==operation&&(
                appearance&&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-040"&&(error.Data["PdfLibrary.RenderReason"] as string)=="I48-appearance-required"
                ||limit is not null&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.LimitName==limit))
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.LimitName,reason=error.Data["PdfLibrary.RenderReason"] as string};}
            catch(OperationCanceledException error) when(control=="pre-cancel"&&error.CancellationToken==attempt)
            {diagnostic=new{code="OperationCanceled",operation,originalToken=true};}
            if(diagnostic is null)throw new InvalidOperationException("The fixed appearance refusal did not occur.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=Status,control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Valid source acquisition precedes the narrow render catch. Missing AP/state/default-border artwork never triggers automatic ContentOnly or invented appearance generation. Source/render/ownership/quota verification remains deferred."};
    }
}
