namespace OpenNetPdf.Samples.Web;

internal static partial class LayerRenderSample
{
    internal const string Status="Implemented — verification deferred";
    internal static string StatusFor(string recipe)=>Status;
    internal static readonly string[] Controls;
    static LayerRenderSample(){Controls=["pixels-cap","work-cap","pre-cancel","foreign-state","non-view-state",..SourceControls];}
    private const int SourceLimit=65536;
    private static PdfOpenOptions OpenOptions()=>new(){
        LeaveOpen=true,MaxInputBytes=SourceLimit,MaxScratchBytes=SourceLimit,
        ScratchFactory=new BoundedScratch(),AsyncScratchFactory=new BoundedScratch(),
        MaxPages=1,MaxIndirectObjects=64,MaxTokenBytes=8192,MaxCollectionEntries=256,
        MaxDirectNesting=16,MaxReferenceTraversalDepth=16,MaxContentOperatorsPerPage=1024,
        MaxContentBytesPerStream=65536,MaxLifetimeContentBytes=1048576,
        MaxOptionalContentGroups=8,MaxOptionalContentMemberships=16,
        MaxOptionalContentConfigurations=4,MaxOptionalContentNodes=1024,
        MaxOptionalContentDepth=16,MaxOptionalContentTextBytes=16384,
        MaxPatterns=4,MaxPatternDepth=8,MaxPatternDataBytes=65536,MaxPatternInvocations=4096,
        MaxTransparencyGroups=4,MaxTransparencyDepth=8,MaxTransparencyInvocations=256,
        MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=100000000,
        MaxLifetimeWork=300000000,Deadline=TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(PdfOptionalContentState? state,string? control=null)=>new(){
        Dpi=18,OptionalContentState=state,Limits=new(){
            MaxWidth=512,MaxHeight=512,MaxPixels=control=="pixels-cap"?1:262144,
            MaxOutputBytes=1048576,MaxAccountedStorageBytes=67108864,MaxDecodedBytes=1048576,
            MaxWork=control=="work-cap"?1:100000000,MaxCommands=65536,MaxPathSegments=65536,
            MaxGlyphs=64,MaxGlyphPoints=65536,MaxFontProgramBytes=65536,MaxResourceDepth=16,MaxGroupDepth=8,
            MaxResourceInvocations=100000,MaxFunctionEvaluations=1024,MaxDiagnostics=32,
            Deadline=TimeSpan.FromSeconds(30)
        }
    };

    private static async Task<PdfOptionalContent> Graph(PdfDocument document,bool asynchronous,CancellationToken token)
        =>asynchronous?await document.GetOptionalContentAsync(token).ConfigureAwait(false):document.GetOptionalContent(token);

    private static async Task<PdfOptionalContentState?> SelectState(PdfDocument document,string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe is not ("override-on" or "override-off" or "alternate" or "usage-view"))return null;
        var graph=await Graph(document,asynchronous,token).ConfigureAwait(false);
        var overrides=recipe is "override-on" or "override-off"
            ?new[]{new PdfOptionalContentOverride(graph.Groups[recipe=="override-on"?1:0].Id,recipe=="override-on")}
            :Array.Empty<PdfOptionalContentOverride>();
        return graph.Evaluate(new PdfOptionalContentEvaluationOptions{
            ConfigurationId=recipe=="alternate"?graph.Configurations[0].Id:null,
            Event=PdfOptionalContentEvent.View,
            Mode=recipe=="usage-view"?PdfOptionalContentEvaluationMode.Interactive:PdfOptionalContentEvaluationMode.Initial,
            Overrides=overrides,MaxWork=100000,MaxAccountedStorageBytes=1048576,
            Deadline=TimeSpan.FromSeconds(30)
        },token);
    }

    internal static async Task<RasterPathsSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;
        var input=new LayerInput(Source(recipe,token),asynchronous);
        PdfDocument? document=null;PdfRenderedPage? pixels=null;Exception? primary=null;
        PdfOptionalContentState? state=null;
        try{
            try{
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                    :PdfDocument.Open(input,OpenOptions(),token);
                state=await SelectState(document,recipe,asynchronous,token).ConfigureAwait(false);
                pixels=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(state),token).ConfigureAwait(false)
                    :PdfRasterizer.Render(document,0,RenderOptions(state),token);
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();
            return new(pixels,new{
                status=Status,recipe,asynchronous,pixels.Width,pixels.Height,pixels.Stride,pixels.Dpi,
                pixels.SourcePageIndex,pixels.EffectiveRegion,pixels.EffectiveRotation,pixels.Report,
                format=pixels.Format.ToString(),sourceClosed=input.Closed,
                state=state is null?null:new{state.ConfigurationId,mode=state.Mode.ToString(),@event=state.Event.ToString(),state.GroupStates},
                qualification="Original fixed optional-content sources; null state requests the document default Initial/View. Explicit states come from this live document's I37 evaluator. Hidden content retains structural/resource validation and graphics/text/path state. Source closes before owned row access. Layer hiding is not redaction; no source, render or checks have run."
            });
        }
        catch{pixels?.Dispose();throw;}
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(Array.IndexOf(SourceControls,control)>=0)return await SourceControl(control,asynchronous,token).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;token.ThrowIfCancellationRequested();
        var input=new LayerInput(Source("default-on",token),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        using var cancelled=new CancellationTokenSource();
        if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;
        string operation=asynchronous?"RenderAsync":"Render";
        string? limit=control=="pixels-cap"?"MaxPixels":control=="work-cap"?"MaxWork":null;
        try{
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                :PdfDocument.Open(input,OpenOptions(),token);
            PdfOptionalContentState? state=null;
            if(control=="foreign-state")state=LayerAuthoringSample.Graph().Evaluate(cancellationToken:token);
            else if(control=="non-view-state"){
                var graph=await Graph(document,asynchronous,token).ConfigureAwait(false);
                state=graph.Evaluate(new PdfOptionalContentEvaluationOptions{Event=PdfOptionalContentEvent.Print},token);
            }
            try{
                using var page=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(state,control),attempt).ConfigureAwait(false)
                    :PdfRasterizer.Render(document,0,RenderOptions(state,control),attempt);
            }
            catch(PdfException error) when(limit is not null&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.Operation==operation&&error.LimitName==limit)
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.LimitName};}
            catch(OperationCanceledException error) when(control=="pre-cancel"&&error.CancellationToken==attempt)
            {diagnostic=new{code="OperationCanceled",operation,originalToken=true};}
            catch(ArgumentException error) when((control is "foreign-state" or "non-view-state")&&error.ParamName=="options")
            {diagnostic=new{code="ArgumentException",operation,error.ParamName};}
            if(diagnostic is null)throw new InvalidOperationException("The fixed rendering refusal did not occur.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=Status,control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Fixed owner/event/quota/cancellation observation. Valid source acquisition is outside the narrow render catch; unrelated failures propagate. Verification remains deferred."};
    }
}
