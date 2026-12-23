namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private int renderingPage=-1;
    private bool renderingCurrent;
    private bool renderingPageFrameSaved;
    private int renderingPageRotation;
    private long renderingCommandCount;
    private IPdfPageExecutionSink? renderingSink;
    private IPdfRenderBudget? renderingBudget;
    private PdfRenderFontProgramBinding[] renderingBindings=[];
    private PdfRenderPoint renderingCurrentPoint,renderingSubpathStart;
    private sealed record RenderingState(PdfRenderStrokeStyle Line,PdfRenderColorSpace? FillSpace,PdfRenderColorSpace? StrokeSpace,
        RenderingPatternPaint? FillPattern=null,RenderingPatternPaint? StrokePattern=null,
        PdfRenderColorSelection? FillSelection=null,PdfRenderColorSelection? StrokeSelection=null,
        RenderingDeferredPattern? DeferredFill=null,RenderingDeferredPattern? DeferredStroke=null);
    private RenderingState renderingState=new(new(1,0,0,10,ReadOnlyMemory<double>.Empty,0),null,null);
    private PdfRenderStrokeStyle renderingInitialLine=new(1,0,0,10,ReadOnlyMemory<double>.Empty,0);
    private readonly List<RenderingState> renderingGraphics=new();
    private bool RenderingObserving=>renderingCurrent&&currentTransparencyResource is null;
    private bool StructuralRenderingResourceAdmission=>structuralSourceAdmission
        &&annotationGeometryObserver is null&&annotationCommandObserver is null&&formAppearanceContext is null
        &&!extractCurrentPage&&!importCurrentPage&&!AssetObserving;
    private bool SourceTextClippingAdmitted=>RenderingObserving||StructuralRenderingResourceAdmission;
    internal void SelectRenderingPage(int page,IPdfPageExecutionSink sink,IPdfRenderBudget limits,PdfRenderFontProgramBinding[] bindings)
    {renderingPage=page;renderingSink=sink;renderingBudget=limits;renderingBindings=bindings;budget.Storage(1024);}
    internal void ClearRendering()
    {
        ClearRenderingOptionalContent();
        ClearRenderingAppearances();
        renderingForms=null;renderingMaskIdentity=0;renderingRootGroup=null;renderingRootEntered=false;renderingShadings=null;renderingShadingCount=0;renderingInitialMatrix=TextMatrix.Identity;renderingInitialTransparency=SourceTransparency.Initial;ClearRenderingFonts();ClearRenderingColors();renderingGraphics.Clear();renderingSink=null;renderingBudget=null;renderingCurrent=false;renderingBindings=[];renderingImagePending=false;
        renderingState=new(new(1,0,0,10,ReadOnlyMemory<double>.Empty,0),null,null);
        renderingInitialLine=renderingState.Line;
        renderingCommandCount=0;
    }
    private void RenderingBeginPage(int page,PdfPageGeometry geometry,Dictionary? resources,Value? group)
    {
        if(renderingCurrent)FinishRenderingExecution();renderingCurrent=page==renderingPage;if(!renderingCurrent)return;
        renderingBudget!.Check();renderingRootGroup=group;renderingRootBox=new((double)geometry.MediaBox.Left,(double)geometry.MediaBox.Bottom,(double)geometry.MediaBox.Right,(double)geometry.MediaBox.Top);
        renderingPageRotation=geometry.Rotation;
        renderingInitialColors=true;
        renderingInitialMatrix=TextMatrix.Identity;renderingInitialTransparency=SourceTransparency.Initial;
        budget.Storage(256);renderingState=new(new(1,0,0,10,ReadOnlyMemory<double>.Empty,0),null,null);renderingGraphics.Clear();
        renderingInitialLine=renderingState.Line;
        renderingCommandCount=0;
        renderingSink!.BeginPage(new(page,geometry.MediaBox){CropBox=geometry.ExplicitCropBox,Rotation=geometry.Rotation,
            BleedBox=geometry.ExplicitBleedBox,TrimBox=geometry.ExplicitTrimBox,ArtBox=geometry.ExplicitArtBox});
        renderingSink.Save(new());renderingPageFrameSaved=true;
    }
    private bool RenderingOperatorRequiresSeek(string name)=>renderingInitialColors||name is "gs" or "g" or "G" or "rg" or "RG" or "k" or "K" or "cs" or "CS" or "scn" or "SCN" or "sh"||RenderingPaintOperator(name);
    private PdfRenderSource RenderingSource(Reference? reference,long origin)=>new(reference?.Object,reference?.Generation,origin);
    private void RenderingCompatibility(string name,long origin)
    {if(RenderingObserving&&!RecognizedContentOperator(name))throw renderingBudget!.Unsupported("I47-content-operator",new(Offset:origin));}

    // Called by the existing sync/async interpreter after numeric decoding.
    // PDF resource interpretation remains in Core; this is a typed execution
    // feed, not a second syntax parser or retained scene representation.
    private async ValueTask RenderingOperator(string name,Value?[] operands,int count,TextMatrix ctm,
        SourceTransparency transparency,Dictionary? resources,Reference? reference,long origin,bool asynchronous)
    {
        if(!RenderingObserving)return;
        var b=renderingBudget!;var sink=renderingSink!;var source=RenderingSource(reference,origin);DebitRenderingCommand(origin);b.Work(1);
        if(name is "w" or "J" or "j" or "M" or "d")ValidateSourceLineOperator(name,operands,count,origin);
        double N(int i){if((uint)i>=(uint)count||operands[i] is not Number number)throw budget.Malformed(origin);return number.Real;}
        PdfRenderPoint P(int i)=>new(N(i),N(i+1));
        void Line(PdfRenderStrokeStyle style){budget.Storage(128);renderingState=renderingState with{Line=style};sink.LineStyle(style,source);}
        void Color(bool stroke,PdfRenderColorSpace space,bool initial=false)
        {
            var selection=RenderingSelection(space,initial?null:operands,count,source);
            RenderingColorStorage(128);
            renderingState=stroke?renderingState with{StrokeSelection=selection,DeferredStroke=null}:renderingState with{FillSelection=selection,DeferredFill=null};
        }
        if(renderingInitialColors)
        {
            await RenderingEnterRoot(asynchronous,origin).ConfigureAwait(false);
            var initial=await DeviceSpace("DeviceGray").ConfigureAwait(false);
            renderingState=renderingState with{FillSpace=initial,StrokeSpace=initial};
            Color(false,initial,true);Color(true,initial,true);renderingInitialColors=false;
        }
        bool visible=RenderingLayerVisible(origin);
        if(visible&&RenderingPaintOperator(name)&&name is not ("Do" or "BI"))
        {
            bool text=name is "Tj" or "TJ" or "'" or "\"";int mode=renderingTextInvocation.RenderingMode;
            bool fill=text?mode is 0 or 2 or 4 or 6:name is "f" or "F" or "f*" or "B" or "B*" or "b" or "b*";
            bool stroke=text?mode is 1 or 2 or 5 or 6:name is "S" or "s" or "B" or "B*" or "b" or "b*";
            if(!text||fill||stroke)await MaterializeRenderingPaint(transparency,source,asynchronous,fill,stroke).ConfigureAwait(false);
        }
        switch(name)
        {
            case "BT":sink.Transparency(RenderingComposite(transparency));sink.BeginText(source);break;
            case "ET":sink.EndText(source);break;
            case "BDC":case "BMC":break;
            case "q":
                if(renderingGraphics.Count>=budget.Limits.MaxGraphicsStateDepth)throw budget.Limit("MaxGraphicsStateDepth",origin);
                if(renderingGraphics.Count==renderingGraphics.Capacity){int capacity=(int)Math.Min(budget.Limits.MaxGraphicsStateDepth,Math.Max(4L,2L*renderingGraphics.Capacity));budget.Storage(96L+8L*capacity);b.Work(capacity);renderingGraphics.Capacity=capacity;}
                renderingGraphics.Add(renderingState);sink.Save(source);break;
            case "Q":
                if(renderingGraphics.Count==0)throw budget.Malformed(origin);
                renderingState=renderingGraphics[^1];renderingGraphics.RemoveAt(renderingGraphics.Count-1);sink.Restore(source);break;
            case "cm":
                var matrix=new TextMatrix(N(0),N(1),N(2),N(3),N(4),N(5)).Then(ctm);
                sink.Matrix(new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F),source);break;
            case "w":Line(renderingState.Line with{Width=N(0)});break;
            case "J":Line(renderingState.Line with{Cap=checked((int)N(0))});break;
            case "j":Line(renderingState.Line with{Join=checked((int)N(0))});break;
            case "M":Line(renderingState.Line with{MiterLimit=N(0)});break;
            case "d":Line(renderingState.Line with{Dash=await Dash(operands[0]!).ConfigureAwait(false),DashPhase=N(1)});break;
            case "gs":
                if(count!=1||operands[0] is not Name gs||resources is null||!TryGet(resources,"ExtGState",out var rawStates))throw budget.Malformed(origin);
                if(await Resolve(rawStates).ConfigureAwait(false) is not Dictionary states||!states.Items.TryGetValue(gs.Bytes,out var rawState)
                    ||await Resolve(rawState).ConfigureAwait(false) is not Dictionary state)throw budget.Malformed(origin);
                var line=renderingState.Line;
                foreach(var pair in state.Items){b.Work(1);if(!IsSourceLineStateKey(pair.Key))continue;await ValidateSourceLineState(pair.Key,pair.Value,origin,asynchronous).ConfigureAwait(false);var value=await Resolve(pair.Value).ConfigureAwait(false);if(value is Null)continue;
                    if(Matches(pair.Key,"D")){if(value is not Array{Items.Count:2} dash)throw budget.Malformed(origin);line=line with{Dash=await Dash(dash.Items[0]).ConfigureAwait(false),DashPhase=SourceLineNumber(await Resolve(dash.Items[1]).ConfigureAwait(false),origin)};}
                    else{double number=SourceLineNumber(value,origin);if(Matches(pair.Key,"LW"))line=line with{Width=number};else if(Matches(pair.Key,"LC"))line=line with{Cap=checked((int)number)};else if(Matches(pair.Key,"LJ"))line=line with{Join=checked((int)number)};else line=line with{MiterLimit=number};}}
                Line(line);break;
            case "g":case "G":case "rg":case "RG":case "k":case "K":
                bool stroke=name is "G" or "RG" or "K";
                var direct=await DeviceSpace(name is "g" or "G"?"DeviceGray":name is "rg" or "RG"?"DeviceRGB":"DeviceCMYK").ConfigureAwait(false);
                budget.Storage(128);renderingState=stroke?renderingState with{StrokeSpace=direct,StrokePattern=null}:renderingState with{FillSpace=direct,FillPattern=null};Color(stroke,direct);break;
            case "cs":case "CS":
                if(count!=1||operands[0] is not Name space)throw budget.Malformed(origin);
                var selected=await RenderingNamedColor(space,resources,origin,asynchronous).ConfigureAwait(false);
                budget.Storage(128);renderingState=name=="CS"?renderingState with{StrokeSpace=selected,StrokePattern=null}:renderingState with{FillSpace=selected,FillPattern=null};
                Color(name=="CS",selected,true);break;
            case "sc":case "scn":case "SC":case "SCN":
                bool patternStroke=name is "SC" or "SCN";
                var colorSpace=patternStroke?renderingState.StrokeSpace!:renderingState.FillSpace!;
                if(colorSpace.Kind==PdfRenderColorSpaceKind.Pattern)
                {
                    if(name is "sc" or "SC")throw budget.Malformed(origin);
                    RenderingDeferredPattern? deferred=null;
                    if(!visible)deferred=DeferRenderingPattern(operands,count,resources,colorSpace,source);
                    if(!visible)renderingValidationDepth++;
                    RenderingPatternPaint pattern;
                    try{pattern=await AcquireRenderingPattern(operands,count,resources,colorSpace,source,asynchronous).ConfigureAwait(false);}
                    finally{if(!visible)renderingValidationDepth--;}
                    RenderingColorStorage(128);renderingState=patternStroke?renderingState with{StrokePattern=pattern}:renderingState with{FillPattern=pattern};
                    RenderingColorStorage(128);renderingState=patternStroke?renderingState with{DeferredStroke=deferred,StrokeSelection=pattern.Selection}:renderingState with{DeferredFill=deferred,FillSelection=pattern.Selection};
                }
                else Color(patternStroke,colorSpace);
                break;
            case "m":renderingCurrentPoint=renderingSubpathStart=P(0);sink.Path(new(PdfRenderPathVerb.Move,renderingCurrentPoint),source);break;
            case "l":renderingCurrentPoint=P(0);sink.Path(new(PdfRenderPathVerb.Line,renderingCurrentPoint),source);break;
            case "c":sink.Path(new(PdfRenderPathVerb.Cubic,P(4),P(0),P(2)),source);renderingCurrentPoint=P(4);break;
            case "v":sink.Path(new(PdfRenderPathVerb.CubicFromCurrent,P(2),Control2:P(0)),source);renderingCurrentPoint=P(2);break;
            case "y":sink.Path(new(PdfRenderPathVerb.Cubic,P(2),P(0),P(2)),source);renderingCurrentPoint=P(2);break;
            case "re":
                double x=N(0),y=N(1),r=x+N(2),t=y+N(3);renderingCurrentPoint=renderingSubpathStart=new(x,y);
                sink.Path(new(PdfRenderPathVerb.Move,new(x,y)),source);sink.Path(new(PdfRenderPathVerb.Line,new(r,y)),source);
                sink.Path(new(PdfRenderPathVerb.Line,new(r,t)),source);sink.Path(new(PdfRenderPathVerb.Line,new(x,t)),source);sink.Path(new(PdfRenderPathVerb.Close,new(x,y)),source);break;
            case "h":sink.Path(new(PdfRenderPathVerb.Close,renderingSubpathStart),source);renderingCurrentPoint=renderingSubpathStart;break;
            case "W":case "W*":sink.Clip(name=="W*",source);break;
            case "n":sink.Paint(false,false,false,false,source);break;
            case "f":case "F":case "f*":case "S":case "s":case "B":case "B*":case "b":case "b*":
                bool fill=name is not("S" or "s"),outline=name is "S" or "s" or "B" or "B*" or "b" or "b*";
                if(visible)RequireRenderingPaint(fill,outline,transparency,source);
                sink.Paint(visible&&fill,visible&&outline,name.EndsWith('*'),name is "s" or "b" or "b*",source);break;
            case "Do":
                renderingImagePending=true;renderingImageMatrix=new(ctm.A,ctm.B,ctm.C,ctm.D,ctm.E,ctm.F);
                renderingImageTransparency=transparency;renderingImageSource=source;break;
            case "sh":
                if(count!=1||operands[0] is not Name shadingName)throw budget.Malformed(origin);
                var shadingRaw=asynchronous?await FindPatternNamedResourceAsync(shadingName,resources,"Shading",origin).ConfigureAwait(false)
                    :FindPatternNamedResource(shadingName,resources,"Shading",origin);
                var shadingNode=asynchronous?await ReadSourceShadingAsync(shadingRaw,origin).ConfigureAwait(false):ReadSourceShading(shadingRaw,origin);
                var shadingProgram=await AcquireRenderingShading(shadingNode,resources,asynchronous).ConfigureAwait(false);
                if(visible){RequireRenderingPaint(true,false,transparency,source,patterns:false);
                    sink.Shading(new(shadingProgram,new(ctm.A,ctm.B,ctm.C,ctm.D,ctm.E,ctm.F),false),source);}break;
        }
        ValueTask<PdfRenderColorSpace> DeviceSpace(string key)
        {
            var bytes=RenderingColorBytes(key.Length);for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)key[i];
            return AcquireRenderingColor(new Name(bytes),resources,true,origin,asynchronous);
        }
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<double[]> Dash(Value raw)
        {if(await Resolve(raw).ConfigureAwait(false) is not Array array)throw budget.Malformed(origin);budget.Storage(96L+8L*array.Items.Count);b.Work(array.Items.Count);
            var result=new double[array.Items.Count];for(int i=0;i<result.Length;i++){b.Work(1);result[i]=SourceLineNumber(await Resolve(array.Items[i]).ConfigureAwait(false),origin);}return result;}
    }
    private void RequireRenderingPaint(bool fill,bool stroke,SourceTransparency transparency,PdfRenderSource source,bool patterns=true)
    {
        var b=renderingBudget!;b.Check();
        if(fill&&transparency.FillOverprint||stroke&&transparency.StrokeOverprint)throw b.Unsupported("I47-overprint",source);
        renderingSink!.RenderingIntent(transparency.Intent);
        renderingSink.Transparency(RenderingComposite(transparency));
        if(patterns&&fill&&renderingState.FillPattern is null&&renderingState.FillSelection is { } fillSelection)renderingSink.FillColor(fillSelection);
        if(patterns&&stroke&&renderingState.StrokePattern is null&&renderingState.StrokeSelection is { } strokeSelection)renderingSink.StrokeColor(strokeSelection);
        if(patterns&&fill&&renderingState.FillPattern is { } fillPattern)BindRenderingPattern(fillPattern,false,source);
        if(patterns&&stroke&&renderingState.StrokePattern is { } strokePattern)BindRenderingPattern(strokePattern,true,source);
    }
}
