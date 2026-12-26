using System.Buffers.Binary;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void SvgValidateTextBinding(PdfFont font)
    {EnterOperation(access: AuthorizationAccess.Facts);try{ThrowIfDisposed();if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Font belongs to a different builder.");_=font.Program;}finally{ExitOperation();}}
    internal SvgTextFontMetrics SvgTextMetrics(PdfFont font,Action<long> work,Action check)
    {
        EnterOperation(access: AuthorizationAccess.Facts);try
        {ThrowIfDisposed();check();if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Font belongs to a different builder.");
            int head=SvgTextTable(font.Program,0x68656164,54,work);if(head<0)throw new PdfException("UnsupportedFeature","ImportSvgText",featureId:"PDF-013");
            return SvgReadTextMetrics(font,BinaryPrimitives.ReadUInt16BigEndian(font.Program[(head+18)..]),work);}
        finally{ExitOperation();}
    }
    internal SvgTextShape SvgShape(string text,SvgTextFontSpan[] spans,int[] ligatureBoundaries,bool rtl,bool kerning,bool ligatures,
        int maxGlyphs,Action<long> charge,Action<long> reserve,Action<long> release,Action check,CancellationToken token)
    {
        using var op=PatternOperation.Begin(this,"ImportSvgText",token, AuthorizationAccess.Facts);
        void Work(long n){charge(n);op.Charge(n);check();}
        void Reserve(long n){reserve(n);op.Reserve(n);}
        void Release(long n){release(n);op.Release(n);}
        Work(text.Length+32L);RequireCapacity(options.MaxTextCodeUnitsPerRun,text.Length,"MaxTextCodeUnitsPerRun",op.Name);
        if(spans.Length>256)throw ContentLimit("MaxFontSpans",op.Name);
        int capacity=0;foreach(var span in spans){Work(1);if(span.Fallbacks.Length>7)throw ContentLimit("MaxFontCandidates",op.Name);capacity+=1+span.Fallbacks.Length;}
        Reserve(1024L+512L*capacity+64L*spans.Length);
        var fonts=new ParagraphShapingFont[capacity];var styles=new ParagraphShapingStyle[spans.Length];var declared=new PdfFont[capacity];int fontCount=0;
        var metrics=new SvgTextFontMetrics[capacity];var temporary=new UnicodeTrueTypeValidationResult?[capacity];
        try
        {
            for(int i=0;i<spans.Length;i++)
            {
                Work(16);var span=spans[i];int primary=Admit(span.Font);Reserve(64L+4L*span.Fallbacks.Length);var fallback=new int[span.Fallbacks.Length];
                for(int j=0;j<fallback.Length;j++){Work(1);fallback[j]=Admit(span.Fallbacks.Span[j]);}
                styles[i]=new(span.Start,span.Length,primary,(ParagraphShapingProfile)span.Profile,fallback,span.Kerning);
            }
            int Admit(PdfFont font)
            {
                for(int index=0;index<fontCount;index++){Work(1);if(ReferenceEquals(font,declared[index]))return index;}
                if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Font belongs to a different builder.");
                if(font.Metrics?.IsCff!=false)throw new PdfException("UnsupportedFeature",op.Name,featureId:"PDF-013");
                int i=fontCount++;declared[i]=font;
                var metadata=font.Unicode??(temporary[i]=UnicodeTrueTypeValidation.Validate(font.ProgramBytes,font.Length,font.Options,op.Name,Work,Reserve,Release,op.Check));
                var f=metadata.Facts;
                if(f.CapHeight is null||f.EstimatedStemV is null)throw new PdfException("UnsupportedFeature",op.Name,featureId:"PDF-013");
                fonts[i]=new(i,font.ProgramBytes,f.UnitsPerEm,f.Ascent,f.Descent);
                metrics[i]=SvgReadTextMetrics(font,f.UnitsPerEm,Work);
                return i;
            }
            var settings=new ParagraphShapingSettings{Direction=rtl?ParagraphBidiDirection.RightToLeft:ParagraphBidiDirection.LeftToRight,
                StandardLigatures=ligatures,Kerning=kerning,LigatureBoundaries=ligatureBoundaries,MaxInputCodeUnits=options.MaxTextCodeUnitsPerRun,MaxOutputGlyphs=Math.Min(8192,maxGlyphs)};
            using var shaped=ParagraphShaping.Compose(text,fonts.AsSpan(0,fontCount),styles,[],settings,Work,Reserve,Release,op.Check);
            reserve(128L+192L*shaped.Glyphs.Length);Work(shaped.Glyphs.Length);
            var output=new SvgTextShapedGlyph[shaped.Glyphs.Length];
            for(int i=0;i<output.Length;i++)
            {
                Work(32);var g=shaped.Glyphs[i];var font=declared[g.FontIndex];
                var metadata=font.Unicode??temporary[g.FontIndex]!;
                decimal cellAdvance=metadata.AdvanceUnits(g.GlyphId)*1000m/fonts[g.FontIndex].UnitsPerEm;
                output[i]=new(font,g.GlyphId,g.Utf16Start,g.Utf16Length,g.Level,g.X,g.Y,g.XAdvance,g.X,cellAdvance);
            }
            foreach(var run in shaped.Runs)
            {
                decimal pen=run.X;for(int i=run.FirstGlyph;i<run.FirstGlyph+run.GlyphCount;i++)
                {Work(1);output[i]=output[i] with{Origin=pen};pen+=output[i].Advance;}
            }
            // Output arrays belong to the optional importer, not the builder.
            // Its budget already owns their lifetime; Core scratch is rolled back.
            reserve(64L+384L*fontCount);var resultMetrics=new SvgTextFontMetrics[fontCount];Work(fontCount);Array.Copy(metrics,resultMetrics,fontCount);
            decimal advance=shaped.Lines.Length==0?0:shaped.Lines[0].Advance;
            return new(output,resultMetrics,advance);
        }
        finally{foreach(var value in temporary)value?.Dispose();}
    }

    private static SvgTextFontMetrics SvgReadTextMetrics(PdfFont font,int upm,Action<long> work)
    {
        var data=font.Program;int post=SvgTextTable(data,0x706f7374,12,work),os=SvgTextTable(data,0x4f532f32,30,work);
        decimal scale=1000m/upm;decimal? underline=null,thickness=null,strike=null,strikeThickness=null,xheight=null;
        if(post>=0){underline=S(post+8)*scale;thickness=S(post+10)*scale;}
        if(os>=0){strike=S(os+28)*scale;strikeThickness=S(os+26)*scale;}
        int os2=SvgTextTable(data,0x4f532f32,88,work);
        if(os2>=0&&BinaryPrimitives.ReadUInt16BigEndian(data[os2..])>=2)xheight=S(os2+86)*scale;
        decimal? sub=os>=0?S(os+16)*scale:null,super=os>=0?S(os+24)*scale:null;
        var m=font.Metrics!;return new(font,upm,m.Ascent,m.Descent,xheight,underline,thickness,strike,strikeThickness,sub,super);
        short S(int at){work(2);return BinaryPrimitives.ReadInt16BigEndian(font.Program[at..]);}
    }
    private static int SvgTextTable(ReadOnlySpan<byte> data,uint tag,int minimum,Action<long> work)
    {
        work(2);int count=BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        for(int i=0;i<count;i++)
        {
            work(8);int at=12+16*i;if(BinaryPrimitives.ReadUInt32BigEndian(data[at..])!=tag)continue;
            uint offset=BinaryPrimitives.ReadUInt32BigEndian(data[(at+8)..]),length=BinaryPrimitives.ReadUInt32BigEndian(data[(at+12)..]);
            return length>=minimum&&offset<=data.Length&&length<=data.Length-offset?(int)offset:-1;
        }
        return -1;
    }
}
