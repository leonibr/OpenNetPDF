namespace OpenNetPdf;

internal readonly record struct AnnotationStampGlyph(PdfFont Font,ushort GlyphId,int Utf16Start,int Utf16Length,decimal X,decimal Y);
internal sealed record AnnotationStampTextPlan(string LogicalText,AnnotationStampGlyph[] Glyphs,decimal FontSize);
internal readonly record struct AnnotationStampImagePlan(decimal X,decimal Y,decimal Width,decimal Height);

internal static class AnnotationStampLayout
{
    internal static AnnotationStampTextPlan Text(PdfDocumentBuilder owner,PdfAnnotationStampText input,PdfPageBox rectangle,
        Action<long> reserve,Action<long> work,Action<long> points,Action<long> text,
        Func<PdfFont,ushort,FormTextGlyphBounds> ink)
    {
        var paragraph=input.Paragraph;paragraph.EnsureAlive();
        if(!ReferenceEquals(paragraph.Owner,owner))throw new ArgumentException("The paragraph belongs to another builder.","annotation");
        Scalar(input.FontSize,true);Scalar(input.LineHeight,true);Box(rectangle);
        reserve(1024);
        try
        {
            decimal left=(decimal)rectangle.Left+2,right=(decimal)rectangle.Right-2,bottom=(decimal)rectangle.Bottom+2,top=(decimal)rectangle.Top-2;
            if(left>=right||bottom>=top)throw Bad();
            var lines=paragraph.Lines;var runs=paragraph.Runs;var glyphs=paragraph.Glyphs;var visual=paragraph.VisualRunIndices;
            string source=paragraph.LogicalText;text(checked(3L*source.Length));
            reserve(checked(128L+2L*source.Length));work(source.Length);
            string logical=string.Create(source.Length,(Source:source,Work:work),static(span,state)=>{
                for(int at=0;at<span.Length;at+=1024){int count=Math.Min(1024,span.Length-at);state.Work(count);state.Source.AsSpan(at,count).CopyTo(span.Slice(at,count));}});
            points(glyphs.Count);reserve(checked(128L+64L*glyphs.Count));var owned=new AnnotationStampGlyph[glyphs.Count];
            reserve(checked(64L+16L*lines.Count));var origins=new decimal[lines.Count];
            decimal minBottom=0,maxTop=0;
            for(int i=0;i<lines.Count;i++)
            {
                work(16);var line=lines[i];decimal lineWidth=line.Advance*input.FontSize/1000;
                if(lineWidth<0||lineWidth>right-left||(line.Ascent-line.Descent)*input.FontSize/1000>input.LineHeight)throw Bad();
                origins[i]=Metric(left+(right-left-lineWidth)/2);
                decimal hi=-i*input.LineHeight+line.Ascent*input.FontSize/1000,lo=-i*input.LineHeight+line.Descent*input.FontSize/1000;
                if(i==0){maxTop=hi;minBottom=lo;}else{maxTop=Math.Max(maxTop,hi);minBottom=Math.Min(minBottom,lo);}
            }
            if(maxTop-minBottom>top-bottom)throw Bad();
            decimal baseline=bottom+(top-bottom-(maxTop-minBottom))/2-minBottom;int atGlyph=0;
            foreach(int index in visual)
            {
                work(1);var run=runs[index];decimal y=baseline-run.LineIndex*input.LineHeight;
                for(int i=run.FirstGlyph;i<run.FirstGlyph+run.GlyphCount;i++)
                {
                    work(16);var glyph=glyphs[i];decimal x=Metric(origins[run.LineIndex]+glyph.X*input.FontSize/1000),py=Metric(y+glyph.Y*input.FontSize/1000);
                    if(x is < -1_000_000 or >1_000_000||py is < -1_000_000 or >1_000_000)throw Bad();
                    var bounds=ink(glyph.Font,glyph.GlyphId);
                    if(!bounds.Empty&&(x+bounds.Box.Left*input.FontSize/1000<left||x+bounds.Box.Right*input.FontSize/1000>right
                        ||py+bounds.Box.Bottom*input.FontSize/1000<bottom||py+bounds.Box.Top*input.FontSize/1000>top))throw Bad();
                    if(atGlyph==owned.Length)throw new InvalidOperationException("Paragraph visual glyph ownership differs.");
                    owned[atGlyph++]=new(glyph.Font,glyph.GlyphId,glyph.Utf16Start,glyph.Utf16Length,x,py);
                }
            }
            if(atGlyph!=owned.Length)throw new InvalidOperationException("Paragraph visual glyph ownership differs.");
            return new(logical,owned,input.FontSize);
        }
        catch(OverflowException error){throw new ArgumentException("Stamp placement exceeds the finite geometry profile.","annotation",error);}
    }

    internal static AnnotationStampImagePlan Image(PdfPageBox rectangle,int pixelWidth,int pixelHeight,Action<long> work,Func<Exception> unsupported)
    {
        Box(rectangle);if(pixelWidth<=0||pixelHeight<=0)throw new ArgumentException("A positive admitted image is required.","annotation");
        try
        {
            decimal left=(decimal)rectangle.Left,bottom=(decimal)rectangle.Bottom,right=(decimal)rectangle.Right,top=(decimal)rectangle.Top;
            decimal scale=decimal.Floor(Math.Min((right-left)/pixelWidth,(top-bottom)/pixelHeight)*1_000_000)/1_000_000;
            for(int trial=0;trial<2;trial++)
            {
                work(32);if(scale<=0)throw unsupported();decimal width=scale*pixelWidth,height=scale*pixelHeight;
                if(width>1_000_000||height>1_000_000)throw unsupported();
                decimal minX=decimal.Ceiling(left*1_000_000)/1_000_000,maxX=decimal.Floor((right-width)*1_000_000)/1_000_000;
                decimal minY=decimal.Ceiling(bottom*1_000_000)/1_000_000,maxY=decimal.Floor((top-height)*1_000_000)/1_000_000;
                if(minX<=maxX&&minY<=maxY)
                {
                    decimal x=Math.Clamp(Metric(left+(right-left-width)/2),minX,maxX),y=Math.Clamp(Metric(bottom+(top-bottom-height)/2),minY,maxY);
                    double px=(double)x,py=(double)y,w=(double)width,h=(double)height;
                    if(px>=rectangle.Left&&py>=rectangle.Bottom&&px+w<=rectangle.Right&&py+h<=rectangle.Top)
                        return new(x,y,width,height);
                }
                // One shared grid step creates at least one translation-grid
                // unit of slack on each axis, without changing aspect ratio.
                scale-=.000001m;
            }
            throw unsupported();
        }
        catch(OverflowException){throw unsupported();}
    }
    private static decimal Metric(decimal value)=>decimal.Round(value,6,MidpointRounding.ToEven);
    private static void Scalar(decimal value,bool positive)
    {if(value>1_000_000||value< -1_000_000||positive&&value<=0||Metric(value)!=value)throw Bad();}
    private static void Box(PdfPageBox r)
    {if(r is null||!double.IsFinite(r.Left)||!double.IsFinite(r.Bottom)||!double.IsFinite(r.Right)||!double.IsFinite(r.Top)
        ||r.Left< -1_000_000||r.Bottom< -1_000_000||r.Right>1_000_000||r.Top>1_000_000||r.Left>=r.Right||r.Bottom>=r.Top)throw Bad();}
    private static ArgumentException Bad()=>new("The supplied stamp content must wholly fit its admitted frame without wrapping or resizing text.","annotation");
}
