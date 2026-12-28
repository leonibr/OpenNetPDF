using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private static void PaintMarkers(Node target,List<SvgNativeCommand> geometry,LayoutFrame frame,ResourceContext context,
        List<SvgNativeCommand> output,ResourceLayout? enclosing=null)
    {
        if(target.Element is not("path" or "line" or "polyline" or "polygon"))return;
        var style=frame.Style;if(style.MarkerStart is null&&style.MarkerMid is null&&style.MarkerEnd is null)return;
        var b=context.Budget;var placements=SvgMarkerGeometry.Find(geometry,b);
        foreach(var placement in placements)
        {
            b.Work(32);string? reference=placement.Kind switch{SvgMarkerKind.Start=>style.MarkerStart,SvgMarkerKind.Mid=>style.MarkerMid,_=>style.MarkerEnd};
            if(reference is null)continue;Node node=FindResource(reference,context)!;
            if(node.Element!="marker")throw b.Malformed("SvgMarkerReferenceType");context.Enter(node);
            try
            {
                var attrs=InitialValues(Resolved(node,b),b);var markerStyle=AuthoredStyle(node,frame.Viewport,context);
                double unit=attrs.TryGetValue("markerUnits",out var units)?units=="strokeWidth"?(double)style.Width:units=="userSpaceOnUse"?1:throw b.Malformed("SvgMarkerUnits"):(double)style.Width;
                double width=GetLength(attrs,"markerWidth",Axis.X,frame.Viewport,markerStyle,b,context.Builder,context.Bindings,3),height=GetLength(attrs,"markerHeight",Axis.Y,frame.Viewport,markerStyle,b,context.Builder,context.Bindings,3);
                if(width<0||height<0)throw b.Malformed("SvgMarkerSize");if(unit==0||width==0||height==0)continue;
                var box=Box(attrs,b);if(box is {Width:0} or {Height:0})continue;
                Viewport coordinates=box is { } vb?new(vb.Width,vb.Height):new(width,height);
                double refX=GetLength(attrs,"refX",Axis.X,coordinates,markerStyle,b,context.Builder,context.Bindings),refY=GetLength(attrs,"refY",Axis.Y,coordinates,markerStyle,b,context.Builder,context.Bindings);
                var view=SvgPaintTransform.Identity;
                if(box is { } value)
                {
                    var aspect=Aspect(attrs,b);double sx=width/value.Width,sy=height/value.Height;
                    if(!aspect.None)sx=sy=aspect.Slice?Math.Max(sx,sy):Math.Min(sx,sy);
                    view=new(sx,0,0,sy,(width-value.Width*sx)*aspect.X-value.X*sx,(height-value.Height*sy)*aspect.Y-value.Y*sy);
                }
                var mapped=view.Point(refX,refY);double angle=0;
                if(attrs.TryGetValue("orient",out var orient))angle=orient=="auto"?placement.Angle:MarkerAngle(orient,b);
                double cosine=Math.Cos(angle),sine=Math.Sin(angle);
                var placementMatrix=new SvgPaintTransform(unit*cosine,unit*sine,-unit*sine,unit*cosine,placement.X,placement.Y)
                    .Concat(new SvgPaintTransform(1,0,0,1,-mapped.X,-mapped.Y));
                var inherited=node.Parent is null?new Style(new(true),new(false)):AuthoredStyle(node.Parent,frame.Viewport,context);
                string overflow=attrs.TryGetValue("overflow",out var raw)?raw.Equals("inherit",StringComparison.OrdinalIgnoreCase)?inherited.Overflow:raw.ToLowerInvariant():"hidden";
                if(overflow is not("hidden" or "scroll" or "visible" or "auto"))throw b.Malformed("SvgOverflow");
                var drawing=Layout(node,context.Ids,0,b,context.Builder,context.Bindings,context.Css,context,
                    new(new(width,height),inherited,placementMatrix,overflow is "hidden" or "scroll",
                        Silhouette:enclosing?.ForBounds??false,ForBounds:enclosing?.ForBounds??false,
                        ScaleBound:Math.Max(1,frame.Linear.Bound),StrokeBounds:enclosing?.StrokeBounds??false,
                        InitialFormMatrix:frame.FormMatrix.Concat(placementMatrix)));
                foreach(var command in drawing.Commands)b.Add(output,command);
                long storage=drawing.Commands.Capacity==0?0:64L+SvgImportBudget.CommandBytes*drawing.Commands.Capacity;
                b.Work(drawing.Commands.Count);drawing.Commands.Clear();b.Release(storage);
            }
            finally{context.Exit(node);}
        }
        b.Work(placements.Length);Array.Clear(placements);b.Release(64L+40L*placements.Length);
    }
    private static double MarkerAngle(string value,SvgImportBudget b)
    {
        b.Work(value.Length+32L);b.Reserve(128L+4L*value.Length);value=value.Trim();double factor=Math.PI/180;
        if(value.EndsWith("deg",StringComparison.Ordinal))value=value[..^3];
        else if(value.EndsWith("grad",StringComparison.Ordinal)){value=value[..^4];factor=Math.PI/200;}
        else if(value.EndsWith("rad",StringComparison.Ordinal)){value=value[..^3];factor=1;}
        if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double angle)||!double.IsFinite(angle))throw b.Malformed("SvgMarkerOrient");
        if(Math.Abs(angle)>1000000)throw b.Unsupported("SvgCoordinateRange");return angle*factor;
    }
}
