using System.Runtime.CompilerServices;

namespace PdfLibrary;

internal readonly record struct FormTextLinePlacement(int Utf16Start,int Utf16Length,decimal X,decimal Baseline,decimal Advance);
internal readonly record struct FormTextGlyphPlacement(int GlyphIndex,int LineIndex,decimal X,decimal Baseline);

internal sealed class FormTextLayoutResult : IDisposable
{
    private ParagraphShapingResult? shaped;
    private FormTextLinePlacement[]? lines;
    private FormTextGlyphPlacement[]? glyphs;
    private FormTextLayoutBudget? budget;
    private readonly long storage;
    internal decimal FontSize {get;}
    internal ParagraphShapingResult Shaped=>shaped??throw new ObjectDisposedException(nameof(FormTextLayoutResult));
    internal ReadOnlySpan<FormTextLinePlacement> Lines=>lines??throw new ObjectDisposedException(nameof(FormTextLayoutResult));
    internal ReadOnlySpan<FormTextGlyphPlacement> Glyphs=>glyphs??throw new ObjectDisposedException(nameof(FormTextLayoutResult));
    internal FormTextLayoutResult(ParagraphShapingResult shaped,FormTextLinePlacement[] lines,FormTextGlyphPlacement[] glyphs,
        decimal size,FormTextLayoutBudget budget,long storage)
    {this.shaped=shaped;this.lines=lines;this.glyphs=glyphs;FontSize=size;this.budget=budget;this.storage=storage;}
    public void Dispose()
    {
        if(shaped is null)return;
        try{shaped.Dispose();}finally{shaped=null;lines=null;glyphs=null;budget!.Release(storage);budget=null;}
    }
}

internal static partial class FormTextLayout
{
    // The caller has already copied/authorized the value and every font/span.
    // Coordinates are in the positive inner box, before padding/MK rotation or
    // native-appearance inverse mapping. No input text or whitespace is rewritten.
    internal static FormTextLayoutResult Plan(string text,ParagraphShapingFont[] fonts,ParagraphShapingStyle[] styles,
        ParagraphShapingSettings settings,decimal width,decimal height,decimal requestedSize,PdfFormQuadding quadding,
        bool multiline,bool comb,int? maximumLength,FormTextLayoutBudget budget,Func<Exception> unsupported,
        Func<FormTextInkBox,bool>? additionalInkFit=null,FormTextClipPlane[]? autoSizeClipPlanes=null,bool explicitFontSpans=false)
    {
        ArgumentNullException.ThrowIfNull(text);ArgumentNullException.ThrowIfNull(fonts);ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(settings);ArgumentNullException.ThrowIfNull(budget);ArgumentNullException.ThrowIfNull(unsupported);
        if(width<=0||height<=0)throw unsupported();
        if(requestedSize is <0 or >1000)throw new ArgumentOutOfRangeException(nameof(requestedSize));
        if(quadding is <PdfFormQuadding.Left or >PdfFormQuadding.Right)throw new ArgumentOutOfRangeException(nameof(quadding));
        if(comb&&(multiline||maximumLength is null or <=0))throw new ArgumentException("Comb requires a positive length and a single line.");
        budget.Check();budget.Reserve(2048);
        Engine? engine=null;
        try
        {engine=new(text,fonts,styles,settings,width,height,quadding,multiline,comb,maximumLength,budget,unsupported,additionalInkFit,autoSizeClipPlanes,explicitFontSpans);return engine.Run(requestedSize);}
        catch(PdfException error) when(error.Code is "UnsupportedFeature" or "ResourceLimitExceeded")
        {
            Exception translated=error.Code=="ResourceLimitExceeded"?budget.Limit(error.LimitName??"MaxWork"):unsupported();
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;
            throw translated;
        }
        finally{if(engine is null)budget.Release(2048);else engine.Dispose();}
    }

    // Caller supplies real public-parameter diagnostics and whether an unchanged
    // native value is being regenerated. FileSelect remains ordinary literal text.
    internal static int ValidateValue(string? text,PdfFormFieldFlags flags,int? maximumLength,bool regeneration,
        FormTextLayoutBudget budget,Func<Exception> invalid,Func<Exception> unsupported)
    {
        budget.Check();
        if((flags&PdfFormFieldFlags.Password)!=0&&!string.IsNullOrEmpty(text))throw regeneration?unsupported():invalid();
        if(text is null)return 0;int count=0;
        for(int i=0;i<text.Length;i++,count++)
        {
            budget.Work(1);int scalar=text[i];
            if(char.IsHighSurrogate(text[i]))
            {budget.Work(1);if(++i>=text.Length||!char.IsLowSurrogate(text[i]))throw invalid();scalar=char.ConvertToUtf32(text[i-1],text[i]);}
            else if(char.IsLowSurrogate(text[i]))throw invalid();
            if((flags&PdfFormFieldFlags.Multiline)==0&&(ParagraphBidi.HardSeparator(scalar)||scalar is 11 or 12))throw regeneration?unsupported():invalid();
        }
        if(!regeneration&&maximumLength is { } maximum&&count>maximum)throw invalid();return count;
    }

