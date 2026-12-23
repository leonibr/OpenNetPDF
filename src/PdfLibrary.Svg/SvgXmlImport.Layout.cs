namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private sealed class LayoutFrame(Node node,Style inherited,Viewport parent,Linear linear,int referenceDepth=0,
        bool referenced=false,double? useWidth=null,double? useHeight=null)
    {
        internal readonly Node Node=node;
        internal readonly Style Inherited=inherited;
        internal Viewport Viewport=parent;
        internal Linear Linear=linear;
        internal Style Style=inherited;
        internal readonly int ReferenceDepth=referenceDepth;
        internal readonly bool Referenced=referenced;
        internal readonly double? UseWidth=useWidth,UseHeight=useHeight;
        internal bool Entered,Skip,UseVisited;
        internal int Child;
        internal int OpacityStart=-1;
        internal bool Suppressed;
        internal Dictionary<string,string>? Attributes;
        internal SvgPaintTransform FormMatrix=SvgPaintTransform.Identity;
        internal int ResourceGroups;
    }
    private static SvgParsedDrawing Layout(Node root,Dictionary<string,Node> ids,int elements,SvgImportBudget b,
        PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings,SvgCssCascade css,ResourceContext? resources=null,ResourceLayout? resource=null)
    {
        var commands=new List<SvgNativeCommand>();var basic=resource?.Inherited??new Style(new(true),new(false));
        if(resources is null){b.Reserve(512);resources=new(ids,css,b,builder,bindings);}
        var rootAttributes=InitialValues(Resolved(root,b),b);
        var rootStyle=FontStyle(rootAttributes,basic,new(0,0),b,builder,bindings);
        ViewBox? rootBox=Box(root.Attributes,b);double width,height;
        if(resource is not null){width=resource.Viewport.Width;height=resource.Viewport.Height;}
        else if(b.Options.ViewportWidth is { } optionWidth&&b.Options.ViewportHeight is { } optionHeight)
        {width=(double)optionWidth;height=(double)optionHeight;}
        else
        {
            bool hasW=root.Attributes.TryGetValue("width",out string? w),hasH=root.Attributes.TryGetValue("height",out string? h);
            // Percentage roots provide no intrinsic length. A supplied positive
            // viewBox can still supply the selected intrinsic fallback/ratio.
            hasW=hasW&&!w!.Contains('%');hasH=hasH&&!h!.Contains('%');
            width=hasW?ResolveLength(w!,Axis.X,new(0,0),rootStyle,b,builder,bindings):double.NaN;
            height=hasH?ResolveLength(h!,Axis.Y,new(0,0),rootStyle,b,builder,bindings):double.NaN;
            if(rootBox is {Width:>0,Height:>0} intrinsic)
            {
                if(!hasW&&!hasH){width=intrinsic.Width;height=intrinsic.Height;}
                else if(!hasW)width=height*intrinsic.Width/intrinsic.Height;
                else if(!hasH)height=width*intrinsic.Height/intrinsic.Width;
            }
            if(!double.IsFinite(width)||!double.IsFinite(height))throw b.Unsupported("MissingSvgViewport");
        }
        if(width<0||height<0)throw b.Malformed("SvgViewport");
        decimal pointsW=b.Number(width*(resource is null ? .75 : 1)),pointsH=b.Number(height*(resource is null ? .75 : 1));
        b.Add(commands,new(SvgNativeVerb.Save));
        var initial=resource?.Initial??new SvgPaintTransform(.75,0,0,-.75,0,(double)pointsH);
        var numbers=initial.Numbers(b);b.Add(commands,new(SvgNativeVerb.Transform,numbers[0],numbers[1],numbers[2],numbers[3],numbers[4],numbers[5]));
        int capacity=checked(b.Options.MaxDepth+b.Options.MaxReferenceDepth+8);b.Reserve(256L+384L*capacity);
        var stack=new Stack<LayoutFrame>(capacity);var active=new HashSet<Node>();
        var sourceLinear=new Linear(resource?.ScaleBound??1,0,0,resource?.ScaleBound??1);
        if(resource is not null)sourceLinear=sourceLinear.Concat(commands[^1]);
        var firstFrame=new LayoutFrame(root,basic,new(width,height),sourceLinear){FormMatrix=resource?.InitialFormMatrix??initial};
        stack.Push(firstFrame);
        try{while(stack.Count>0)
        {
            b.Work(16);var frame=stack.Peek();Node node=frame.Node;var a=frame.Attributes??node.Attributes;bool isRoot=ReferenceEquals(node,root)&&stack.Count==1;
            if(!frame.Entered)
            {
                if((!isRoot||resource is null)&&node.Element is ("defs" or "style" or "title" or "desc" or "metadata" or "linearGradient" or "radialGradient" or "stop" or "pattern" or "clipPath" or "mask" or "marker")||node.Element=="symbol"&&!frame.Referenced){stack.Pop();continue;}
                b.Expand();
                b.Reserve(64);if(!active.Add(node))throw b.Malformed("SvgReferenceCycle");
                frame.Entered=true;
                a=InitialValues(Resolved(node,b),b);
                if(isRoot&&resource?.Attributes is { } overrides)foreach(var pair in overrides){b.Work(1);a[pair.Key]=pair.Value;}
                frame.Attributes=a;if(resource?.ForBounds!=true)PaintDependencies(a,b);
                var font=FontStyle(a,frame.Inherited,frame.Viewport,b,builder,bindings);
                var normalized=NormalizeLengths(a,frame.Viewport,font,b,builder,bindings,node.Element is "text" or "tspan" or "textPath");
                frame.Style=ReadStyle(normalized,font,b);
                frame.Suppressed|=!frame.Style.Display;
                bool viewport=node.Element is "svg" or "symbol" or "pattern" or "marker";if(isRoot&&resource?.SkipRootViewport==true)viewport=false;
                string overflow=a.TryGetValue("overflow",out string? rawOverflow)
                    ?rawOverflow=="inherit"?frame.Inherited.Overflow:rawOverflow:isRoot?"visible":viewport||node.Element=="image"?"hidden":"visible";
                if(overflow is not("hidden" or "scroll" or "visible" or "auto"))throw b.Malformed("SvgOverflow");
                frame.Style=frame.Style with{Overflow=overflow};
                if(resource?.Silhouette==true)frame.Style=frame.Style with{Opacity=1,FillOpacity=1,StrokeOpacity=1};
                if(frame.Style.Opacity!=1&&!frame.Suppressed)
                {frame.OpacityStart=commands.Count;b.Add(commands,new(SvgNativeVerb.BeginOpacityGroup,frame.Style.Opacity));frame.FormMatrix=SvgPaintTransform.Identity;}
                b.Add(commands,new(SvgNativeVerb.Save));
                if(!(isRoot&&resource?.SkipRootTransform==true)&&a.TryGetValue("transform",out string? transform))
                {
                    int first=commands.Count;SvgGeometry.Transform(transform,b,commands);
                    for(int i=first;i<commands.Count;i++){b.Work(24);frame.Linear=frame.Linear.Concat(commands[i]);frame.FormMatrix=frame.FormMatrix.Concat(commands[i]);}
                }
                if(!double.IsFinite(frame.Linear.Bound))throw b.Unsupported("SvgTransformRange");
                if(viewport)
                {
                    double vw=isRoot?width:frame.UseWidth??GetLength(a,"width",Axis.X,frame.Viewport,font,b,builder,bindings,frame.Viewport.Width);
                    double vh=isRoot?height:frame.UseHeight??GetLength(a,"height",Axis.Y,frame.Viewport,font,b,builder,bindings,frame.Viewport.Height);
                    if(vw<0||vh<0)throw b.Malformed("SvgViewport");
                    if(!isRoot)
                    {
                        double x=GetLength(a,"x",Axis.X,frame.Viewport,font,b,builder,bindings),y=GetLength(a,"y",Axis.Y,frame.Viewport,font,b,builder,bindings);
                        b.Add(commands,new(SvgNativeVerb.Transform,1,0,0,1,b.Number(x),b.Number(y)));frame.FormMatrix=frame.FormMatrix.Concat(commands[^1]);
                    }
                    if(resource?.ForBounds!=true&&(isRoot?(resource?.ClipRoot??true):overflow is "hidden" or "scroll"))RectangleClip(commands,vw,vh,b);
                    ViewBox? box=Box(a,b);var aspect=Aspect(a,b);
                    frame.Skip=vw==0||vh==0||box is {Width:0} or {Height:0};
                    if(box is {Width:>0,Height:>0} value&&!frame.Skip)
                    {var linear=frame.Linear;int start=commands.Count;ViewBoxMatrix(commands,vw,vh,value,aspect,b,ref linear);for(int n=start;n<commands.Count;n++){b.Work(1);frame.FormMatrix=frame.FormMatrix.Concat(commands[n]);}frame.Linear=linear;frame.Viewport=new(value.Width,value.Height);}
                    else frame.Viewport=new(vw,vh);
                    if(!double.IsFinite(frame.Linear.Bound))throw b.Unsupported("SvgTransformRange");
                }
                if(node.Element=="use"&&!(isRoot&&resource?.SkipRootTransform==true))
                {
                    double x=GetLength(a,"x",Axis.X,frame.Viewport,font,b,builder,bindings),y=GetLength(a,"y",Axis.Y,frame.Viewport,font,b,builder,bindings);
                    b.Add(commands,new(SvgNativeVerb.Transform,1,0,0,1,b.Number(x),b.Number(y)));frame.FormMatrix=frame.FormMatrix.Concat(commands[^1]);
                }
                if(!frame.Skip&&!frame.Suppressed&&resource?.ForBounds!=true)
                {
                    if(frame.Style.ClipPath is not null&&ClipMask(node,frame,resources,frame.Style.ClipPath) is { } clipMask)
                        BeginResource(clipMask,frame);
                    if(resource?.Silhouette!=true&&frame.Style.Mask is not null&&OpacityMask(node,frame,resources,frame.Style.Mask) is { } opacityMask)
                        BeginResource(opacityMask,frame);
                    if(node.Element!="image")ApplyRectClip(frame.Style.Clip,frame.Viewport,frame.Style,commands,b,builder,bindings);
                }
                if((node.Element=="text"||isRoot&&resource?.ForBounds==true&&node.Element is "tspan" or "textPath")&&!frame.Skip)
                {PaintText(node,frame,resources,commands,resource);frame.Skip=true;}
                if(node.Element=="image"&&!frame.Skip)
                {PaintImage(node,frame,resources,commands,resource);frame.Skip=true;}
                if(node.Element is not("svg" or "symbol" or "g" or "use" or "pattern" or "marker" or "mask" or "clipPath" or "defs" or "style" or "linearGradient" or "radialGradient" or "stop" or "text" or "tspan" or "textPath" or "image")&&!frame.Skip)
                {
                    var geometry=new List<SvgNativeCommand>();
                    SvgGeometry.Append(node.Element,normalized,b,geometry,Math.Max(1,frame.Linear.Bound));
                    if(node.Element=="path"&&a.TryGetValue("pathLength",out var declaredPathLength)&&frame.Style.Dash is {Length:>0} dash)
                    {
                        double declared=(double)Scalar(declaredPathLength,b);if(declared==0)throw b.Unsupported("SvgTextPathZeroLengthCalibration");
                        double ratio=SvgTextPathMeasure.Build(geometry,b).TotalLength/declared;b.Reserve(64L+16L*dash.Length);var adjusted=new decimal[dash.Length];
                        for(int i=0;i<dash.Length;i++){b.Work(8);adjusted[i]=b.Number((double)dash[i]*ratio);}
                        frame.Style=frame.Style with{Dash=adjusted,Phase=b.Number((double)frame.Style.Phase*ratio)};
                    }
                    if(resource?.Silhouette==true)
                    {
                        if(!frame.Suppressed&&(frame.Style.Visible||resource.ForBounds))
                        {
                            if(resource.ForBounds)Paint(geometry,new(true,1,1,1),false,frame.Style with{Rule=frame.Style.ClipRule},frame);else ClipSilhouette(geometry,frame.Style.ClipRule);
                            if(resource.ForBounds&&resource.StrokeBounds&&frame.Style.Stroke.Enabled&&frame.Style.Width>0)Paint(geometry,new(true,1,1,1),true,frame.Style,frame);
                        }
                    }
                    else if(!frame.Suppressed&&frame.Style.Visible&&frame.Style.Fill.Enabled&&node.Element!="line")Paint(geometry,frame.Style.Fill,false,frame.Style,frame);
                    if(resource?.Silhouette!=true&&!frame.Suppressed&&frame.Style.Visible&&frame.Style.Stroke.Enabled&&frame.Style.Width>0)Paint(geometry,frame.Style.Stroke,true,frame.Style,frame);
                    if((resource?.Silhouette!=true||resource is {ForBounds:true,StrokeBounds:true})&&!frame.Suppressed&&frame.Style.Visible)PaintMarkers(node,geometry,frame,resources,commands,resource);
                    long storage=geometry.Capacity==0?0:64L+SvgImportBudget.CommandBytes*geometry.Capacity;
                    b.Work(geometry.Count);geometry.Clear();geometry=null!;b.Release(storage);
                }
            }
            if(!frame.Skip&&node.Element=="use"&&!frame.UseVisited)
            {
                frame.UseVisited=true;if(!a.TryGetValue("href",out string? href)||href.Length<2)throw b.Malformed("SvgMissingReference");
                if(href[0]!='#')throw b.Unsupported("SvgExternalReferenceRequired");
                b.Work(href.Length);string fragment=href[1..];
                for(int i=0;i<fragment.Length;i++)
                {
                    b.Work(1);if(fragment[i]!='%')continue;
                    if(i+2>=fragment.Length||!Uri.IsHexDigit(fragment[i+1])||!Uri.IsHexDigit(fragment[i+2]))throw b.Malformed("SvgReferenceSyntax");i+=2;
                }
                b.Reserve(64L+4L*fragment.Length);fragment=Uri.UnescapeDataString(fragment);
                if(!ids.TryGetValue(fragment,out Node? target))throw b.Malformed("SvgMissingReference");
                if(active.Contains(target))throw b.Malformed("SvgReferenceCycle");
                int depth=checked(frame.ReferenceDepth+1);if(depth>b.Options.MaxReferenceDepth)throw b.Limit("MaxReferenceDepth");
                if(target.Element=="defs")throw b.Unsupported("SvgUseTarget");
                double? uw=a.ContainsKey("width")?GetLength(a,"width",Axis.X,frame.Viewport,frame.Style,b,builder,bindings):null;
                double? uh=a.ContainsKey("height")?GetLength(a,"height",Axis.Y,frame.Viewport,frame.Style,b,builder,bindings):null;
                if(uw<0||uh<0)throw b.Malformed("SvgViewport");
                Push(new(target,frame.Style,frame.Viewport,frame.Linear,depth,true,uw,uh));continue;
            }
            var children=isRoot&&resource?.Children is { } borrowed?borrowed:node.Children;
            if(!frame.Skip&&frame.Child<children.Count)
            {var child=children[frame.Child++];Push(new(child,frame.Style,frame.Viewport,frame.Linear,frame.ReferenceDepth));continue;}
            for(int group=0;group<frame.ResourceGroups;group++){b.Work(1);b.Add(commands,new(SvgNativeVerb.EndOpacityGroup));}
            b.Add(commands,new(SvgNativeVerb.Restore));
            if(frame.OpacityStart>=0)
            {
                SvgRect bounds=SvgPaintBounds.Calculate(commands,b,frame.OpacityStart+1,commands.Count);
                if(bounds.Empty)bounds=new(0,0,.000001,.000001);
                decimal l=Outward(bounds.Left,false),bot=Outward(bounds.Bottom,false),r=Outward(bounds.Right,true),t=Outward(bounds.Top,true);
                if(r<=l)r=l+.000001m;if(t<=bot)t=bot+.000001m;
                commands[frame.OpacityStart]=new(SvgNativeVerb.BeginOpacityGroup,frame.Style.Opacity,l,bot,r,t);
                b.Add(commands,new(SvgNativeVerb.EndOpacityGroup));
            }
            active.Remove(node);stack.Pop();
        }}catch(PdfException error)
        {
            if(stack.Count>0){error.Data["PdfLibrary.SvgLine"]=stack.Peek().Node.Line;error.Data["PdfLibrary.SvgColumn"]=stack.Peek().Node.Column;}
            throw;
        }
        b.Add(commands,new(SvgNativeVerb.Restore));
        return new(pointsW,pointsH,elements,commands){Bounds=SvgPaintBounds.Calculate(commands,b),ExpandedInstances=b.ExpandedInstances};

        decimal Outward(double value,bool upper)
        {b.Work(8);double scaled=value*1000000;return b.Number((upper?Math.Ceiling(scaled):Math.Floor(scaled))/1000000);}
        void Push(LayoutFrame frame)
        {if(stack.Count>0){frame.Suppressed=stack.Peek().Suppressed;frame.FormMatrix=stack.Peek().FormMatrix;}b.Work(1);if(stack.Count==capacity)throw b.Limit("MaxDepth");stack.Push(frame);}
        void BeginResource(SvgNativeMaskSource mask,LayoutFrame frame)
        {
            var box=mask.Bounds.Span;b.Add(commands,new(SvgNativeVerb.BeginOpacityGroup,1,box[0],box[1],box[2],box[3],Mask:mask));
            frame.ResourceGroups++;frame.FormMatrix=SvgPaintTransform.Identity;
        }
        void ClipSilhouette(List<SvgNativeCommand> geometry,PdfFillRule rule)
        {
            SvgRect shape=SvgPaintBounds.Calculate(geometry,b,includePath:true);
            if(shape.Empty||shape.Right==shape.Left||shape.Top==shape.Bottom)return;
            var box=ResourceBounds(shape,b);b.Add(commands,new(SvgNativeVerb.Save));
            foreach(var command in geometry)b.Add(commands,command);
            b.Add(commands,new(SvgNativeVerb.Clip,Rule:rule));
            b.Add(commands,new(SvgNativeVerb.Alpha,1,1));b.Add(commands,new(SvgNativeVerb.FillRgb,1,1,1));
            b.Add(commands,new(SvgNativeVerb.Move,box[0],box[1]));b.Add(commands,new(SvgNativeVerb.Line,box[2],box[1]));
            b.Add(commands,new(SvgNativeVerb.Line,box[2],box[3]));b.Add(commands,new(SvgNativeVerb.Line,box[0],box[3]));
            b.Add(commands,new(SvgNativeVerb.Close));b.Add(commands,new(SvgNativeVerb.Fill));b.Add(commands,new(SvgNativeVerb.Restore));
        }
        SvgNativeCommand ColorCommand(Paint paint,bool stroke)
        {
            return new(stroke?SvgNativeVerb.StrokeRgb:SvgNativeVerb.FillRgb,paint.R,paint.G,paint.B);
        }
        void Paint(List<SvgNativeCommand> path,Paint paint,bool stroke,Style style,LayoutFrame frame)
        {
            if(path.Count==0)return;
            if(paint.Current)paint=style.Color with{Enabled=true};
            if(paint.Url is not null)
            {
                var selected=ResolvePaint(paint,path,stroke,frame,resources!);
                if(!selected.Enabled)return;
                if(selected.Source is not null)b.Add(commands,new(stroke?SvgNativeVerb.StrokePaint:SvgNativeVerb.FillPaint,style.StrokeOpacity,style.FillOpacity,Paint:selected.Source));
                else {paint=selected.Solid;b.Add(commands,new(SvgNativeVerb.Alpha,style.StrokeOpacity*selected.Alpha,style.FillOpacity*selected.Alpha));b.Add(commands,ColorCommand(paint,stroke));}
            }
            else {b.Add(commands,new(SvgNativeVerb.Alpha,style.StrokeOpacity,style.FillOpacity));b.Add(commands,ColorCommand(paint,stroke));}
            if(stroke)
            {
                b.Add(commands,new(SvgNativeVerb.LineWidth,style.Width));b.Add(commands,new(SvgNativeVerb.LineCap,style.Cap));
                b.Add(commands,new(SvgNativeVerb.LineJoin,style.Join));b.Add(commands,new(SvgNativeVerb.MiterLimit,style.Miter));
                b.Add(commands,new(SvgNativeVerb.Dash,style.Phase,Dash:style.Dash??[]));
            }
            foreach(var command in path)b.Add(commands,command);
            b.Add(commands,new(stroke?SvgNativeVerb.Stroke:SvgNativeVerb.Fill,Rule:style.Rule));
        }
    }
}
