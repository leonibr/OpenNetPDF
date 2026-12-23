namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private static void PaintText(Node node,LayoutFrame layout,ResourceContext context,List<SvgNativeCommand> output,ResourceLayout? resource)
    {
        var b=context.Budget;var collected=CollectText(node,layout,context);var scalars=collected.Scalars;
        if(scalars.Count==0)return;
        b.Reserve(192L+5L*scalars.Count);b.Work(scalars.Count);var scalarValues=new int[scalars.Count];var graphemes=new bool[scalars.Count+1];
        for(int i=0;i<scalarValues.Length;i++){b.Work(1);scalarValues[i]=scalars[i].Scalar;}
        ParagraphGrapheme.GetBoundaries(scalarValues,graphemes,b.Work,b.Check);
        var spans=new List<SvgTextFontSpan>();var boundaries=new List<int>();PdfParagraphTextProfile previous=PdfParagraphTextProfile.Latin;
        for(int i=0;i<scalars.Count;i++)
        {
            b.Work(8);var scalar=scalars[i];var candidates=scalar.Frame.FontCandidates??=TextFonts(scalar.Frame.Style,context);var font=candidates[0];
            var profile=TextProfile(scalar.Scalar,scalar.Frame.Style,previous,b);previous=profile;
            bool automaticKerning=scalar.Frame.Style.Kerning=="auto";
            if(i>0&&(!ReferenceEquals(scalars[i-1].Literal,scalar.Literal)||!ReferenceEquals(scalars[i-1].Frame,scalar.Frame)
                ||!Equals(scalars[i-1].Frame.Style,scalar.Frame.Style)||scalar.X.HasValue||scalar.Y.HasValue&&scalar.Frame.Path is null
                ||scalar.Frame.Style.LetterSpacing!="normal"||!automaticKerning))TextAdd(boundaries,scalar.Start,4,b);
            if(spans.Count>0&&ReferenceEquals(spans[^1].Font,font)&&spans[^1].Profile==profile&&spans[^1].Kerning==automaticKerning&&SameFallbacks(spans[^1].Fallbacks.Span,candidates))
            {var old=spans[^1];spans[^1]=old with{Length=old.Length+scalar.Length};}
            else TextAdd(spans,new(scalar.Start,scalar.Length,font,profile,automaticKerning,candidates.AsMemory(1)),64,b);
        }
        b.Reserve(128L+64L*spans.Count+4L*boundaries.Count);b.Work(spans.Count+boundaries.Count);var fontSpans=spans.ToArray();
        var shaped=context.Builder.SvgShape(collected.Text,fontSpans,boundaries.ToArray(),layout.Style.Direction=="rtl",true,true,
            b.Options.MaxGlyphs,b.Work,b.Reserve,b.Release,b.Check,b.Token);b.Glyphs(shaped.Glyphs.Length);
        PrepareTextDecorations(collected.Frames,shaped.Metrics,layout.Viewport,context);
        var clusters=new List<TextCluster>();
        foreach(var glyph in shaped.Glyphs)
        {
            b.Work(8);if(glyph.Length==0)continue;int scalarIndex=FindScalar(glyph.Start);
            while(!graphemes[scalarIndex]){b.Work(1);scalarIndex--;}
            int endIndex=glyph.Start+glyph.Length==collected.Text.Length?scalars.Count:FindScalar(glyph.Start+glyph.Length);
            while(!graphemes[endIndex]){b.Work(1);endIndex++;}
            int clusterStart=scalars[scalarIndex].Start,clusterEnd=endIndex==scalars.Count?collected.Text.Length:scalars[endIndex].Start;
            var scalar=scalars[scalarIndex];TextCluster? cluster=null;
            foreach(var current in clusters){b.Work(1);if(clusterStart<current.End&&clusterEnd>current.Start){cluster=current;break;}}
            if(cluster is null){b.Reserve(320);cluster=new(scalar){Start=clusterStart,End=clusterEnd,Origin=(double)glyph.Origin};TextAdd(clusters,cluster,8,b);}
            else{cluster.Start=Math.Min(cluster.Start,clusterStart);cluster.End=Math.Max(cluster.End,clusterEnd);cluster.Origin=Math.Min(cluster.Origin,(double)glyph.Origin);cluster.Scalar=scalars[FindScalar(cluster.Start)];}
            TextAdd(cluster.Glyphs,glyph,192,b);cluster.Advance+=(double)glyph.Advance*scalar.Frame.Style.FontSize/1000;
            for(int i=clusters.Count-1;i>=0;i--)
            {
                b.Work(1);var other=clusters[i];if(ReferenceEquals(other,cluster)||other.Start>=cluster.End||other.End<=cluster.Start)continue;
                foreach(var member in other.Glyphs)TextAdd(cluster.Glyphs,member,192,b);
                cluster.Start=Math.Min(cluster.Start,other.Start);cluster.End=Math.Max(cluster.End,other.End);cluster.Origin=Math.Min(cluster.Origin,other.Origin);
                cluster.Advance+=other.Advance;cluster.Scalar=scalars[FindScalar(cluster.Start)];b.Work(clusters.Count-i);clusters.RemoveAt(i);
            }
        }
        foreach(var cluster in clusters)
        {
            b.Work(8);var first=cluster.Scalar;
            for(int i=FindScalar(cluster.Start);i<scalars.Count&&scalars[i].Start<cluster.End;i++)
            {
                b.Work(8);var scalar=scalars[i];if(scalar.Generated)continue;
                if(i!=FindScalar(cluster.Start)&&(scalar.X.HasValue||scalar.Y.HasValue&&scalar.Frame.Path is null||scalar.HasDx&&scalar.Dx!=0||scalar.HasDy&&scalar.Dy!=0||scalar.HasRotation&&scalar.Rotation!=first.Rotation))
                    throw b.Unsupported("SvgTextClusterPosition");
                if(!Equals(first.Frame.Style,scalar.Frame.Style)||!ReferenceEquals(first.Frame.Path,scalar.Frame.Path))throw b.Unsupported("SvgTextClusterStyle");
            }
            double letter=Spacing(first.Frame.Style.LetterSpacing,first.Frame.Style);
            double word=first.Scalar is 32 or 0xa0?Spacing(first.Frame.Style.WordSpacing,first.Frame.Style):0;
            double kern=first.Frame.Style.Kerning=="auto"?0:ResolveLength(first.Frame.Style.Kerning,Axis.X,layout.Viewport,first.Frame.Style,b,context.Builder,context.Bindings);
            cluster.GlyphAdvance=cluster.Advance;cluster.FollowingSpace=letter+word+kern;cluster.Advance+=cluster.FollowingSpace;cluster.Dx=first.Dx;
        }
        // Shape data retains logical ranges. Reordering here uses its actual
        // visual origins, with all insertion work charged to the import budget.
        for(int i=1;i<clusters.Count;i++)
        {var item=clusters[i];int j=i;while(j>0&&clusters[j-1].Start>item.Start){b.Work(1);clusters[j]=clusters[j-1];j--;}clusters[j]=item;}
        ApplyTextLengths(clusters,collected.Frames,scalars,layout.Viewport,context);
        double penX=0,penY=0;
        for(int first=0;first<clusters.Count;)
        {
            b.Work(8);int end=first+1;var start=clusters[first].Scalar;
            while(end<clusters.Count&&!clusters[end].Scalar.X.HasValue&&(!clusters[end].Scalar.Y.HasValue||clusters[end].Scalar.Frame.Path is not null)&&ReferenceEquals(clusters[end].Scalar.Frame.Path,start.Frame.Path)){b.Work(1);end++;}
            if(start.Frame.Path is { } pathFrame)
            {PrepareTextPath(pathFrame,layout,context);penX=start.X??(pathFrame.PathStarted?pathFrame.PathCursor:pathFrame.PathStartOffset);penY=pathFrame.PathNormal;}
            else{if(start.X is { } x)penX=x;if(start.Y is { } y)penY=y;}
            b.Reserve(64L+8L*(end-first));var visual=new TextCluster[end-first];double width=0;
            for(int i=first;i<end;i++){b.Work(1);visual[i-first]=clusters[i];width+=clusters[i].Advance;}
            for(int i=1;i<visual.Length;i++){var item=visual[i];int j=i;while(j>0&&visual[j-1].Origin>item.Origin){b.Work(1);visual[j]=visual[j-1];j--;}visual[j]=item;}
            width-=visual[^1].FollowingSpace;
            double anchor=start.Frame.Style.Anchor switch{"middle"=>-.5*width,"end"=>start.Frame.Style.Direction=="rtl"?0:-width,_=>start.Frame.Style.Direction=="rtl"?-width:0};
            double cursor=penX+anchor,dy=0,dx=0;
            for(int v=0;v<visual.Length;v++)
            {
                var cluster=visual[v];b.Work(8);cursor+=cluster.Dx;dx+=cluster.Dx;dy+=cluster.Scalar.Dy;cluster.X=cursor;cluster.Y=penY+dy;cluster.Angle=cluster.Scalar.Rotation*Math.PI/180;
                cluster.DecorationAdvance=cluster.Advance-(v==visual.Length-1?cluster.FollowingSpace:0);
                cursor+=cluster.Advance;
            }
            if(start.Frame.Path is { } path)
            {
                path.PathCursor=penX+dx+(start.Frame.Style.Direction=="rtl"?-width:width);path.PathNormal=penY+dy;path.PathStarted=true;
                PlaceOnTextPath(visual,path,layout,context);var last=clusters[end-1];double advance=last.GlyphAdvance*last.Scale;
                penX=last.X+Math.Cos(last.Angle)*advance;penY=last.Y+Math.Sin(last.Angle)*advance;
            }
            else{penX+=dx+(start.Frame.Style.Direction=="rtl"?-width:width);penY+=dy;}
            first=end;
        }
        var outlineBudget=new TextOutlineBudget(b);
        foreach(var cluster in clusters)
        {
            b.Reserve(64L+240L*cluster.Glyphs.Count);cluster.Placed=new SvgNativeTextGlyph[cluster.Glyphs.Count];
            for(int i=0;i<cluster.Placed.Length;i++)
            {
                b.Work(32);var g=cluster.Glyphs[i];var style=cluster.Scalar.Frame.Style;var metric=Metric(g.Font);
                SvgRect bounds=TextGlyphBounds(g.Font,g.GlyphId,metric.UnitsPerEm,context,outlineBudget);
                double cosine=Math.Cos(cluster.Angle),sine=Math.Sin(cluster.Angle),size=style.FontSize;
                double gx=((double)g.X-cluster.Origin)*size/1000*cluster.Scale,gy=-(double)g.Y*size/1000+TextBaseline(style,metric,layout.Viewport,context);
                double x=cluster.X+cosine*gx-sine*gy,y=cluster.Y+sine*gx+cosine*gy;
                var admitted=bounds.Empty?Array.Empty<decimal>():ResourceBounds(bounds,b);
                cluster.Placed[i]=new(g.Font,g.GlyphId,g.Start,g.Length,b.Number(size),b.Number(cosine*cluster.Scale),b.Number(sine*cluster.Scale),
                    b.Number(sine),b.Number(-cosine),b.Number(x),b.Number(y),bounds.Empty?0:admitted[0],bounds.Empty?0:admitted[1],bounds.Empty?0:admitted[2],bounds.Empty?0:admitted[3],bounds.Empty);
                var placed=cluster.Placed[i];Cell(0,(double)metric.Ascent);Cell((double)g.CellAdvance,(double)metric.Ascent);Cell((double)g.CellAdvance,(double)metric.Descent);Cell(0,(double)metric.Descent);
                void Cell(double cx,double cy)
                {b.Work(8);double factor=(double)placed.Size/1000;cluster.CellBounds=cluster.CellBounds.Point((double)placed.X+factor*((double)placed.A*cx+(double)placed.C*cy),(double)placed.Y+factor*((double)placed.B*cx+(double)placed.D*cy));}
            }
            PrepareClusterDecorations(cluster,context);
        }
        EmitText(clusters,collected.Text,collected.Frames,shaped.Metrics,layout,context,output,resource);

        int FindScalar(int start)
        {int low=0,high=scalars.Count;while(low<high){b.Work(1);int mid=low+(high-low)/2;if(scalars[mid].Start<start)low=mid+1;else high=mid;}if(low==scalars.Count||scalars[low].Start!=start)throw b.Unsupported("SvgTextClusterPosition");return low;}
        SvgTextFontMetrics Metric(PdfFont font)
        {foreach(var metric in shaped.Metrics){b.Work(1);if(ReferenceEquals(metric.Font,font))return metric;}throw new InvalidOperationException("Missing shaped font metrics.");}
        double Spacing(string value,Style style)=>value=="normal"?0:ResolveLength(value,Axis.X,layout.Viewport,style,b,context.Builder,context.Bindings);
        bool SameFallbacks(ReadOnlySpan<PdfFont> fallback,PdfFont[] candidates)
        {if(fallback.Length!=candidates.Length-1)return false;for(int i=0;i<fallback.Length;i++){b.Work(1);if(!ReferenceEquals(fallback[i],candidates[i+1]))return false;}return true;}
    }
    private static void ApplyTextLengths(List<TextCluster> clusters,List<TextFrame> frames,List<TextScalar> scalars,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;
        for(int f=frames.Count-1;f>=0;f--)
        {
            var frame=frames[f];if(!frame.Attributes.TryGetValue("textLength",out var length)||frame.First==int.MaxValue)continue;
            int left=scalars[frame.First].Start,right=scalars[frame.End-1].Start+scalars[frame.End-1].Length,count=0,gaps=0;double measured=0;
            for(int i=0;i<clusters.Count;i++)
            {
                b.Work(8);var c=clusters[i];if(c.Start<left||c.End>right)continue;count++;
                bool starts=i==0||clusters[i-1].Start<left||ChunkStart(c.Scalar,clusters[i-1].Scalar);
                bool ends=i+1==clusters.Count||clusters[i+1].End>right||ChunkStart(clusters[i+1].Scalar,c.Scalar);
                measured+=c.Advance-(ends?c.FollowingSpace:0)+(starts?0:c.Dx);if(!ends)gaps++;
            }
            double target=ResolveLength(length,Axis.X,viewport,frame.Style,b,context.Builder,context.Bindings);
            bool scale=frame.Attributes.TryGetValue("lengthAdjust",out var adjust)&&adjust=="spacingAndGlyphs";
            if(measured<0)throw b.Unsupported("SvgTextLengthDegenerate");
            if(measured==0){if(target!=0&&count>0)throw b.Unsupported("SvgTextLengthDegenerate");continue;}
            if(scale)
            {
                double ratio=target/measured;for(int i=0;i<clusters.Count;i++)
                {b.Work(8);var c=clusters[i];if(c.Start<left||c.End>right)continue;c.Scale*=ratio;c.Advance*=ratio;c.FollowingSpace*=ratio;
                    if(i>0&&clusters[i-1].Start>=left&&!ChunkStart(c.Scalar,clusters[i-1].Scalar))c.Dx*=ratio;}
            }
            else if(gaps>0)
            {
                double extra=(target-measured)/gaps;for(int i=0;i<clusters.Count-1;i++)
                {b.Work(8);var c=clusters[i];if(c.Start>=left&&c.End<=right&&clusters[i+1].End<=right&&!ChunkStart(clusters[i+1].Scalar,c.Scalar))c.Advance+=extra;}
            }
        }
        static bool ChunkStart(TextScalar current,TextScalar previous)=>current.X.HasValue||current.Y.HasValue&&current.Frame.Path is null||!ReferenceEquals(current.Frame.Path,previous.Frame.Path);
    }
    private static void PrepareTextPath(TextFrame path,LayoutFrame layout,ResourceContext context)
    {
        if(path.PathMeasure is not null)return;var b=context.Budget;if(!path.Attributes.TryGetValue("href",out var href))throw b.Malformed("SvgMissingReference");
        var target=FindResource(href,context)!;if(target.Element!="path")throw b.Malformed("SvgTextPathReferenceType");context.Enter(target);
        try
        {
            var geometry=new List<SvgNativeCommand>();
            if(target.Attributes.TryGetValue("transform",out var transform))SvgGeometry.Transform(transform,b,geometry);
            SvgGeometry.Append("path",target.Attributes,b,geometry,Math.Max(1,layout.Linear.Bound));
            var measured=SvgTextPathMeasure.Build(geometry,b,Math.Max(1,layout.Linear.Bound));double offset=0,calibration=1;
            if(target.Attributes.TryGetValue("pathLength",out var declared))
            {double length=(double)Scalar(declared,b,0);if(length==0)throw b.Unsupported("SvgTextPathZeroLengthCalibration");if(measured.TotalLength>0)calibration=measured.TotalLength/length;}
            if(path.Attributes.TryGetValue("startOffset",out var text))
            {
                if(text.Trim().EndsWith('%'))offset=(double)Scalar(text.Trim()[..^1],b)*measured.TotalLength/(100*calibration);
                else offset=ResolveLength(text,Axis.X,layout.Viewport,path.Style,b,context.Builder,context.Bindings);
            }
            path.PathMeasure=measured;path.PathCalibration=calibration;path.PathStartOffset=offset;
        }
        finally{context.Exit(target);}
    }
    private static void PlaceOnTextPath(TextCluster[] clusters,TextFrame path,LayoutFrame layout,ResourceContext context)
    {
        var b=context.Budget;var measured=path.PathMeasure!;
        foreach(var cluster in clusters)
        {
            b.Work(32);double width=cluster.GlyphAdvance*cluster.Scale,start=cluster.X*path.PathCalibration,end=start+width*path.PathCalibration;
            cluster.PathStart=start;cluster.PathEnd=start+cluster.DecorationAdvance*path.PathCalibration;cluster.PathNormal=cluster.Y;
            var middle=measured.Locate((start+end)/2,b);cluster.Present=middle.Present;if(!middle.Present)continue;
            var from=Endpoint(start);var to=Endpoint(end);double dx=to.X-from.X,dy=to.Y-from.Y;
            double angle=dx==0&&dy==0?middle.Angle*Math.PI/180:Math.Atan2(dy,dx),cosine=Math.Cos(angle),sine=Math.Sin(angle);
            double normal=cluster.Y;cluster.X=middle.X-cosine*width/2-sine*normal;cluster.Y=middle.Y-sine*width/2+cosine*normal;cluster.Angle+=angle;
        }
        SvgTextPathLocation Endpoint(double distance)
        {
            if(distance>=0&&distance<=measured.TotalLength)return measured.Locate(distance,b);
            double edge=distance<0?0:measured.TotalLength;var location=measured.Locate(edge,b);double angle=location.Angle*Math.PI/180;
            return new(location.X+(distance-edge)*Math.Cos(angle),location.Y+(distance-edge)*Math.Sin(angle),location.Angle,location.Present);
        }
    }
}
