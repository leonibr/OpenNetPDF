namespace OpenNetPdf;

public static class PdfRasterizer
{
    public static PdfRenderedPage Render(PdfDocument document,int pageIndex,PdfRenderOptions? options=null,CancellationToken cancellationToken=default)
        =>RenderCore(document,pageIndex,options,false,cancellationToken).GetAwaiter().GetResult();
    public static Task<PdfRenderedPage> RenderAsync(PdfDocument document,int pageIndex,PdfRenderOptions? options=null,CancellationToken cancellationToken=default)
        =>RenderCore(document,pageIndex,options,true,cancellationToken).AsTask();

    /// <summary>
    /// Renders a zero-based page of an experimental OpenLazy reader. Dispose the returned pixels.
    /// Keep the caller-owned source stable. Unsupported document features or exceeded limits can raise
    /// PdfException. Pages with annotations require a strict open to resolve appearance streams.
    /// </summary>
    public static PdfRenderedPage RenderLazy(PdfLazyDocument document, int pageIndex, PdfRenderOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pending = document.BeginContentAsync(pageIndex, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous page selection suspended.");
        var owner = pending.GetAwaiter().GetResult();
        try { return Render(owner, pageIndex, options, cancellationToken); }
        finally { document.EndContent(); }
    }

    /// <summary>
    /// Renders a zero-based page of an experimental OpenLazyAsync reader. Dispose the returned pixels.
    /// Keep the caller-owned source stable. Unsupported document features or exceeded limits can raise
    /// PdfException. Pages with annotations require a strict open to resolve appearance streams.
    /// </summary>
    public static async Task<PdfRenderedPage> RenderLazyAsync(PdfLazyDocument document, int pageIndex,
        PdfRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var owner = await document.BeginContentAsync(pageIndex, true, cancellationToken).ConfigureAwait(false);
        try { return await RenderAsync(owner, pageIndex, options, cancellationToken).ConfigureAwait(false); }
        finally { document.EndContent(); }
    }

    private static async ValueTask<PdfRenderedPage> RenderCore(PdfDocument document,int pageIndex,PdfRenderOptions? options,bool asynchronous,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(document);token.ThrowIfCancellationRequested();
        var limits=RenderOptionsSnapshot.Limits(options);var budget=new RenderBudget(limits,asynchronous?"RenderAsync":"Render",token);
        RenderingSink? sink=null;RenderOptionsSnapshot? snapshot=null;Exception? primary=null;
        PdfRenderFontProgramBinding[] bindings=[];
        try
        {
            snapshot=RenderOptionsSnapshot.Create(options,budget);options=null;budget.Reserve(2048);
            sink=new(snapshot,budget,pageIndex,limits);
            budget.Reserve(96L+32L*snapshot.Bindings.Length);budget.Work(snapshot.Bindings.Length);
            bindings=new PdfRenderFontProgramBinding[snapshot.Bindings.Length];
            for(int i=0;i<bindings.Length;i++){budget.Work(1);bindings[i]=new(snapshot.Bindings[i].SourceFont,snapshot.Bindings[i].Program);}
            await document.ExecuteRendering(pageIndex,sink,budget,bindings,limits.Deadline,asynchronous,token,optionalState:snapshot.OptionalContentState,
                includeAppearances:snapshot.AppearanceMode==PdfRenderAppearanceMode.IncludeVisible,
                appearanceExcluded:sink.AppearanceExcluded,additionalRotation:snapshot.Rotation).ConfigureAwait(false);
            System.Array.Clear(bindings);bindings=[];
            budget.Check();return sink.TakeResult();
        }
        catch(PdfException error)when(error.Code=="UnsupportedFeature"&&error.FeatureId!="PDF-040"&&error.RecoveryFailureReason is null)
        {
            var failure=budget.Unsupported(error.Data["PdfLibrary.CalculatorReason"] is string calculatorReason
                ?calculatorReason:"I47-source-profile",new(Offset:error.SourceOffset));
            failure.Data["PdfLibrary.SourceFeatureId"]=error.FeatureId;
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))failure.Data["PdfLibrary.CleanupFailed"]=true;
            primary=failure;throw failure;
        }
        catch(PdfException error)when(error.Operation!=budget.Operation)
        {
            var failure=new PdfException(error.Code,budget.Operation,error.LimitName,error.FeatureId,error.SourceOffset,error.RecoveryFailureReason);
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))failure.Data["PdfLibrary.CleanupFailed"]=true;
            if(error.Data["PdfLibrary.RenderReason"] is string reason)failure.Data["PdfLibrary.RenderReason"]=reason;
            primary=failure;throw failure;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try{sink?.Dispose();}
            catch when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
            finally{sink=null;System.Array.Clear(bindings);bindings=[];snapshot?.Dispose();snapshot=null;}
        }
    }

    internal sealed class RenderingSink(RenderOptionsSnapshot options,IPdfRenderBudget budget,int page,PdfRenderLimits limits,bool svgRaster=false):IPdfPageExecutionSink,IPdfRasterViewport,IDisposable
    {
        private PdfGraphicsCanvas? canvas;
        private byte[]? pixels;
        private long pixelStorage;
        private RenderFrame? frame;
        private bool completed;
        private readonly Dictionary<(PdfRenderReason Reason,long? Object,int? Generation),(PdfRenderSource Source,long Count)> diagnostics=new();
        internal int DiagnosticCount=>diagnostics.Count;
        public (int Width, int Height, PdfRenderMatrix Transform) Viewport =>
            (frame!.Width, frame.Height, frame.PageToDevice);
        private PdfGraphicsCanvas Canvas=>canvas??throw new InvalidOperationException("No live render page exists.");
        public void BeginPage(PdfPageInfo source)
        {
            budget.Check();if(frame is not null)throw new InvalidOperationException("A render consumes exactly one page.");
            frame=RenderFrame.Create(source,options,budget,limits,svgRaster);budget.Reserve(64L+frame.Bytes);pixelStorage=64L+frame.Bytes;
            budget.Work(2L*frame.Bytes);pixels=new byte[frame.Bytes];
            var color=options.Background;canvas=new(frame.Width,frame.Height,pixels,frame.PageToDevice,new(color.R/255d,color.G/255d,color.B/255d,color.A/255d),budget,ColorNotice);
        }
        public void Save(PdfRenderSource source)=>Canvas.Save(source);
        public void Restore(PdfRenderSource source)=>Canvas.Restore(source);
        public void Matrix(PdfRenderMatrix effective,PdfRenderSource source)=>Canvas.Matrix(effective,source);
        public void LineStyle(PdfRenderStrokeStyle style,PdfRenderSource source)=>Canvas.LineStyle(style,source);
        public void FillColor(PdfRenderColorSelection color)=>Canvas.FillColor(color);
        public void StrokeColor(PdfRenderColorSelection color)=>Canvas.StrokeColor(color);
        public void RenderingIntent(PdfRenderingIntent intent)=>Canvas.RenderingIntent(intent);
        public void Transparency(PdfRenderCompositeState state)=>Canvas.Transparency(state);
        public void Shading(PdfRenderShadingPaint shading,PdfRenderSource source)=>Canvas.Shading(shading,source);
        public void BeginForm(PdfRenderGroup group,PdfRenderSoftMask? mask,PdfRenderCompositeState invocation)=>Canvas.BeginForm(group,mask,invocation);
        public void EndForm()=>Canvas.EndForm();
        public void Path(PdfRenderPathSegment segment,PdfRenderSource source)=>Canvas.Path(segment,source);
        public void Clip(bool evenOdd,PdfRenderSource source)=>Canvas.Clip(evenOdd,source);
        public void Paint(bool fill,bool stroke,bool evenOdd,bool close,PdfRenderSource source)
        {Canvas.Paint(fill,stroke,evenOdd,close,source);}
        public void Glyph(PdfRenderTrueTypeProgram program,PdfRenderGlyph glyph,PdfRenderSource source)
        {
            Diagnostic(PdfRenderReason.UnhintedText,program.Source);
            using var outline=PdfTrueTypeOutline.Read(program,glyph.GlyphId,budget,source);
            Canvas.GlyphOutline(outline.Segments,glyph.GlyphToPage,glyph.RenderingMode,source);
        }
        public void BeginText(PdfRenderSource source)=>Canvas.BeginText(source);
        public void EndText(PdfRenderSource source)=>Canvas.EndText(source);
        public void FontMetricFallback(PdfRenderSource source)=>Diagnostic(PdfRenderReason.SyntheticVerticalPhantoms,source);
        public void FontSubstitution(PdfRenderSource source)=>Diagnostic(PdfRenderReason.ExplicitFontSubstitution,source);
        internal void AppearanceExcluded(PdfRenderSource source)=>Diagnostic(PdfRenderReason.RequestedAppearanceExclusion,source);
        public void Image(PdfRenderImagePlane image,PdfRenderMatrix imageToPage,PdfRenderSource source)
        {
            Canvas.Image(image,imageToPage,source);
        }
        public void CompletePage()
        {budget.Check();Canvas.Finish();Canvas.Dispose();canvas=null;completed=true;}
        private void ColorNotice(PdfRenderColorNotice notice,PdfRenderSource source)=>Diagnostic(notice switch
        {
            PdfRenderColorNotice.DeviceGrayAssumption=>PdfRenderReason.DeviceGrayAssumption,
            PdfRenderColorNotice.DeviceRgbAssumption=>PdfRenderReason.DeviceRgbAssumption,
            PdfRenderColorNotice.CalibratedIntentRelativeMapping=>PdfRenderReason.CalibratedIntentRelativeMapping,
            PdfRenderColorNotice.IccIntentTagFallback=>PdfRenderReason.IccIntentTagFallback,
            PdfRenderColorNotice.IccModelIntentMapping=>PdfRenderReason.IccModelIntentMapping,
            PdfRenderColorNotice.AlternateSpotColor=>PdfRenderReason.AlternateSpotColor,
            PdfRenderColorNotice.AllColorantsScreenGray=>PdfRenderReason.AllColorantsScreenGray,
            PdfRenderColorNotice.IccLut8XyzCompatibility=>PdfRenderReason.IccLut8XyzCompatibility,
            _=>PdfRenderReason.OutputGamutClipping
        },source);
        private void Diagnostic(PdfRenderReason reason,PdfRenderSource source)
        {
            budget.Work(1);var key=(reason,source.ObjectNumber,source.Generation);
            if(diagnostics.TryGetValue(key,out var previous)){diagnostics[key]=(previous.Source,checked(previous.Count+1));return;}
            if(diagnostics.Count>=limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");budget.Reserve(192);diagnostics.Add(key,(source,1));
        }
        internal PdfRenderedPage TakeResult()
        {
            if(budget is not RenderBudget ownedBudget)throw new InvalidOperationException("Borrowed raster pixels cannot publish an independent result budget.");
            budget.Check();if(!completed||pixels is null||frame is null)throw new InvalidOperationException("Only complete pixels can be published.");
            var report=CreateReport();budget.Check();
            var result=new PdfRenderedPage(pixels,frame,options.Dpi,page,report,ownedBudget.WorkUsed,limits.MaxWork,ownedBudget.Operation);
            pixels=null;pixelStorage=0;return result;
        }
        internal (byte[] Pixels,RenderFrame Frame) BorrowCompletedPixels()
        {
            budget.Check();if(!completed||pixels is null||frame is null)throw new InvalidOperationException("Only complete pixels can be borrowed.");
            return(pixels,frame);
        }
        internal PdfRenderReport CreateReport()
        {
            budget.Check();if(!completed)throw new InvalidOperationException("Only complete raster execution has a report.");
            budget.Reserve(256L+160L*diagnostics.Count);budget.Work(diagnostics.Count);var entries=new PdfRenderReportEntry[diagnostics.Count];int at=0;
            foreach(var entry in diagnostics){budget.Work(1);entries[at++]=new(entry.Key.Reason,entry.Value.Source,entry.Value.Count);}
            budget.Reserve(256);var report=new PdfRenderReport(entries);budget.Check();
            return report;
        }
        public void Dispose()
        {
            try{canvas?.Dispose();}
            finally{canvas=null;if(pixels is { } owned){Array.Clear(owned);pixels=null;}if(pixelStorage!=0){budget.Release(pixelStorage);pixelStorage=0;}diagnostics.Clear();}
        }
    }
}
