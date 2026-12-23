namespace PdfLibrary;

internal sealed partial class SvgExportSink
{
    private FormScope? forms;
    private int formDepth,groupDepth;
    // A Form has its own current path and text clipping accumulator. q/Q alone
    // cannot park those: neither is part of the PDF graphics-state stack.
    private sealed record FormScope(State State,RenderBuffer<PdfRenderPathSegment>? Path,
        RenderBuffer<State>? States,RenderBuffer<PdfRenderPathSegment>? TextSegments,
        RenderBuffer<TextClipRange>? TextRanges,PdfRenderPoint Current,PdfRenderPoint Start,
        bool HasCurrent,bool Closed,bool PendingClip,bool PendingEvenOdd,bool InsideText,
        bool Transparency,FormScope? Parent);

    private double ValidateComposite(PdfRenderCompositeState value,bool paintFill,bool paintStroke,PdfRenderSource source)
    {
        budget.Work(8);
        if(patternDepth>0&&(value.Blend!=PdfBlendMode.Normal||value.Mask is not null||value.AlphaIsShape
            ||paintFill&&value.Fill!=1||paintStroke&&value.Stroke!=1))throw budget.Unsupported("SvgPaintServerProfile",source);
        if(value.Blend!=PdfBlendMode.Normal||value.Mask is not null||value.AlphaIsShape)
            throw budget.Unsupported("SvgTransparencyUnavailable",source);
        double alpha=paintFill?value.Fill:value.Stroke;
        if(!double.IsFinite(alpha)||alpha<0||alpha>1)
            throw budget.Unsupported("SvgTransparencyUnavailable",source);
        if(paintFill&&paintStroke&&value.Fill!=value.Stroke)
            throw budget.Unsupported("SvgUnequalObjectAlpha",source);
        return alpha;
    }

    private bool BeginObject(bool paintFill,bool paintStroke,PdfRenderSource source)
    {
        double alpha=ValidateComposite(composite,paintFill,paintStroke,source);
        if(alpha==1)return false;
        // Both children of B/B* or a fill+stroke glyph are one PDF object.
        // Opacity on the completed union avoids multiplying overlap alpha.
        Element();plan.Text("<g opacity=\"");plan.Number(alpha);plan.Text("\">");return true;
    }
    private void EndObject(bool emitted){if(emitted)plan.Text("</g>");}

    public void BeginForm(PdfRenderGroup group,PdfRenderSoftMask? mask,PdfRenderCompositeState invocation)
    {
        Active();
        if(formDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        if(group.Transparency&&groupDepth>=budget.MaxGroupDepth)throw budget.Limit("MaxGroupDepth");
        if(mask is not null)throw budget.Unsupported(patternDepth>0?"SvgPaintServerProfile":"SvgTransparencyUnavailable",group.Source);
        double alpha=1;
        if(group.Transparency)
        {
            if(!group.Isolated||group.Knockout||group.ColorSpace is {Kind:not PdfRenderColorSpaceKind.DeviceRgb})
                throw budget.Unsupported(patternDepth>0?"SvgPaintServerProfile":"SvgGroupCompositingUnavailable",group.Source);
            // Every accepted ancestor is output RGB; an absent CS inherits
            // exactly that space, without inventing an ICC/calibrated inverse.
            alpha=ValidateComposite(invocation,true,true,group.Source);
        }
        budget.ResourceInvocation(formDepth+1);budget.Work(32);budget.Reserve(768);
        FormScope scope;
        try
        {
            scope=new(new(matrix,line,fill,stroke,intent,composite,clip,clipDepth),path,states,
                textClipSegments,textClipRanges,current,start,hasCurrent,closed,pendingClip,pendingEvenOdd,
                insideText,group.Transparency,forms);
        }
        catch{budget.Release(768);throw;}
        forms=scope;formDepth++;if(group.Transparency)groupDepth++;
        path=null;states=null;textClipSegments=null;textClipRanges=null;
        hasCurrent=closed=pendingClip=pendingEvenOdd=insideText=false;
        current=start=default;
        // The linked scope owns all parked buffers even if allocation, BBox
        // clipping, or later source acquisition fails before EndForm.
        path=new(budget,80);states=new(budget,320);matrix=group.FormToPage;
        composite=group.Transparency?invocation with{Stroke=1,Fill=1,Blend=PdfBlendMode.Normal,Mask=null}:invocation;
        var box=group.Box;
        Path(new(PdfRenderPathVerb.Move,new(box.Left,box.Bottom)),group.Source);
        Path(new(PdfRenderPathVerb.Line,new(box.Right,box.Bottom)),group.Source);
        Path(new(PdfRenderPathVerb.Line,new(box.Right,box.Top)),group.Source);
        Path(new(PdfRenderPathVerb.Line,new(box.Left,box.Top)),group.Source);
        Path(new(PdfRenderPathVerb.Close,default),group.Source);
        pendingEvenOdd=false;ApplyClip(group.Source);path.Clear();hasCurrent=closed=false;
        Element();plan.Text("<g");ClipAttribute(clip);
        if(group.Transparency){plan.Text(" opacity=\"");plan.Number(alpha);plan.Text("\"");}
        plan.Text(">");
    }

    public void EndForm()
    {
        Active();var scope=forms??throw budget.Unsupported("SvgUnbalancedForm");
        if(path!.Count!=0||states!.Count!=0||pendingClip||insideText)
            throw budget.Unsupported("SvgUnterminatedState");
        plan.Text("</g>");
        path.Dispose();states.Dispose();textClipSegments?.Dispose();textClipRanges?.Dispose();
        path=scope.Path;states=scope.States;textClipSegments=scope.TextSegments;textClipRanges=scope.TextRanges;
        var saved=scope.State;matrix=saved.Matrix;line=saved.Line;fill=saved.Fill;stroke=saved.Stroke;
        intent=saved.Intent;composite=saved.Composite;clip=saved.Clip;clipDepth=saved.ClipDepth;
        current=scope.Current;start=scope.Start;hasCurrent=scope.HasCurrent;closed=scope.Closed;
        pendingClip=scope.PendingClip;pendingEvenOdd=scope.PendingEvenOdd;insideText=scope.InsideText;
        forms=scope.Parent;formDepth--;if(scope.Transparency)groupDepth--;budget.Release(768);
    }

    private void DisposeForms()
    {
        while(forms is { } scope)
        {
            forms=scope.Parent;scope.Path?.Dispose();scope.States?.Dispose();
            scope.TextSegments?.Dispose();scope.TextRanges?.Dispose();budget.Release(768);
        }
        formDepth=groupDepth=0;
    }
}
