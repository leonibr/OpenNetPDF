namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private static void ValidateTextStyle(Style style,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;
        if(style.WritingMode is not("lr-tb" or "rl-tb" or "lr" or "rl"))throw b.Unsupported("SvgVerticalText");
        if(style.FontStretch!="normal")throw b.Unsupported("SvgFontStretch");
        if(style.FontSizeAdjust!="none")throw b.Unsupported("SvgFontSizeAdjust");
        if(MarkerAngle(style.GlyphOrientation,b)!=0)throw b.Unsupported("SvgTextGlyphOrientation");
        if(style.DominantBaseline is not("auto" or "use-script" or "no-change" or "reset-size" or "ideographic" or "alphabetic" or "hanging" or "mathematical" or "central" or "middle" or "text-after-edge" or "text-before-edge"))throw b.Malformed("SvgTextBaseline");
        if(style.AlignmentBaseline is not("auto" or "baseline" or "before-edge" or "text-before-edge" or "middle" or "central" or "after-edge" or "text-after-edge" or "ideographic" or "alphabetic" or "hanging" or "mathematical"))throw b.Malformed("SvgTextBaseline");
        if(style.BaselineShift is not("baseline" or "sub" or "super"))_=ResolveLength(style.BaselineShift,Axis.Font,viewport,style,b,context.Builder,context.Bindings);
        foreach(string value in new[]{style.LetterSpacing,style.WordSpacing})
        {b.Work(value.Length+1L);if(value!="normal")_=ResolveLength(value,Axis.X,viewport,style,b,context.Builder,context.Bindings);}
        if(style.Kerning!="auto")_=ResolveLength(style.Kerning,Axis.X,viewport,style,b,context.Builder,context.Bindings);
        b.Work(style.Decoration.Length);b.Reserve(128L+16L*style.Decoration.Length);var words=style.Decoration.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);int seen=0;
        foreach(var word in words)
        {
            b.Work(1);int bit=word switch{"none"=>1,"underline"=>2,"overline"=>4,"line-through"=>8,"blink"=>throw b.Unsupported("SvgTextDecorationBlink"),_=>throw b.Malformed("SvgTextDecoration")};
            if((seen&bit)!=0||bit==1&&words.Length!=1)throw b.Malformed("SvgTextDecoration");seen|=bit;
        }
        if(seen==0)throw b.Malformed("SvgTextDecoration");
    }
    private static void PrepareTextDecorations(List<TextFrame> frames,SvgTextFontMetrics[] metrics,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;foreach(var frame in frames)
        {
            b.Work(8);if(!ReferenceEquals(frame.DecorationOwner,frame)||frame.Suppressed||frame.Style.FontSize==0)continue;
            var style=frame.Style;var font=TextFont(style,context);SvgTextFontMetrics? found=null;
            foreach(var metric in metrics){b.Work(1);if(ReferenceEquals(metric.Font,font)){found=metric;break;}}
            var facts=found??context.Builder.SvgTextMetrics(font,b.Work,b.Check);double baseline=TextBaseline(style,facts,viewport,context);
            b.Reserve(512L+16L*style.Decoration.Length);var words=style.Decoration.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);var specs=new TextDecorationSpec[words.Length];int index=0;
            foreach(var word in words)
            {
                b.Work(16);decimal position,thickness;
                if(word=="underline"){position=facts.UnderlinePosition??throw b.Unsupported("SvgTextDecorationMetrics");thickness=facts.UnderlineThickness??throw b.Unsupported("SvgTextDecorationMetrics");}
                else if(word=="line-through"){position=facts.StrikePosition??throw b.Unsupported("SvgTextDecorationMetrics");thickness=facts.StrikeThickness??throw b.Unsupported("SvgTextDecorationMetrics");}
                else{position=facts.Ascent;thickness=facts.UnderlineThickness??throw b.Unsupported("SvgTextDecorationMetrics");}
                if(thickness<=0)throw b.Unsupported("SvgTextDecorationMetrics");double y=baseline-(double)position*style.FontSize/1000,t=(double)thickness*style.FontSize/2000;
                specs[index++]=new(y-t,y+t,word=="line-through");
            }
            frame.Decorations=specs;
        }
    }
    private static void PrepareClusterDecorations(TextCluster cluster,ResourceContext context)
    {
        var b=context.Budget;if(!cluster.Present||cluster.Scalar.Frame.Suppressed||!cluster.Scalar.Frame.Style.Visible||cluster.Scalar.Frame.DecorationOwner is not { } owner)return;
        foreach(var spec in owner.Decorations)
        {
            b.Work(16);b.Reserve(128);var geometry=new List<SvgNativeCommand>();
            if(cluster.Scalar.Frame.Path is { } path)
            {
                double start=Math.Clamp(Math.Min(cluster.PathStart,cluster.PathEnd),0,path.PathMeasure!.TotalLength),end=Math.Clamp(Math.Max(cluster.PathStart,cluster.PathEnd),0,path.PathMeasure.TotalLength);
                if(start==end)continue;
                path.PathMeasure.AppendDecoration(start,end,cluster.PathNormal+spec.Top,cluster.PathNormal+spec.Bottom,b,geometry);
            }
            else
            {
                double x0=cluster.X,x1=cluster.X+cluster.DecorationAdvance,y0=cluster.Y+spec.Top,y1=cluster.Y+spec.Bottom;
                b.Add(geometry,new(SvgNativeVerb.Move,b.Number(x0),b.Number(y0)));b.Add(geometry,new(SvgNativeVerb.Line,b.Number(x1),b.Number(y0)));
                b.Add(geometry,new(SvgNativeVerb.Line,b.Number(x1),b.Number(y1)));b.Add(geometry,new(SvgNativeVerb.Line,b.Number(x0),b.Number(y1)));b.Add(geometry,new(SvgNativeVerb.Close));
            }
            var bounds=SvgPaintBounds.Calculate(geometry,b,includePath:true);
            if(owner.Style.Stroke.Enabled&&!bounds.Empty)
            {double radius=(double)owner.Style.Width/2*Math.Max((double)owner.Style.Miter,Math.Sqrt(2));bounds=new(bounds.Left-radius,bounds.Bottom-radius,bounds.Right+radius,bounds.Top+radius);}
            cluster.DecorationBounds=cluster.DecorationBounds.Union(bounds);TextAdd(cluster.DecorationPaths,new(geometry,spec.After),8,b);
        }
    }
    private sealed class TextOutlineBudget(SvgImportBudget budget):IPdfRenderBudget
    {
        private long points,segments;
        public void Check()=>budget.Check();public void Work(long n)=>budget.Work(n);
        public void Reserve(long n)=>budget.Reserve(n);public void Release(long n)=>budget.Release(n);
        public void GlyphPoints(long n){budget.Work(n);if(n<0||n>4L*budget.Options.MaxPathSegments-points)throw budget.Limit("MaxPathSegments");points+=n;}
        public void PathSegments(long n){budget.Work(n);if(n<0||n>budget.Options.MaxPathSegments-segments)throw budget.Limit("MaxPathSegments");segments+=n;}
        public void Glyphs(long n){budget.Work(n);if(n>budget.Options.MaxGlyphs)throw budget.Limit("MaxGlyphs");}
        public void FontProgram(long n){budget.Work(n);if(n>RemainingFontProgramBytes)throw budget.Limit("MaxResourceBytes");}
        public void Decoded(long n)=>throw new InvalidOperationException("An outline cannot decode image data.");
        public void FunctionEvaluation()=>throw new InvalidOperationException("An outline cannot evaluate PDF functions.");
        public void Command()=>budget.Work(1);
        public void ResourceInvocation(int depth){budget.Work(1);if(depth>MaxResourceDepth)throw budget.Limit("MaxReferenceDepth");}
        public int MaxResourceDepth=>budget.Options.MaxReferenceDepth;public int MaxGroupDepth=>budget.Options.MaxDepth;
        public long RemainingFontProgramBytes=>33554432;
        public PdfException Limit(string name)=>budget.Limit(name);
        public PdfException Unsupported(string reason,PdfRenderSource source=default)=>budget.Unsupported(reason);
    }
    private static SvgRect TextGlyphBounds(PdfFont font,ushort glyph,int units,ResourceContext context,TextOutlineBudget adapter)
    {
        using var outline=context.Builder.SvgGlyphOutline(font,glyph,adapter,
            static(program,id,budget)=>PdfTrueTypeOutline.Read(program,id,budget,default));
        SvgRect bounds=SvgRect.None;double scale=1000d/units;
        foreach(var segment in outline.Segments)
        {
            context.Budget.Work(8);if(segment.Verb==PdfRenderPathVerb.Close)continue;
            bounds=bounds.Point(segment.End.X*scale,segment.End.Y*scale);
            if(segment.Verb is PdfRenderPathVerb.Quadratic or PdfRenderPathVerb.Cubic)bounds=bounds.Point(segment.Control1.X*scale,segment.Control1.Y*scale);
            if(segment.Verb==PdfRenderPathVerb.Cubic)bounds=bounds.Point(segment.Control2.X*scale,segment.Control2.Y*scale);
        }
        return bounds;
    }
    private static PdfFont TextFont(Style style,ResourceContext context)
        =>TextFonts(style,context)[0];
    private static PdfFont[] TextFonts(Style style,ResourceContext context)
    {
        var b=context.Budget;b.Reserve(256);var result=new List<PdfFont>(8);
        for(int i=0;i<(style.Families?.Length??1);i++)foreach(var binding in context.Bindings)
        {
            b.Work(binding.Family.Length+4L);if(binding.Weight==style.Weight&&binding.Italic==style.Italic
                &&binding.Family.Equals(style.Families is null?"serif":style.Families[i],StringComparison.OrdinalIgnoreCase))
            {
                bool duplicate=false;foreach(var font in result){b.Work(1);duplicate|=ReferenceEquals(font,binding.Font);}
                if(!duplicate){if(result.Count==8)throw b.Limit("MaxFontCandidates");result.Add(binding.Font);}break;
            }
        }
        if(result.Count==0)throw b.Unsupported("SvgFontBindingRequired");b.Reserve(64L+8L*result.Count);b.Work(result.Count);return result.ToArray();
    }
    private static PdfParagraphTextProfile TextProfile(int scalar,Style style,PdfParagraphTextProfile previous,SvgImportBudget b)
    {
        b.Work(style.Language.Length+8L);var script=ParagraphUnicode.Script(scalar,b.Work);
        if(script==ParagraphUnicodeScripts.Latin)return PdfParagraphTextProfile.Latin;
        if(script==ParagraphUnicodeScripts.Arabic)return PdfParagraphTextProfile.Arabic;
        if(script is ParagraphUnicodeScripts.Hiragana or ParagraphUnicodeScripts.Katakana)return PdfParagraphTextProfile.Japanese;
        if(script==ParagraphUnicodeScripts.Hangul)return PdfParagraphTextProfile.Korean;
        if(script==ParagraphUnicodeScripts.Han)
        {
            b.Reserve(128L+16L*style.Language.Length);string language=style.Language.ToLowerInvariant();
            if(language=="ja"||language.StartsWith("ja-",StringComparison.Ordinal))return PdfParagraphTextProfile.Japanese;
            if(language=="ko"||language.StartsWith("ko-",StringComparison.Ordinal))return PdfParagraphTextProfile.Korean;
            var tags=language.Split('-');bool hans=false,hant=false,traditionalRegion=false;
            foreach(string tag in tags){b.Work(1);hans|=tag=="hans";hant|=tag=="hant";traditionalRegion|=tag is "tw" or "hk" or "mo";}
            if(hant||!hans&&traditionalRegion)throw b.Unsupported("SvgTextLanguageProfile");
            return PdfParagraphTextProfile.ChineseSimplified;
        }
        if(script is ParagraphUnicodeScripts.Common or ParagraphUnicodeScripts.Inherited)return previous;
        throw b.Unsupported("SvgTextShapingScript");
    }
    private static double TextBaseline(Style style,SvgTextFontMetrics metric,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;string baseline=style.AlignmentBaseline=="auto"?style.DominantBaseline:style.AlignmentBaseline;
        decimal offset=baseline switch
        {
            "auto" or "alphabetic" or "baseline"=>0,
            "central"=>(metric.Ascent+metric.Descent)/2,
            "middle"=>metric.XHeight is { } x&&x>0?x/2:throw b.Unsupported("SvgTextBaselineMetrics"),
            "text-before-edge" or "before-edge"=>metric.Ascent,"text-after-edge" or "after-edge"=>metric.Descent,
            "hanging" or "mathematical" or "ideographic" or "use-script"=>throw b.Unsupported("SvgTextBaselineMetrics"),
            _=>throw b.Malformed("SvgTextBaseline")
        };
        double result=(double)offset*style.FontSize/1000;
        if(style.BaselineShift=="baseline")return result;
        if(style.BaselineShift=="sub")return result+(double)(metric.SubscriptOffset??throw b.Unsupported("SvgTextBaselineMetrics"))*style.FontSize/1000;
        if(style.BaselineShift=="super")return result-(double)(metric.SuperscriptOffset??throw b.Unsupported("SvgTextBaselineMetrics"))*style.FontSize/1000;
        return result-ResolveLength(style.BaselineShift,Axis.Font,viewport,style,b,context.Builder,context.Bindings);
    }
}
