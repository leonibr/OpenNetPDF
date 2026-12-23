namespace PdfLibrary;

internal sealed partial class SvgExportSink
{
    private RenderBuffer<PdfRenderPathSegment>? textClipSegments;
    private RenderBuffer<TextClipRange>? textClipRanges;
    private readonly record struct TextClipRange(int Start,int Count,PdfRenderSource Source);
    private long outlinedGlyphs;

    public void BeginText(PdfRenderSource source)
    {
        Active();if(insideText)throw budget.Unsupported("SvgNestedText",source);
        textClipSegments??=new(budget,80);textClipRanges??=new(budget,64);
        textClipSegments.Clear();textClipRanges.Clear();insideText=true;
    }

    public void EndText(PdfRenderSource source)
    {
        Active();if(!insideText)throw budget.Unsupported("SvgUnbalancedText",source);
        if(textClipRanges!.Count!=0)
        {
            if(clipDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
            int next=budget.Resource();Element();Element();
            plan.Text("<defs><clipPath id=\"c");plan.Integer(next);plan.Text("\" clipPathUnits=\"userSpaceOnUse\">");
            // Each glyph is a separate silhouette: SVG clipPath unions its
            // children, while this attribute intersects the current PDF clip.
            foreach(var range in textClipRanges.Span)
            {
                budget.Work(1);Element();plan.Text("<path clip-rule=\"nonzero\"");ClipAttribute(clip);plan.Text(" d=\"");
                SegmentData(textClipSegments!.Span.Slice(range.Start,range.Count),frame!.PageToSvg,range.Source);plan.Text("\"/>");
            }
            plan.Text("</clipPath></defs>");clip=next;clipDepth++;
        }
        textClipSegments!.Clear();textClipRanges.Clear();insideText=false;
    }

    public void Glyph(PdfRenderTrueTypeProgram program,PdfRenderGlyph glyph,PdfRenderSource source)
    {
        Active();if(!insideText||glyph.RenderingMode is <0 or >7)throw budget.Unsupported("SvgTextMode",source);
        if(glyph.RenderingMode==3)return;
        if(program.AcquireOutlineExportRights is not { } rights||rights()!=0)
            throw budget.Unsupported("FontOutlineExportRights",program.Source);
        bool paintFill=glyph.RenderingMode is 0 or 2 or 4 or 6;
        bool paintStroke=glyph.RenderingMode is 1 or 2 or 5 or 6;
        if((paintFill||paintStroke)&&!composite.TextKnockout)
            throw budget.Unsupported("SvgTextKnockoutUnavailable",source);
        Validate(glyph.GlyphToPage,source);
        using var outline=PdfTrueTypeOutline.Read(program,glyph.GlyphId,budget,source);
        using var glyphPath=new RenderBuffer<PdfRenderPathSegment>(budget,80);
        var retainedPath=path;var retainedMatrix=matrix;var retainedCurrent=current;var retainedStart=start;
        bool retainedHas=hasCurrent,retainedClosed=closed,retainedPending=pendingClip,retainedEvenOdd=pendingEvenOdd;
        try
        {
            // The text engine has normalized the real pen origin exactly once.
            // Only native source GID placement is applied here; no Unicode or
            // browser font participates in geometry or positioning.
            path=glyphPath;matrix=glyph.GlyphToPage;hasCurrent=closed=pendingClip=false;
            foreach(var segment in outline.Segments)Path(segment,source);
            matrix=retainedMatrix;
            // Glyph scan conversion has its separate outline profile; do not
            // turn an empty/flat glyph contour into PDF path boundary cells.
            bool opacity=(paintFill||paintStroke)&&BeginObject(paintFill,paintStroke,source);
            if(paintFill)PaintFill(false,source,supplementDegenerate:false);
            if(paintStroke)PaintStroke(source);
            EndObject(opacity);
            if(glyph.RenderingMode>=4)
            {
                int first=textClipSegments!.Count;budget.PathSegments(path.Count);
                foreach(var segment in path.Span){budget.Work(1);textClipSegments.Add(segment);}
                textClipRanges!.Add(new(first,path.Count,source));
            }
            outlinedGlyphs=checked(outlinedGlyphs+1);Notice(PdfSvgExportReason.TextOutlined,program.Source);
        }
        finally
        {
            path=retainedPath;matrix=retainedMatrix;current=retainedCurrent;start=retainedStart;
            hasCurrent=retainedHas;closed=retainedClosed;pendingClip=retainedPending;pendingEvenOdd=retainedEvenOdd;
        }
    }
}
