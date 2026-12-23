namespace PdfLibrary;

internal sealed partial class SvgExportSink : IPdfPageExecutionSink,IDisposable
{
    private const long HeaderStorage=8192;
    private readonly SvgExportSettings settings;
    private readonly SvgExportBudget budget;
    private readonly SvgExportPlan plan;
    private readonly int page;
    private PdfRenderColorConverter? colors;
    private RenderBuffer<PdfRenderPathSegment>? path;
    private RenderBuffer<State>? states;
    private PdfRenderMatrix matrix=PdfRenderMatrix.Identity;
    private PdfRenderStrokeStyle line=new(1,0,0,10,ReadOnlyMemory<double>.Empty,0);
    private PdfRenderColorSelection? fill,stroke;
    private PdfRenderingIntent intent=PdfRenderingIntent.RelativeColorimetric;
    private PdfRenderCompositeState composite=PdfRenderCompositeState.Initial;
    private PdfRenderPoint current,start;
    private bool hasCurrent,closed,pendingClip,pendingEvenOdd,complete,disposed;
    private bool insideText;
    private int clip,clipDepth;
    private long paths;
    private SvgExportFrame? frame;
    private RenderBuffer<NoticeEntry>? notices;
    private readonly record struct NoticeEntry(PdfSvgExportReason Reason,PdfRenderSource Source,long Count);
    private readonly record struct State(PdfRenderMatrix Matrix,PdfRenderStrokeStyle Line,
        PdfRenderColorSelection? Fill,PdfRenderColorSelection? Stroke,PdfRenderingIntent Intent,
        PdfRenderCompositeState Composite,int Clip,int ClipDepth);

