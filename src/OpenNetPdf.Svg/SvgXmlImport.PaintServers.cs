using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private readonly record struct SelectedPaint(bool Enabled,Paint Solid,decimal Alpha=1,SvgNativePaintSource? Source=null);
    private static SelectedPaint ResolvePaint(Paint paint,List<SvgNativeCommand> path,bool stroke,LayoutFrame frame,ResourceContext context)
    {
        var b=context.Budget;Node? node=FindResource(paint.Url!,context,false);
        if(node is null||node.Element is not("linearGradient" or "radialGradient" or "pattern"))
        {
            if(paint.Fallback is null)throw b.Malformed(node is null?"SvgMissingReference":"SvgPaintResourceType");
            var fallback=Color(paint.Fallback,b);if(fallback.Current)fallback=frame.Style.Color with{Enabled=true};return new(fallback.Enabled,fallback);
        }
        SvgRect geometry=SvgPaintBounds.Calculate(path,b,includePath:true),extent=geometry;
        if(stroke&&!extent.Empty)
        {
            double radius=(double)frame.Style.Width/2*(frame.Style.Join==0?Math.Max((double)frame.Style.Miter,Math.Sqrt(2)):Math.Sqrt(2));
            extent=new(extent.Left-radius,extent.Bottom-radius,extent.Right+radius,extent.Top+radius);
        }
        if(node.Element=="pattern")return PatternPaint(node,geometry,extent,frame,context);
        var source=Gradient(node,frame.Viewport,context);
        var plan=SvgGradientGeometry.Build(source,geometry,extent,frame.Viewport.Width,frame.Viewport.Height,b);
        if(plan.Empty)return new(false,default);
        if(plan.Solid is { } solid)return new(true,new(true,solid.R,solid.G,solid.B),solid.Alpha);
        b.Reserve(256L+80L*plan.Stops.Length);var stops=new SvgNativeStop[plan.Stops.Length];
        for(int i=0;i<stops.Length;i++){b.Work(1);var s=plan.Stops[i];stops[i]=new(s.Offset,s.R,s.G,s.B,s.Alpha);}
        var local=Transform(plan.Matrix);var native=new SvgNativeGradientSource(plan.Radial,plan.Coordinates,
            frame.FormMatrix.Concat(local).Numbers(b),plan.Matrix,ResourceBounds(extent,b),plan.DomainStart,plan.DomainEnd,
            (SvgNativeSpread)plan.Spread,plan.LinearRgb,stops,plan.RequiresAnalyticRadial);
        return new(true,default,Source:native);
    }
    private static SvgPaintTransform Transform(decimal[] n)=>new((double)n[0],(double)n[1],(double)n[2],(double)n[3],(double)n[4],(double)n[5]);
    private static SvgGradientInput Gradient(Node node,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;b.Reserve(512L+8L*(b.Options.MaxReferenceDepth+1));
        var entered=new Node[b.Options.MaxReferenceDepth+1];int depth=0;
        var attrs=new Dictionary<string,string>(StringComparer.Ordinal);Node? stopsNode=null;Node? cursor=node;
        try
        {
            while(cursor is not null)
            {
                context.Enter(cursor);entered[depth++]=cursor;
                foreach(var pair in cursor.Attributes)
                {
                    b.Work(8);if(pair.Key is not("x1" or "y1" or "x2" or "y2" or "cx" or "cy" or "r" or "fx" or "fy" or "gradientUnits" or "gradientTransform" or "spreadMethod"))continue;
                    if(!attrs.ContainsKey(pair.Key)){b.Reserve(128);attrs.Add(pair.Key,pair.Value);}
                }
                if(stopsNode is null)foreach(var child in cursor.Children){b.Work(1);if(child.Element=="stop"){stopsNode=cursor;break;}}
                if(!Resolved(cursor,b).TryGetValue("href",out var href))break;
                cursor=FindResource(href,context);if(cursor!.Element is not("linearGradient" or "radialGradient"))throw b.Malformed("SvgGradientReferenceType");
            }
            var style=AuthoredStyle(node,viewport,context);attrs["color-interpolation"]=style.Interpolation;
            foreach(string key in attrs.Keys)
            {
                b.Work(8);string value=attrs[key];if(!(value.EndsWith("em",StringComparison.Ordinal)||value.EndsWith("ex",StringComparison.Ordinal)))continue;
                Axis axis=key is "x1" or "x2" or "cx" or "fx"?Axis.X:key is "y1" or "y2" or "cy" or "fy"?Axis.Y:Axis.Diagonal;
                double length=ResolveLength(value,axis,viewport,style,b,context.Builder,context.Bindings);b.Reserve(128);attrs[key]=length.ToString("R",CultureInfo.InvariantCulture);
            }
            int count=0;if(stopsNode is not null)foreach(var child in stopsNode.Children){b.Work(1);if(child.Element=="stop")count++;}
            if(count>b.Options.MaxGradientStops)throw b.Limit("MaxGradientStops");b.Reserve(64L+80L*count);var stops=new SvgColorStop[count];int index=0;
            if(stopsNode is not null)foreach(var child in stopsNode.Children)
            {
                b.Work(8);if(child.Element!="stop")continue;var stopStyle=AuthoredStyle(child,viewport,context);
                Paint color=stopStyle.StopColor;if(color.Current)color=stopStyle.Color with{Enabled=true};
                if(!color.Enabled||color.Url is not null)throw b.Malformed("SvgStopColor");
                if(!child.Attributes.TryGetValue("offset",out var text))throw b.Malformed("SvgStopOffset");
                text=text.Trim();bool percent=text.EndsWith('%');if(percent)text=text[..^1];b.Work(text.Length+8L);
                if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n))throw b.Malformed("SvgStopOffset");
                stops[index++]=new(b.Number(Math.Clamp(n/(percent?100:1),0,1)),color.R,color.G,color.B,stopStyle.StopOpacity);
            }
            return new(node.Element=="radialGradient",attrs,stops);
        }
        finally{for(int i=depth-1;i>=0;i--)context.Exit(entered[i]);}
    }
}