    private sealed partial class Engine : IDisposable
    {
        private readonly string text;
        private readonly ParagraphShapingFont[] fonts;
        private readonly ParagraphShapingStyle[] styles;
        private readonly ParagraphShapingSettings settings;
        private readonly decimal width,height;
        private readonly PdfFormQuadding quadding;
        private readonly bool multiline,comb;
        private readonly int? maximum;
        private readonly FormTextLayoutBudget budget;
        private readonly Func<Exception> unsupported;
        private readonly Func<FormTextInkBox,bool>? additionalInkFit;
        private readonly FormTextClipPlane[]? autoSizeClipPlanes;
        private readonly bool explicitFontSpans;
        private long storage=2048;
        private int[] starts=[],scalars=[],ends=[];
        private bool[] graphemes=[];
        private ParagraphLineBreakResult? breaks;
        internal Engine(string text,ParagraphShapingFont[] fonts,ParagraphShapingStyle[] styles,ParagraphShapingSettings settings,
            decimal width,decimal height,PdfFormQuadding quadding,bool multiline,bool comb,int? maximum,
            FormTextLayoutBudget budget,Func<Exception> unsupported,Func<FormTextInkBox,bool>? additionalInkFit,
            FormTextClipPlane[]? autoSizeClipPlanes,bool explicitFontSpans)
        {
            this.text=text;this.fonts=fonts;this.styles=styles;this.width=width;this.height=height;this.quadding=quadding;
            this.multiline=multiline;this.comb=comb;this.maximum=maximum;this.budget=budget;this.unsupported=unsupported;this.additionalInkFit=additionalInkFit;
            this.autoSizeClipPlanes=autoSizeClipPlanes;this.explicitFontSpans=explicitFontSpans;
            var previous=settings.ObserveFontTrial;
            this.settings=settings with{ObserveFontTrial=()=>{previous?.Invoke();budget.FontTrial();}};
        }
        private T[] Allocate<T>(int count) where T:struct
        {
            if(count<0||count>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
            long bytes=Bytes<T>(count);budget.Reserve(bytes);storage+=bytes;budget.Work(count);return new T[count];
        }
        private static long Bytes<T>(int count) where T:struct=>checked((24L+(long)count*Unsafe.SizeOf<T>()+7)&~7L);
        internal FormTextLayoutResult Run(decimal size)
        {
            Analyze();
            if(size!=0)return Try(size)??throw unsupported();
            try{return AutoSize();}catch(OverflowException){throw unsupported();}
        }
        private void Analyze()
        {
            if(text.Length>settings.MaxInputCodeUnits)throw budget.Limit("MaxTextCodeUnitsPerRun");
            int count=0;for(int i=0;i<text.Length;i++,count++)
            {
                budget.Work(1);if(char.IsHighSurrogate(text[i])){budget.Work(1);if(++i>=text.Length||!char.IsLowSurrogate(text[i]))throw new ArgumentException("Invalid Unicode text.",nameof(text));}
                else if(char.IsLowSurrogate(text[i]))throw new ArgumentException("Invalid Unicode text.",nameof(text));
            }
            scalars=Allocate<int>(count);starts=Allocate<int>(count+1);graphemes=Allocate<bool>(count+1);ends=Allocate<int>(count+1);
            for(int i=0,at=0;i<count;i++)
            {
                budget.Work(1);starts[i]=at;int scalar=text[at++];if(char.IsHighSurrogate((char)scalar))scalar=char.ConvertToUtf32((char)scalar,text[at++]);scalars[i]=scalar;
                if(scalar is 11 or 12)throw unsupported(); // Named I29 control profile; never normalize to LF.
                if(!multiline&&ParagraphBidi.HardSeparator(scalar))throw unsupported();
            }
            starts[count]=text.Length;ParagraphGrapheme.GetBoundaries(scalars,graphemes,budget.Work,budget.Check);
            breaks=ParagraphLineBreaking.Analyze(text,settings.MaxInputCodeUnits,budget.Work,budget.Reserve,budget.Release,budget.Check);
            for(int i=0;i<fonts.Length;i++){budget.Work(1);if(fonts[i].FontIndex!=i)throw new ArgumentException("Font descriptor indices must match the supplied order.",nameof(fonts));}
            if(comb)
            {
                if(count>maximum!.Value)throw unsupported();
                if(styles.Length>1||styles.Length==1&&styles[0].Profile==ParagraphShapingProfile.Arabic)throw unsupported();
                for(int i=0;i<count;i++)
                {budget.Work(1);if(!graphemes[i]||ShapingUnicode.JoiningType(scalars[i],budget.Work)!=ShapingJoiningType.NonJoining||ParagraphShaping.Nonpainting(scalars[i]))throw unsupported();}
            }
        }
        private ParagraphShapingResult Compose(int count)
        {
            var result=ParagraphShaping.Compose(text,fonts,styles,ends.AsSpan(0,count),settings,budget.Work,budget.Reserve,budget.Release,budget.Check);
            try{budget.Observe(result);return result;}catch{result.Dispose();throw;}
        }
        private FormTextLayoutResult? Try(decimal size)
        {
            int count=0;
            if(multiline&&text.Length!=0)
            {
                int start=0;
                while(start<text.Length)
                {
                    budget.Work(1);int stop=text.Length;
                    foreach(var opportunity in breaks!.Breaks){budget.Work(1);if(opportunity.Utf16Offset>start&&opportunity.Mandatory){stop=opportunity.Utf16Offset;break;}}
                    int selected=-1;
                    for(int i=breaks!.Breaks.Length-1;i>=0;i--)
                    {
                        budget.Work(1);var opportunity=breaks.Breaks[i];int candidate=opportunity.Utf16Offset;
                        if(candidate>stop||candidate<=start||!GraphemeBoundary(candidate))continue;
                        ends[count]=candidate;int trialCount=count+1;
                        foreach(var next in breaks.Breaks)
                        {budget.Work(1);if(next.Mandatory&&next.Utf16Offset>candidate)ends[trialCount++]=next.Utf16Offset;}
                        ParagraphShapingResult? shaped=null;
                        try
                        {
                            try{shaped=Compose(trialCount);}
                            catch(PdfParagraphLineBreakException split) when(split.Utf16Offset==candidate){continue;}
                            int line=FindLine(shaped,start,candidate);
                            if(FitsHorizontal(shaped,line,size)){selected=candidate;break;}
                        }
                        finally{shaped?.Dispose();}
                    }
                    if(selected<0)return null;ends[count++]=selected;start=selected;
                    if(count>settings.MaxLines)throw budget.Limit("MaxLines");
                }
            }
            else if(text.Length!=0)ends[count++]=text.Length;
            ParagraphShapingResult? final=null;long resultStorage=0;
            try
            {
                final=Compose(count);
                if(!Place(final,size,out var lines,out var glyphs,out resultStorage)){final.Dispose();final=null;return null;}
                var result=new FormTextLayoutResult(final,lines!,glyphs!,size,budget,resultStorage);final=null;resultStorage=0;return result;
            }
            finally{final?.Dispose();if(resultStorage!=0)budget.Release(resultStorage);}
        }
        private bool GraphemeBoundary(int offset)
        {for(int i=0;i<starts.Length;i++){budget.Work(1);if(starts[i]==offset)return graphemes[i];}return false;}
        private int FindLine(ParagraphShapingResult shaped,int start,int end)
        {for(int i=0;i<shaped.Lines.Length;i++){budget.Work(1);var line=shaped.Lines[i];if(line.Utf16Start==start&&line.Utf16Start+line.Utf16Length==end)return i;}throw new InvalidOperationException("A shaped line did not match its requested boundary.");}
        private decimal X(decimal advance)=>Round(quadding==PdfFormQuadding.Center?(width-advance)/2:quadding==PdfFormQuadding.Right?width-advance:0);
        private bool FitsHorizontal(ParagraphShapingResult shaped,int lineIndex,decimal size)
        {
            var line=shaped.Lines[lineIndex];decimal advance=line.Advance*size/1000m;if(advance>width||advance<0)return false;
            decimal x=X(advance);
            foreach(var run in shaped.Runs)
            {
                budget.Work(1);if(run.LineIndex!=lineIndex)continue;
                for(int i=run.FirstGlyph;i<run.FirstGlyph+run.GlyphCount;i++)
                {
                    var glyph=shaped.Glyphs[i];var ink=FormTextGlyphInk.Read(fonts[glyph.FontIndex],glyph.GlyphId,budget,unsupported);if(ink.Empty)continue;
                    decimal origin=Round(x+glyph.X*size/1000m);if(origin+ink.Box.Left*size/1000m<0||origin+ink.Box.Right*size/1000m>width)return false;
                }
            }
            return true;
        }
        private void Metrics(ParagraphShapingResult shaped,int index,out decimal ascent,out decimal descent)
        {
            budget.Work(1);var line=shaped.Lines[index];ascent=line.Ascent;descent=line.Descent;if(line.RunCount!=0||fonts.Length==0)return;
            int style=styles.Length-1;for(int i=0;i<styles.Length;i++){budget.Work(1);if(line.Utf16Start<styles[i].Utf16Start+styles[i].Utf16Length){style=i;break;}}
            int font=style<0?0:styles[style].FontDescriptorIndex;ascent=fonts[font].Ascent*1000m/fonts[font].UnitsPerEm;descent=fonts[font].Descent*1000m/fonts[font].UnitsPerEm;
        }
        private bool Place(ParagraphShapingResult shaped,decimal size,out FormTextLinePlacement[]? lines,out FormTextGlyphPlacement[]? glyphs,out long owned)
        {
            lines=null;glyphs=null;owned=0;
            decimal lineHeight=0,top=decimal.MinValue,bottom=decimal.MaxValue;
            for(int i=0;i<shaped.Lines.Length;i++){Metrics(shaped,i,out var a,out var d);lineHeight=Math.Max(lineHeight,(a-d)*size/1000m*1.2m);}
            for(int i=0;i<shaped.Lines.Length;i++)
            {Metrics(shaped,i,out var a,out var d);top=Math.Max(top,a*size/1000m-i*lineHeight);bottom=Math.Min(bottom,d*size/1000m-i*lineHeight);if(!comb&&!FitsHorizontal(shaped,i,size))return false;}
            if(top-bottom>height)return false;
            decimal firstBaseline=multiline?height-top:(height-(top-bottom))/2-bottom;
            long needed=checked(256+Bytes<FormTextLinePlacement>(shaped.Lines.Length)+Bytes<FormTextGlyphPlacement>(shaped.Glyphs.Length));
            budget.Reserve(needed);owned=needed;budget.Work(shaped.Lines.Length+shaped.Glyphs.Length);
            lines=new FormTextLinePlacement[shaped.Lines.Length];glyphs=new FormTextGlyphPlacement[shaped.Glyphs.Length];
            for(int i=0;i<lines.Length;i++)
            {var line=shaped.Lines[i];decimal advance=line.Advance*size/1000m;lines[i]=new(line.Utf16Start,line.Utf16Length,X(advance),Round(firstBaseline-i*lineHeight),advance);}
            if(comb)return PlaceComb(shaped,size,lines,glyphs);
            foreach(var run in shaped.Runs)
            {
                budget.Work(1);var line=lines[run.LineIndex];
                for(int i=run.FirstGlyph;i<run.FirstGlyph+run.GlyphCount;i++)
                {budget.Work(1);var glyph=shaped.Glyphs[i];decimal x=Round(line.X+glyph.X*size/1000m),y=Round(line.Baseline+glyph.Y*size/1000m);glyphs[i]=new(i,run.LineIndex,x,y);if(!InkFit(glyph,size,x,y))return false;}
            }
            return true;
        }
        private bool PlaceComb(ParagraphShapingResult shaped,decimal size,FormTextLinePlacement[] lines,FormTextGlyphPlacement[] placements)
        {
            if(shaped.Lines.Length!=1||shaped.Glyphs.Length!=scalars.Length)return false;
            foreach(byte level in shaped.ResolvedLevels){budget.Work(1);if(level!=0)return false;}
            decimal cell=width/maximum!.Value,pen=0;
            for(int i=0;i<shaped.Glyphs.Length;i++)
            {
                budget.Work(1);var glyph=shaped.Glyphs[i];
                if(glyph.Level!=0||glyph.Utf16Start!=starts[i]||glyph.Utf16Length!=starts[i+1]-starts[i]||glyph.YAdvance!=0||glyph.XAdvance<0)return false;
                decimal advance=glyph.XAdvance*size/1000m;if(advance>cell)return false;
                decimal x=Round(i*cell+(cell-advance)/2+(glyph.X-pen)*size/1000m),y=Round(lines[0].Baseline+glyph.Y*size/1000m);
                placements[i]=new(i,0,x,y);if(!InkFit(glyph,size,x,y))return false;pen+=glyph.XAdvance;
            }
            return true;
        }
        private bool InkFit(ParagraphShapingGlyph glyph,decimal size,decimal x,decimal y)
        {
            var bounds=FormTextGlyphInk.Read(fonts[glyph.FontIndex],glyph.GlyphId,budget,unsupported);if(bounds.Empty)return true;budget.Work(8);
            var box=new FormTextInkBox(x+bounds.Box.Left*size/1000m,y+bounds.Box.Bottom*size/1000m,x+bounds.Box.Right*size/1000m,y+bounds.Box.Top*size/1000m);
            return box.Left>=0&&box.Bottom>=0&&box.Right<=width&&box.Top<=height&&(additionalInkFit is null||additionalInkFit(box));
        }
        private static decimal Round(decimal value)=>decimal.Round(value,6,MidpointRounding.AwayFromZero);
        public void Dispose(){try{breaks?.Dispose();}finally{breaks=null;budget.Release(storage);storage=0;}}
    }
}