    internal SvgExportSink(SvgExportSettings settings,SvgExportBudget budget,SvgExportPlan plan,int page)
    {
        this.settings=settings;this.budget=budget;this.plan=plan;this.page=page;
        budget.Reserve(HeaderStorage);
        try
        {
            colors=new(budget,ColorNotice);path=new(budget,80);states=new(budget,320);notices=new(budget,96);
            Notice(PdfSvgExportReason.VisualSnapshot,default);Notice(PdfSvgExportReason.ViewerAntialiasing,default);
        }
        catch{Dispose();throw;}
    }
    public void BeginPage(PdfPageInfo info)
    {
        Active();if(frame is not null)throw new InvalidOperationException("SVG export consumes exactly one page.");
        frame=SvgExportFrame.Create(info,settings,budget);
        Element();plan.Text("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" version=\"1.1\" width=\"");plan.Number(frame.Width);
        plan.Text("pt\" height=\"");plan.Number(frame.Height);plan.Text("pt\" viewBox=\"0 0 ");plan.Number(frame.Width);plan.Text(" ");plan.Number(frame.Height);
        plan.Text("\" overflow=\"hidden\">");
        // Explicit clip as well as viewport clipping keeps fragment embedding predictable.
        int root=budget.Resource();Element();Element();Element();
        plan.Text("<defs><clipPath id=\"c");plan.Integer(root);plan.Text("\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"");plan.Number(frame.Width);
        plan.Text("\" height=\"");plan.Number(frame.Height);plan.Text("\"/></clipPath></defs>");clip=root;clipDepth=1;
        if(settings.Background is { } background)
        {
            Element();plan.Text("<rect x=\"0\" y=\"0\" width=\"");plan.Number(frame.Width);plan.Text("\" height=\"");plan.Number(frame.Height);
            plan.Text("\" fill=\"");Color(new(background.R/255d,background.G/255d,background.B/255d));plan.Text("\" fill-opacity=\"");plan.Number(background.A/255d);plan.Text("\"/>");
        }
    }
    public void Save(PdfRenderSource source)
    {
        Active();if(states!.Count>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        states.Add(new(matrix,line,fill,stroke,intent,composite,clip,clipDepth));
    }
    public void Restore(PdfRenderSource source)
    {
        Active();if(states!.Count==0)throw budget.Unsupported("SvgUnbalancedState",source);
        var state=states[states.Count-1];states.RemoveLast();matrix=state.Matrix;line=state.Line;
        fill=state.Fill;stroke=state.Stroke;intent=state.Intent;composite=state.Composite;clip=state.Clip;clipDepth=state.ClipDepth;
    }
    public void Matrix(PdfRenderMatrix effective,PdfRenderSource source){Active();Validate(effective,source);matrix=effective;}
    public void LineStyle(PdfRenderStrokeStyle style,PdfRenderSource source)
    {
        Active();budget.Work(16);
        if(!double.IsFinite(style.Width)||style.Width<0||style.Cap is <0 or >2||style.Join is <0 or >2
            ||!double.IsFinite(style.MiterLimit)||style.MiterLimit<1||!double.IsFinite(style.DashPhase))throw budget.Unsupported("SvgStrokeProfile",source);
        double sum=0;foreach(double entry in style.Dash.Span){budget.Work(2);if(!double.IsFinite(entry)||entry<0)throw budget.Unsupported("SvgDashProfile",source);sum=Finite(sum+entry,source);}
        if(style.Dash.Length!=0&&sum==0)throw budget.Unsupported("SvgDashProfile",source);line=style;
    }
    public void FillColor(PdfRenderColorSelection value){Active();fill=value;}
    public void StrokeColor(PdfRenderColorSelection value){Active();stroke=value;}
    public void RenderingIntent(PdfRenderingIntent value){Active();intent=value;}
    public void Transparency(PdfRenderCompositeState value){Active();composite=value;}
    public void Path(PdfRenderPathSegment segment,PdfRenderSource source)
    {
        Active();budget.PathSegments(1);budget.Work(24);
        if(segment.Verb==PdfRenderPathVerb.Close)
        {
            if(!hasCurrent)throw budget.Unsupported("SvgPathWithoutCurrentPoint",source);
            if(!closed)path!.Add(new(PdfRenderPathVerb.Close,start));current=start;closed=true;return;
        }
        var end=Point(matrix,segment.End,source);
        if(segment.Verb==PdfRenderPathVerb.Move)
        {path!.Add(new(PdfRenderPathVerb.Move,end));current=start=end;hasCurrent=true;closed=false;return;}
        if(!hasCurrent)throw budget.Unsupported("SvgPathWithoutCurrentPoint",source);
        if(closed){path!.Add(new(PdfRenderPathVerb.Move,current));start=current;closed=false;}
        var first=segment.Verb==PdfRenderPathVerb.CubicFromCurrent?current:Point(matrix,segment.Control1,source);
        var second=Point(matrix,segment.Control2,source);
        path!.Add(segment.Verb switch {
            PdfRenderPathVerb.Line=>new(PdfRenderPathVerb.Line,end),
            PdfRenderPathVerb.Cubic or PdfRenderPathVerb.CubicFromCurrent=>new(PdfRenderPathVerb.Cubic,end,first,second),
            PdfRenderPathVerb.Quadratic=>new(PdfRenderPathVerb.Quadratic,end,first),
            _=>throw budget.Unsupported("SvgPathVerb",source)
        });current=end;
    }
    public void Clip(bool evenOdd,PdfRenderSource source){Active();pendingClip=true;pendingEvenOdd=evenOdd;}
    public void Paint(bool paintFill,bool paintStroke,bool evenOdd,bool close,PdfRenderSource source)
    {
        Active();if(close&&hasCurrent&&!closed){path!.Add(new(PdfRenderPathVerb.Close,start));current=start;closed=true;}
        if((paintFill||paintStroke)&&path!.Count!=0)
        {
            bool opacity=BeginObject(paintFill,paintStroke,source);
            if(paintFill)PaintFill(evenOdd,source);
            if(paintStroke)PaintStroke(source);
            EndObject(opacity);
            paths++;
        }
        if(pendingClip)ApplyClip(source);
        path!.Clear();hasCurrent=closed=pendingClip=false;
    }
    public void FontMetricFallback(PdfRenderSource source)=>Notice(PdfSvgExportReason.SyntheticVerticalPhantoms,source);
    public void FontSubstitution(PdfRenderSource source)=>Notice(PdfSvgExportReason.ExplicitFontSubstitution,source);
    internal void AppearanceExcluded(PdfRenderSource source)=>Notice(PdfSvgExportReason.RequestedAppearanceExclusion,source);
    public void CompletePage()
    {
        Active();if(frame is null||path!.Count!=0||states!.Count!=0||pendingClip||insideText||forms is not null)throw budget.Unsupported("SvgUnterminatedState");
        plan.Text("</svg>");
        // Drop every borrowed descriptor before the driver's parser budget retires.
        fill=stroke=null;line=new(1,0,0,10,ReadOnlyMemory<double>.Empty,0);composite=PdfRenderCompositeState.Initial;
        colors!.Dispose();colors=null;path.Dispose();path=null;states.Dispose();states=null;
        textClipSegments?.Dispose();textClipSegments=null;textClipRanges?.Dispose();textClipRanges=null;complete=true;
    }
    internal PdfSvgExportReport Report()
    {
        if(!complete||frame is null)throw new InvalidOperationException("Only complete SVG plans have reports.");
        budget.Reserve(512L+192L*notices!.Count);budget.Work(2L*notices.Count);
        var entries=new PdfSvgExportReportEntry[notices.Count];int at=0;
        foreach(var notice in notices.Span){budget.Work(1);entries[at++]=new(notice.Reason,notice.Source,notice.Count);}
        return new(page,frame,settings.Dpi,plan.Length,paths,outlinedGlyphs,imageResources,normalizedImagePixels,entries);
    }
    private void Active(){ObjectDisposedException.ThrowIf(disposed,this);if(complete)throw new InvalidOperationException("The SVG plan is complete.");budget.Check();}
    private void Element()=>budget.Element();
    private double Finite(double value,PdfRenderSource source)=>double.IsFinite(value)?value:throw budget.Unsupported("SvgNumericProfile",source);
    private PdfRenderPoint Point(PdfRenderMatrix transform,PdfRenderPoint point,PdfRenderSource source)
    {budget.Work(8);var mapped=transform.Point(point.X,point.Y);return new(Finite(mapped.X,source),Finite(mapped.Y,source));}
    private void Validate(PdfRenderMatrix value,PdfRenderSource source)
    {Finite(value.A,source);Finite(value.B,source);Finite(value.C,source);Finite(value.D,source);Finite(value.E,source);Finite(value.F,source);}
    private void Notice(PdfSvgExportReason reason,PdfRenderSource source)
    {
        budget.Work(1);
        for(int i=0;i<notices!.Count;i++)
        {
            budget.Work(1);var previous=notices[i];
            if(previous.Reason==reason&&previous.Source==source){notices[i]=previous with{Count=checked(previous.Count+1)};return;}
        }
        if(notices.Count>=budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");notices.Add(new(reason,source,1));
    }
    private void ColorNotice(PdfRenderColorNotice reason,PdfRenderSource source)=>Notice(reason switch {
        PdfRenderColorNotice.DeviceGrayAssumption=>PdfSvgExportReason.DeviceGrayAssumption,
        PdfRenderColorNotice.DeviceRgbAssumption=>PdfSvgExportReason.DeviceRgbAssumption,
        PdfRenderColorNotice.CalibratedIntentRelativeMapping=>PdfSvgExportReason.CalibratedIntentRelativeMapping,
        PdfRenderColorNotice.IccIntentTagFallback=>PdfSvgExportReason.IccIntentTagFallback,
        PdfRenderColorNotice.IccModelIntentMapping=>PdfSvgExportReason.IccModelIntentMapping,
        PdfRenderColorNotice.AlternateSpotColor=>PdfSvgExportReason.AlternateSpotColor,
        PdfRenderColorNotice.AllColorantsScreenGray=>PdfSvgExportReason.AllColorantsScreenGray,
        PdfRenderColorNotice.IccLut8XyzCompatibility=>PdfSvgExportReason.IccLut8XyzCompatibility,
        _=>PdfSvgExportReason.OutputGamutClipping
    },source);
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        fill=stroke=null;line=new(1,0,0,10,ReadOnlyMemory<double>.Empty,0);composite=PdfRenderCompositeState.Initial;
        try{colors?.Dispose();}
        finally
        {
            colors=null;path?.Dispose();path=null;states?.Dispose();states=null;
            textClipSegments?.Dispose();textClipSegments=null;textClipRanges?.Dispose();textClipRanges=null;
            DisposeForms();
            notices?.Dispose();notices=null;budget.Release(HeaderStorage);
        }
    }
}
