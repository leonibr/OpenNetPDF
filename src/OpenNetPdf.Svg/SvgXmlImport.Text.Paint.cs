namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private readonly record struct TextPaintScope(TextFrame Frame,int Groups,SvgPaintTransform PreviousMatrix);
    private static void EmitText(List<TextCluster> clusters,string logical,List<TextFrame> frames,SvgTextFontMetrics[] metrics,
        LayoutFrame layout,ResourceContext context,List<SvgNativeCommand> output,ResourceLayout? resource)
    {
        var b=context.Budget;b.Reserve(256L+64L*(b.Options.MaxDepth+1));var active=new List<TextPaintScope>(b.Options.MaxDepth+1);
        SvgPaintTransform matrix=layout.FormMatrix;bool silhouette=resource?.Silhouette==true,forBounds=resource?.ForBounds==true;
        foreach(var cluster in clusters)
        {
            b.Work(16);var owner=cluster.Scalar.Frame;var style=owner.Style;
            if(!cluster.Present||owner.Suppressed||!forBounds&&!style.Visible||style.FontSize==0)continue;
            b.Reserve(64L+8L*(b.Options.MaxDepth+1));var ancestry=new TextFrame[b.Options.MaxDepth+1];int count=0;
            for(var frame=owner;frame is not null;frame=frame.Parent){b.Work(1);if(count==ancestry.Length)throw b.Limit("MaxDepth");ancestry[count++]=frame;}
            int common=0;while(common<active.Count&&common<count&&ReferenceEquals(active[common].Frame,ancestry[count-common-1])){b.Work(1);common++;}
            while(active.Count>common)Close();
            for(int i=common;i<count;i++)
            {
                var frame=ancestry[count-i-1];int groups=0;var before=matrix;
                if(frame.Parent is not null&&!forBounds)
                {
                    var geometry=Box(frame,false);var extent=Box(frame,true);var bounds=ResourceBounds(extent,b);
                    if(!silhouette&&frame.Style.Opacity!=1){Begin(frame.Style.Opacity,bounds,null);groups++;}
                    var proxy=Proxy(frame);
                    if(frame.Style.ClipPath is { } clip&&ClipMask(frame.Node,proxy,context,clip,geometry,extent) is { } clipping)
                    {Begin(1,clipping.Bounds.Span,clipping);groups++;}
                    if(!silhouette&&frame.Style.Mask is { } mask&&OpacityMask(frame.Node,proxy,context,mask,geometry,extent) is { } masking)
                    {Begin(1,masking.Bounds.Span,masking);groups++;}
                }
                active.Add(new(frame,groups,before));
                Decorations(frame,false);
            }
            if(silhouette)
            {
                PaintGlyph(cluster,new(true,1,1,1),false,style with{FillOpacity=1,StrokeOpacity=1},false);
                if(forBounds&&resource!.StrokeBounds&&style.Stroke.Enabled&&style.Width>0)PaintGlyph(cluster,new(true,1,1,1),true,style with{FillOpacity=1,StrokeOpacity=1},true);
            }
            else
            {
                if(style.Fill.Enabled)PaintGlyph(cluster,style.Fill,false,style,false);
                if(style.Stroke.Enabled&&style.Width>0)PaintGlyph(cluster,style.Stroke,true,style,style.Fill.Enabled);
            }
        }
        while(active.Count>0)Close();

        void Begin(decimal opacity,ReadOnlySpan<decimal> bounds,SvgNativeMaskSource? mask)
        {b.Add(output,new(SvgNativeVerb.BeginOpacityGroup,opacity,bounds[0],bounds[1],bounds[2],bounds[3],Mask:mask));matrix=SvgPaintTransform.Identity;}
        void Close()
        {var scope=active[^1];Decorations(scope.Frame,true);for(int i=0;i<scope.Groups;i++){b.Work(1);b.Add(output,new(SvgNativeVerb.EndOpacityGroup));}matrix=scope.PreviousMatrix;active.RemoveAt(active.Count-1);}
        LayoutFrame Proxy(TextFrame frame)=>new(frame.Node,frame.Parent?.Style??layout.Inherited,layout.Viewport,layout.Linear)
            {Style=frame.Style,FormMatrix=matrix,Attributes=frame.Attributes};
        SvgRect Box(TextFrame frame,bool stroke)
        {
            SvgRect result=SvgRect.None;
            foreach(var cluster in clusters)
            {
                b.Work(1);if(!cluster.Present||cluster.Scalar.Frame.Suppressed)continue;bool belongs=false;
                for(var source=cluster.Scalar.Frame;source is not null;source=source.Parent){b.Work(1);if(ReferenceEquals(source,frame)){belongs=true;break;}}
                if(!belongs)continue;
                if(!stroke){result=result.Union(cluster.CellBounds);continue;}
                result=result.Union(cluster.DecorationBounds);
                foreach(var glyph in cluster.Placed)
                {
                    b.Work(16);if(glyph.Empty)continue;double scale=(double)glyph.Size/1000;SvgRect ink=SvgRect.None;
                    Corner((double)glyph.Left,(double)glyph.Bottom);Corner((double)glyph.Right,(double)glyph.Bottom);Corner((double)glyph.Right,(double)glyph.Top);Corner((double)glyph.Left,(double)glyph.Top);
                    if(stroke&&cluster.Scalar.Frame.Style.Stroke.Enabled)
                    {var s=cluster.Scalar.Frame.Style;double radius=(double)s.Width/2*Math.Max((double)s.Miter,Math.Sqrt(2));ink=new(ink.Left-radius,ink.Bottom-radius,ink.Right+radius,ink.Top+radius);}
                    result=result.Union(ink);
                    void Corner(double x,double y)=>ink=ink.Point((double)glyph.X+scale*((double)glyph.A*x+(double)glyph.C*y),(double)glyph.Y+scale*((double)glyph.B*x+(double)glyph.D*y));
                }
            }
            return result;
        }
        List<SvgNativeCommand> BoundsPath(TextFrame frame)
        {
            var box=Box(frame,false);var path=new List<SvgNativeCommand>();if(box.Empty)return path;
            b.Add(path,new(SvgNativeVerb.Move,b.Number(box.Left),b.Number(box.Bottom)));b.Add(path,new(SvgNativeVerb.Line,b.Number(box.Right),b.Number(box.Bottom)));
            b.Add(path,new(SvgNativeVerb.Line,b.Number(box.Right),b.Number(box.Top)));b.Add(path,new(SvgNativeVerb.Line,b.Number(box.Left),b.Number(box.Top)));b.Add(path,new(SvgNativeVerb.Close));return path;
        }
        bool Select(Paint paint,bool stroke,Style style,TextFrame owner)
        {
            if(paint.Current)paint=style.Color with{Enabled=true};decimal alpha=1;
            if(paint.Url is not null)
            {
                var selected=ResolvePaint(paint,BoundsPath(owner),stroke,Proxy(owner),context);
                if(!selected.Enabled)return false;
                if(selected.Source is not null)
                {b.Add(output,new(stroke?SvgNativeVerb.StrokePaint:SvgNativeVerb.FillPaint,style.StrokeOpacity,style.FillOpacity,Paint:selected.Source));return true;}
                paint=selected.Solid;alpha=selected.Alpha;
            }
            b.Add(output,new(SvgNativeVerb.Alpha,style.StrokeOpacity*alpha,style.FillOpacity*alpha));
            b.Add(output,new(stroke?SvgNativeVerb.StrokeRgb:SvgNativeVerb.FillRgb,paint.R,paint.G,paint.B));return true;
        }
        void Stroke(Style style)
        {
            b.Add(output,new(SvgNativeVerb.LineWidth,style.Width));b.Add(output,new(SvgNativeVerb.LineCap,style.Cap));b.Add(output,new(SvgNativeVerb.LineJoin,style.Join));
            b.Add(output,new(SvgNativeVerb.MiterLimit,style.Miter));b.Add(output,new(SvgNativeVerb.Dash,style.Phase,Dash:style.Dash??[]));
        }
        void PaintGlyph(TextCluster cluster,Paint paint,bool stroke,Style style,bool suppress)
        {
            if(!Select(paint,stroke,style,cluster.Scalar.Frame))return;if(stroke)Stroke(style);
            int length=cluster.End-cluster.Start;b.Reserve(256L+2L*length+240L*cluster.Placed.Length);b.Work(length+cluster.Placed.Length);
            string text=new(logical.AsSpan(cluster.Start,length));var glyphs=new SvgNativeTextGlyph[cluster.Placed.Length];
            for(int i=0;i<glyphs.Length;i++){b.Work(1);glyphs[i]=cluster.Placed[i] with{Start=cluster.Placed[i].Start-cluster.Start};}
            ReadOnlyMemory<decimal> cells=forBounds&&!resource!.StrokeBounds?ResourceBounds(cluster.CellBounds,b):default;
            b.Add(output,new(SvgNativeVerb.Text,stroke?1:0,Text:new(text,glyphs,suppress,cells)));
        }
        void Decorations(TextFrame owner,bool after)
        {
            if(silhouette&&!(forBounds&&resource!.StrokeBounds))return;
            var style=owner.Style;if(silhouette)style=style with{Fill=new(true,1,1,1),Stroke=style.Stroke.Enabled?new(true,1,1,1):new(false),FillOpacity=1,StrokeOpacity=1};
            foreach(var cluster in clusters)
            {
                b.Work(1);if(!ReferenceEquals(cluster.Scalar.Frame.DecorationOwner,owner)||!cluster.Present||cluster.Scalar.Frame.Suppressed||!cluster.Scalar.Frame.Style.Visible)continue;
                foreach(var drawing in cluster.DecorationPaths)
                {
                    b.Work(1);if(drawing.After!=after)continue;
                    if(style.Fill.Enabled&&Select(style.Fill,false,style,owner)){foreach(var c in drawing.Geometry)b.Add(output,c);b.Add(output,new(SvgNativeVerb.Fill));}
                    if(style.Stroke.Enabled&&style.Width>0&&Select(style.Stroke,true,style,owner)){Stroke(style);foreach(var c in drawing.Geometry)b.Add(output,c);b.Add(output,new(SvgNativeVerb.Stroke));}
                }
            }
        }
    }
}
