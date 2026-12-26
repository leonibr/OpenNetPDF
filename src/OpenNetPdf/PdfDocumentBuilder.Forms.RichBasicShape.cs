using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class FormBasicRichShape : IFormRichShape
    {
        private ParagraphShapingGlyph[]? glyphs;
        private ParagraphShapingRun[]? runs;
        private ParagraphShapingLine[]? lines;
        private int[]? visual;
        private readonly FormTextLayoutBudget budget;private readonly long storage;
        internal FormBasicRichShape(ParagraphShapingGlyph[] glyphs,ParagraphShapingRun[] runs,ParagraphShapingLine[] lines,
            int[] visual,FormTextLayoutBudget budget,long storage)
        {this.glyphs=glyphs;this.runs=runs;this.lines=lines;this.visual=visual;this.budget=budget;this.storage=storage;}
        private void Check()=>ObjectDisposedException.ThrowIf(glyphs is null,this);
        public ReadOnlySpan<ParagraphShapingGlyph> Glyphs{get{Check();return glyphs;}}
        public ReadOnlySpan<ParagraphShapingRun> Runs{get{Check();return runs;}}
        public ReadOnlySpan<ParagraphShapingLine> Lines{get{Check();return lines;}}
        public ReadOnlySpan<int> VisualRunIndices{get{Check();return visual;}}
        public void Dispose(){if(glyphs is null)return;glyphs=null;runs=null;lines=null;visual=null;budget.Release(storage);}
    }

    // Actual Full/basic Latin mapping, distinct from I29 shaping. Only the
    // registered font's admitted ASCII glyph/width map is used; no outline,
    // encoding, substitution, fallback or font program is fabricated here.
    private IFormRichShape ComposeFormBasicRichShape(FormAppearanceCandidate c,FormRichStylePlan stylePlan,
        ParagraphShapingFont[] actualFonts,ParagraphShapingStyle[] spans,ParagraphShapingSettings settings,
        FormTextLayoutBudget aggregateBudget,int[] ends,int endCount)
    {
        string text=stylePlan.Text;var budget=aggregateBudget;budget.Check();
        if(settings.Direction==ParagraphBidiDirection.RightToLeft||spans.Length!=stylePlan.Runs.Length)throw c.Unsupported();
        if(text.Length>settings.MaxInputCodeUnits)throw budget.Limit("MaxTextCodeUnitsPerRun");
        if(spans.Length>settings.MaxSpans)throw budget.Limit("MaxFontSpans");
        if(endCount<0||endCount>ends.Length||text.Length==0&&endCount!=0||text.Length!=0&&endCount==0)throw c.Malformed();
        int previous=0;
        for(int i=0;i<endCount;i++)
        {
            budget.Work(1);int end=ends[i];if(end<=previous||end>text.Length)throw c.Malformed();
            if(end<text.Length&&text[end-1]=='\r'&&text[end]=='\n')throw c.Unsupported();previous=end;
        }
        if(previous!=text.Length)throw c.Malformed();
        previous=0;
        for(int i=0;i<spans.Length;i++)
        {
            budget.Work(1);var span=spans[i];var literal=stylePlan.Runs[i];int index=span.FontDescriptorIndex;
            if(span.Utf16Start!=previous||span.Utf16Length<=0||span.Utf16Length>text.Length-previous
                ||span.Utf16Start!=literal.Utf16Start||span.Utf16Length!=literal.Utf16Length)throw c.Malformed();
            previous+=span.Utf16Length;
            if(span.Profile!=ParagraphShapingProfile.Latin||span.FallbackIndices is {Length:>0})throw c.Unsupported();
            var font=literal.Font;
            if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("A live same-builder face is required.","options");
            if((uint)index>=(uint)actualFonts.Length||actualFonts[index].FontIndex!=index
                ||!ReferenceEquals(actualFonts[index].Program,font.ProgramBytes))throw c.Malformed();
            if(font.Unicode is not null||font.Options.EmbeddingMode!=PdfFontEmbeddingMode.Full||font.Metrics is not { } metrics
                ||metrics.Glyphs.Length!=95||metrics.Widths.Length!=95)throw c.Unsupported();
        }
        if(previous!=text.Length)throw c.Malformed();
        int glyphCount=0,runCount=0,spanIndex=0,boundary=0,lastSpan=-1;
        for(int at=0;at<text.Length;at++)
        {
            budget.Work(1);while(boundary<endCount&&at>=ends[boundary]){budget.Work(1);boundary++;lastSpan=-1;}
            while(spanIndex<spans.Length&&at>=spans[spanIndex].Utf16Start+spans[spanIndex].Utf16Length){budget.Work(1);spanIndex++;}
            char scalar=text[at];
            if(scalar is '\r' or '\n')
            {
                int end=scalar=='\r'&&at+1<text.Length&&text[at+1]=='\n'?at+2:at+1;
                int point=boundary;while(point<endCount&&ends[point]<end){budget.Work(1);point++;}
                if(point==endCount||ends[point]!=end)throw c.Unsupported();
                lastSpan=-1;continue;
            }
            if(scalar is <' ' or >'~')throw c.Unsupported();
            glyphCount++;if(lastSpan!=spanIndex){runCount++;lastSpan=spanIndex;}
        }
        int lineCount=text.Length==0?1:checked(endCount+(text[^1] is '\r' or '\n'?1:0));
        if(glyphCount>settings.MaxOutputGlyphs)throw budget.Limit("MaxOutputGlyphs");
        if(runCount>settings.MaxRuns)throw budget.Limit("MaxRuns");if(lineCount>settings.MaxLines)throw budget.Limit("MaxLines");
        budget.Observe(glyphCount,runCount,lineCount);
        long storage=0;
        try
        {
            Reserve(128);
            var glyphs=Allocate<ParagraphShapingGlyph>(glyphCount);var runs=Allocate<ParagraphShapingRun>(runCount);
            var lines=Allocate<ParagraphShapingLine>(lineCount);var visual=Allocate<int>(runCount);
            int glyphAt=0,runAt=0,start=0;spanIndex=0;
            for(int lineIndex=0;lineIndex<lineCount;lineIndex++)
            {
                budget.Work(1);int end=lineIndex<endCount?ends[lineIndex]:text.Length,firstRun=runAt;
                decimal pen=0,ascent=0,descent=0;int activeSpan=-1,runStart=0,runEnd=0,firstGlyph=0;
                decimal runX=0;
                for(int at=start;at<end;at++)
                {
                    budget.Work(1);char scalar=text[at];
                    while(spanIndex<spans.Length&&at>=spans[spanIndex].Utf16Start+spans[spanIndex].Utf16Length){budget.Work(1);spanIndex++;}
                    if(scalar is '\r' or '\n'){CloseRun();continue;}
                    if(activeSpan!=spanIndex)
                    {
                        CloseRun();settings.ObserveFontTrial?.Invoke();budget.FontTrial();activeSpan=spanIndex;
                        runStart=at;runEnd=at;firstGlyph=glyphAt;runX=pen;
                    }
                    var metrics=stylePlan.Runs[spanIndex].Font.Metrics!;ushort gid=metrics.Glyphs[scalar-32];
                    decimal advance=SerializedMetric(metrics.Widths[scalar-32]);
                    if(gid==0||advance<0)throw c.Unsupported();
                    glyphs[glyphAt++]=new(spans[spanIndex].FontDescriptorIndex,gid,at,1,0,pen,0,advance,0);
                    pen=checked(pen+advance);if(pen>16777216m)throw budget.Limit("ParagraphCoordinateLimit");runEnd=at+1;
                    ascent=Math.Max(ascent,SerializedMetric(metrics.Ascent));descent=Math.Min(descent,SerializedMetric(metrics.Descent));
                }
                CloseRun();lines[lineIndex]=new(start,end-start,0,firstRun,runAt-firstRun,pen,ascent,descent);start=end;

                void CloseRun()
                {
                    if(activeSpan<0)return;budget.Work(1);
                    runs[runAt]=new(runStart,runEnd-runStart,lineIndex,0,ParagraphShapingProfile.Latin,
                        spans[activeSpan].FontDescriptorIndex,firstGlyph,glyphAt-firstGlyph,runX,pen-runX,0,PdfParagraphFontSelectionReason.Primary);
                    visual[runAt]=runAt;runAt++;activeSpan=-1;
                }
            }
            if(glyphAt!=glyphCount||runAt!=runCount)throw new InvalidOperationException("The basic rich plan count changed.");
            var result=new FormBasicRichShape(glyphs,runs,lines,visual,budget,storage);storage=0;return result;
        }
        finally{if(storage!=0)budget.Release(storage);}

        void Reserve(long amount){budget.Reserve(amount);storage=checked(storage+amount);}
        T[] Allocate<T>(int length)where T:struct
        {Reserve(checked((24L+(long)length*Unsafe.SizeOf<T>()+7)&~7L));budget.Work(length);return new T[length];}
    }
}
