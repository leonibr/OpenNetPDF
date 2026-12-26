using System.Globalization;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The two actual admitted sources are I29 shaped glyphs and the existing
    // Full/basic Latin metrics plan. A basic plan does not claim I29 admission.
    private interface IFormRichShape : IDisposable
    {
        ReadOnlySpan<ParagraphShapingGlyph> Glyphs {get;}
        ReadOnlySpan<ParagraphShapingRun> Runs {get;}
        ReadOnlySpan<ParagraphShapingLine> Lines {get;}
        ReadOnlySpan<int> VisualRunIndices {get;}
    }
    private sealed class FormRichParagraphShape(ParagraphShapingResult result,FormTextLayoutBudget budget) : IFormRichShape
    {
        private ParagraphShapingResult? value=result;
        private ParagraphShapingResult Value=>value??throw new ObjectDisposedException(nameof(FormRichParagraphShape));
        public ReadOnlySpan<ParagraphShapingGlyph> Glyphs=>Value.Glyphs;
        public ReadOnlySpan<ParagraphShapingRun> Runs=>Value.Runs;
        public ReadOnlySpan<ParagraphShapingLine> Lines=>Value.Lines;
        public ReadOnlySpan<int> VisualRunIndices=>Value.VisualRunIndices;
        public void Dispose(){if(value is null)return;try{value.Dispose();}finally{value=null;budget.Release(64);}}
    }
    private readonly record struct FormRichGlyphPlacement(int GlyphIndex,int StyleIndex,int LineIndex,decimal X,decimal Y);
    private readonly record struct FormRichDecoration(decimal X,decimal Y,decimal Width,decimal Thickness,int StyleIndex);
    private sealed class FormRichLayoutResult : IDisposable
    {
        private IFormRichShape? shaped;
        internal IFormRichShape Shaped=>shaped??throw new ObjectDisposedException(nameof(FormRichLayoutResult));
        internal readonly FormRichStylePlan Style;
        internal readonly FormRichGlyphPlacement[] Glyphs;
        internal readonly FormRichDecoration[] Decorations;
        internal readonly decimal Width,Height;
        private readonly FormTextLayoutBudget budget;private readonly long storage;
        internal FormRichLayoutResult(IFormRichShape shaped,FormRichStylePlan style,FormRichGlyphPlacement[] glyphs,
            FormRichDecoration[] decorations,decimal width,decimal height,FormTextLayoutBudget budget,long storage)
        {this.shaped=shaped;Style=style;Glyphs=glyphs;Decorations=decorations;Width=width;Height=height;this.budget=budget;this.storage=storage;}
        public void Dispose(){if(shaped is null)return;try{shaped.Dispose();}finally{shaped=null;budget.Release(storage);}}
    }

    // Descriptor spans must preserve every resolved rich face boundary. The
    // caller supplies admitted actual-font ink and retains its staged CID/font
    // plans; this helper neither encodes glyphs nor publishes owner state.
    private FormRichLayoutResult PlanFormRichLayout(FormAppearanceCandidate c,FormRichStylePlan style,
        ParagraphShapingFont[] fonts,ParagraphShapingStyle[] spans,ParagraphShapingSettings settings,
        FormTextLayoutBudget budget,decimal width,decimal height,Func<int,ushort,FormTextGlyphBounds> ink,
        Func<FormTextInkBox,bool>? nativeFit=null,Func<int[],int,IFormRichShape>? composeActual=null)
    {
        if(width<=0||height<=0||spans.Length!=style.Runs.Length)throw c.Unsupported();
        for(int i=0;i<spans.Length;i++)
        {
            budget.Work(1);if(spans[i].Utf16Start!=style.Runs[i].Utf16Start||spans[i].Utf16Length!=style.Runs[i].Utf16Length)throw c.Unsupported();
        }
        const long fixedStorage=2048;budget.Reserve(fixedStorage);long scratch=fixedStorage;
        ParagraphLineBreakResult? opportunities=null;IFormRichShape? final=null;long outputStorage=0;
        try
        {
            string text=style.Text;int[] ends=Allocate<int>(checked(text.Length+1));
            opportunities=ParagraphLineBreaking.Analyze(text,settings.MaxInputCodeUnits,budget.Work,budget.Reserve,budget.Release,budget.Check);
            var previous=settings.ObserveFontTrial;
            var observed=settings with{ObserveFontTrial=()=>{previous?.Invoke();budget.FontTrial();}};
            int count=0,start=0;
            while(start<text.Length)
            {
                budget.Work(1);int stop=text.Length;
                foreach(var point in opportunities.Breaks){budget.Work(1);if(point.Mandatory&&point.Utf16Offset>start){stop=point.Utf16Offset;break;}}
                int selected=-1;
                for(int i=opportunities.Breaks.Length-1;i>=0;i--)
                {
                    budget.Work(1);int candidate=opportunities.Breaks[i].Utf16Offset;if(candidate<=start||candidate>stop)continue;
                    ends[count]=candidate;int trialCount=count+1;
                    foreach(var point in opportunities.Breaks){budget.Work(1);if(point.Mandatory&&point.Utf16Offset>candidate)ends[trialCount++]=point.Utf16Offset;}
                    IFormRichShape? trial=null;
                    try
                    {
                        try{trial=Compose(trialCount);}catch(PdfParagraphLineBreakException split)when(split.Utf16Offset==candidate){continue;}
                        int line=FindLine(trial,start,candidate);
                        if(Measure(trial,line,out _,out _,out _)){selected=candidate;break;}
                    }
                    finally{trial?.Dispose();}
                }
                if(selected<0)throw c.Unsupported();ends[count++]=selected;start=selected;
                if(count>settings.MaxLines)throw budget.Limit("MaxLines");
            }
            final=Compose(count);
            decimal ascent=0,descent=0;
            for(int i=0;i<final.Lines.Length;i++)
            {
                if(!Measure(final,i,out _,out decimal a,out decimal d))throw c.Unsupported();
                ascent=Math.Max(ascent,a);descent=Math.Min(descent,d);
            }
            decimal step=(ascent-descent)*1.2m;
            if(ascent-descent+Math.Max(0,final.Lines.Length-1)*step>height)throw c.Unsupported();
            long needed=checked(256+Bytes<FormRichGlyphPlacement>(final.Glyphs.Length)+Bytes<FormRichDecoration>(checked(final.Glyphs.Length*2)));
            budget.Reserve(needed);outputStorage=needed;budget.Work(final.Glyphs.Length*3L);
            var placements=new FormRichGlyphPlacement[final.Glyphs.Length];var decorations=new FormRichDecoration[checked(final.Glyphs.Length*2)];int decorationCount=0;
            for(int lineIndex=0;lineIndex<final.Lines.Length;lineIndex++)
            {
                Measure(final,lineIndex,out decimal advance,out _,out _);
                var line=final.Lines[lineIndex];int lineStyle=StyleIndex(line.Utf16Start);
                decimal x=Align(advance,style.Runs.Length==0?PdfFormQuadding.Left:style.Runs[lineStyle].Quadding),baseline=height-ascent-lineIndex*step;
                decimal pen=0;
                for(int visual=0;visual<line.RunCount;visual++)
                {
                    budget.Work(1);var run=final.Runs[final.VisualRunIndices[line.FirstVisualRun+visual]];decimal normalizedPen=run.X;
                    for(int g=run.FirstGlyph;g<run.FirstGlyph+run.GlyphCount;g++)
                    {
                        budget.Work(1);var glyph=final.Glyphs[g];int index=StyleIndex(glyph.Utf16Start);var literal=style.Runs[index];decimal scale=literal.Size/1000m;
                        decimal gx=Round(x+pen+(glyph.X-normalizedPen)*scale),gy=Round(baseline+literal.Baseline+glyph.Y*scale);
                        placements[g]=new(g,index,lineIndex,gx,gy);
                        var bounds=ink(glyph.FontIndex,glyph.GlyphId);
                        if(!bounds.Empty)RequireFit(new(gx+bounds.Box.Left*scale,gy+bounds.Box.Bottom*scale,gx+bounds.Box.Right*scale,gy+bounds.Box.Top*scale));
                        decimal delta=glyph.XAdvance*scale;if(delta<0)throw c.Unsupported();
                        if(literal.Underline)Decorate(Round(x+pen),Round(baseline+literal.Baseline-literal.Size*.12m),delta,literal.Size,index);
                        if(literal.LineThrough)Decorate(Round(x+pen),Round(baseline+literal.Baseline+literal.Size*.3m),delta,literal.Size,index);
                        pen+=delta;normalizedPen+=glyph.XAdvance;
                    }
                }
            }
            // Keep the precharged capacity: unused slots have Width=0 and emit
            // nothing, avoiding a second retained array/copy during publication.
            var result=new FormRichLayoutResult(final,style,placements,decorations,width,height,budget,outputStorage);
            final=null;outputStorage=0;return result;

            T[] Allocate<T>(int n)where T:struct
            {long bytes=Bytes<T>(n);budget.Reserve(bytes);scratch+=bytes;budget.Work(n);return new T[n];}
            IFormRichShape Compose(int n)
            {
                // A basic callback must fund its own actual trials, output
                // totals, arrays and metrics under this same operation budget.
                if(composeActual is not null)return composeActual(ends,n);
                var shaped=ParagraphShaping.Compose(text,fonts,spans,ends.AsSpan(0,n),observed,budget.Work,budget.Reserve,budget.Release,budget.Check);
                bool wrapperFunded=false;
                try{budget.Observe(shaped);budget.Reserve(64);wrapperFunded=true;return new FormRichParagraphShape(shaped,budget);}
                catch{try{shaped.Dispose();}finally{if(wrapperFunded)budget.Release(64);}throw;}
            }
            int StyleIndex(int offset)
            {
                for(int i=0;i<style.Runs.Length;i++){budget.Work(1);var r=style.Runs[i];if(offset>=r.Utf16Start&&offset<r.Utf16Start+r.Utf16Length)return i;}
                return Math.Max(0,style.Runs.Length-1);
            }
            decimal Align(decimal advance,PdfFormQuadding quadding)=>quadding==PdfFormQuadding.Center?(width-advance)/2:quadding==PdfFormQuadding.Right?width-advance:0;
            bool Measure(IFormRichShape shaped,int lineIndex,out decimal advance,out decimal a,out decimal d)
            {
                var line=shaped.Lines[lineIndex];advance=0;a=0;d=0;
                for(int visual=0;visual<line.RunCount;visual++)
                {
                    budget.Work(1);var run=shaped.Runs[shaped.VisualRunIndices[line.FirstVisualRun+visual]];
                    for(int g=run.FirstGlyph;g<run.FirstGlyph+run.GlyphCount;g++)
                    {
                        budget.Work(1);var glyph=shaped.Glyphs[g];var literal=style.Runs[StyleIndex(glyph.Utf16Start)];var font=fonts[glyph.FontIndex];
                        decimal scale=literal.Size/font.UnitsPerEm;
                        a=Math.Max(a,font.Ascent*scale+literal.Baseline);d=Math.Min(d,font.Descent*scale+literal.Baseline);
                        if(glyph.YAdvance!=0||glyph.XAdvance<0)throw c.Unsupported();advance+=glyph.XAdvance*literal.Size/1000m;
                    }
                }
                if(line.RunCount==0&&style.Runs.Length!=0)
                {
                    int index=StyleIndex(line.Utf16Start);var literal=style.Runs[index];var font=fonts[spans[index].FontDescriptorIndex];
                    a=font.Ascent*literal.Size/font.UnitsPerEm+literal.Baseline;d=font.Descent*literal.Size/font.UnitsPerEm+literal.Baseline;
                }
                if(advance>width)return false;
                decimal x=Align(advance,style.Runs.Length==0?PdfFormQuadding.Left:style.Runs[StyleIndex(line.Utf16Start)].Quadding),pen=0;
                for(int visual=0;visual<line.RunCount;visual++)
                {
                    var run=shaped.Runs[shaped.VisualRunIndices[line.FirstVisualRun+visual]];decimal normalizedPen=run.X;
                    for(int g=run.FirstGlyph;g<run.FirstGlyph+run.GlyphCount;g++)
                    {
                        budget.Work(1);var glyph=shaped.Glyphs[g];var literal=style.Runs[StyleIndex(glyph.Utf16Start)];decimal scale=literal.Size/1000m;
                        var bounds=ink(glyph.FontIndex,glyph.GlyphId);decimal origin=Round(x+pen+(glyph.X-normalizedPen)*scale);
                        if(!bounds.Empty&&(origin+bounds.Box.Left*scale<0||origin+bounds.Box.Right*scale>width))return false;
                        pen+=glyph.XAdvance*scale;normalizedPen+=glyph.XAdvance;
                    }
                }
                return true;
            }
            void Decorate(decimal x,decimal y,decimal extent,decimal size,int index)
            {
                if(extent==0)return;decimal thickness=Round(Math.Max(.05m,size/20m));extent=Round(extent);
                RequireFit(new(x,y-thickness/2,x+extent,y+thickness/2));
                budget.Work(1);decorations[decorationCount++]=new(x,y,extent,thickness,index);
            }
            void RequireFit(FormTextInkBox box)
            {budget.Work(8);if(box.Left<0||box.Right>width||box.Bottom<0||box.Top>height||nativeFit is not null&&!nativeFit(box))throw c.Unsupported();}
        }
        finally{try{final?.Dispose();opportunities?.Dispose();}finally{if(outputStorage!=0)budget.Release(outputStorage);budget.Release(scratch);}}
        static long Bytes<T>(int n)where T:struct=>checked((24L+(long)n*Unsafe.SizeOf<T>()+7)&~7L);
        static int FindLine(IFormRichShape shaped,int start,int end)
        {for(int i=0;i<shaped.Lines.Length;i++){var line=shaped.Lines[i];if(line.Utf16Start==start&&line.Utf16Start+line.Utf16Length==end)return i;}throw new InvalidOperationException("The actual rich line did not match its boundary.");}
        static decimal Round(decimal value)=>decimal.Round(value,6,MidpointRounding.AwayFromZero);
    }

    // The callback is the owner's actual staged font/CID encoder. It receives
    // original shaped GID/source clusters and absolute positions; this iterator
    // never invents character codes or selects a second font.
    private IEnumerable<string> EmitFormRichLayout(FormAppearanceCandidate c,FormRichLayoutResult plan,
        Func<FormRichGlyphPlacement,IEnumerable<string>> emitGlyph)
    {
        yield return "q\n0 0 "+F(plan.Width)+" "+F(plan.Height)+" re W n\n";
        foreach(var placement in plan.Glyphs)
        {
            c.Node();var style=plan.Style.Runs[placement.StyleIndex];
            yield return F(style.Red)+" "+F(style.Green)+" "+F(style.Blue)+" rg\n";
            foreach(string fragment in emitGlyph(placement)){c.Work(fragment.Length);yield return fragment;}
        }
        foreach(var decoration in plan.Decorations)
        {
            c.Work();if(decoration.Width==0)continue;var style=plan.Style.Runs[decoration.StyleIndex];
            yield return F(style.Red)+" "+F(style.Green)+" "+F(style.Blue)+" RG\n"+F(decoration.Thickness)+" w\n0 J\n"+
                F(decoration.X)+" "+F(decoration.Y)+" m\n"+F(decoration.X+decoration.Width)+" "+F(decoration.Y)+" l S\n";
        }
        yield return "Q\n";
        string F(decimal value){c.Work(64);return SerializedMetric(value).ToString("0.######",CultureInfo.InvariantCulture);}
    }
}
