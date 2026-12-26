using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private static SvgRect ObjectPaintBounds(Node node,Viewport viewport,Style inherited,ResourceContext context,bool stroke=true)
    {
        var b=context.Budget;
        var drawing=Layout(node,context.Ids,0,b,context.Builder,context.Bindings,context.Css,context,
            new(viewport,inherited,SvgPaintTransform.Identity,false,true,true,true,SkipRootViewport:true,StrokeBounds:stroke));
        return drawing.Bounds;
    }
    private static SvgNativeMaskSource? ClipMask(Node target,LayoutFrame frame,ResourceContext context,string reference,SvgRect? objectBounds=null,SvgRect? paintBounds=null)
    {
        var b=context.Budget;Node? node=FindResource(reference,context,false);
        // SVG1.1 invalid local clip references act as an unspecified clip-path.
        if(node is null||node.Element!="clipPath")return null;
        context.Enter(node);
        try
        {
            SvgRect geometry=objectBounds??ObjectPaintBounds(target,frame.Viewport,frame.Inherited,context,false);
            SvgRect extent=paintBounds??ObjectPaintBounds(target,frame.Viewport,frame.Inherited,context);
            bool box=Units(node.Attributes,"clipPathUnits",false,b);
            if(box&&(geometry.Empty||geometry.Right==geometry.Left||geometry.Top==geometry.Bottom))return null;
            var inherited=node.Parent is null?new Style(new(true),new(false)):AuthoredStyle(node.Parent,frame.Viewport,context);
            var drawing=Layout(node,context.Ids,0,b,context.Builder,context.Bindings,context.Css,context,
                new(box?new(1,1):frame.Viewport,inherited,box?BoxTransform(geometry):SvgPaintTransform.Identity,false,true,ScaleBound:Math.Max(1,frame.Linear.Bound)));
            return new(ResourceBounds(extent,b),drawing.Commands,false);
        }
        finally{context.Exit(node);}
    }
    private static SvgNativeMaskSource? OpacityMask(Node target,LayoutFrame frame,ResourceContext context,string reference,SvgRect? objectBounds=null,SvgRect? paintBounds=null)
    {
        var b=context.Budget;Node node=FindResource(reference,context)!;
        if(node.Element!="mask")throw b.Malformed("SvgMaskReferenceType");context.Enter(node);
        try
        {
            SvgRect geometry=objectBounds??ObjectPaintBounds(target,frame.Viewport,frame.Inherited,context,false);
            SvgRect extent=paintBounds??ObjectPaintBounds(target,frame.Viewport,frame.Inherited,context);
            var style=AuthoredStyle(node,frame.Viewport,context);bool box=Units(node.Attributes,"maskUnits",true,b);
            if(box&&(geometry.Empty||geometry.Right==geometry.Left||geometry.Top==geometry.Bottom))return null;
            var viewport=box?new Viewport(1,1):frame.Viewport;
            double Length(string name,Axis axis,string fallback)
                =>ResolveLength(node.Attributes.TryGetValue(name,out var value)?value:fallback,axis,viewport,style,b,context.Builder,context.Bindings);
            double x=Length("x",Axis.X,"-10%"),y=Length("y",Axis.Y,"-10%"),width=Length("width",Axis.X,"120%"),height=Length("height",Axis.Y,"120%");
            if(width<0||height<0)throw b.Malformed("SvgMaskSize");
            var region=box?BoxTransform(geometry):SvgPaintTransform.Identity;
            var first=region.Point(x,y);var last=region.Point(x+width,y+height);var bounds=new SvgRect(first.X,first.Y,last.X,last.Y);
            if(width==0||height==0)return new(ResourceBounds(extent,b),Array.Empty<SvgNativeCommand>(),true,true,style.Interpolation=="linearRGB");
            bool contentBox=Units(node.Attributes,"maskContentUnits",false,b);
            if(contentBox&&(geometry.Empty||geometry.Right==geometry.Left||geometry.Top==geometry.Bottom))return null;
            var inherited=node.Parent is null?new Style(new(true),new(false)):AuthoredStyle(node.Parent,frame.Viewport,context);
            var drawing=Layout(node,context.Ids,0,b,context.Builder,context.Bindings,context.Css,context,
                new(contentBox?new(1,1):frame.Viewport,inherited,contentBox?BoxTransform(geometry):SvgPaintTransform.Identity,false,ScaleBound:Math.Max(1,frame.Linear.Bound)));
            return new(ResourceBounds(bounds,b),drawing.Commands,true,true,style.Interpolation=="linearRGB");
        }
        finally{context.Exit(node);}
    }
    private static void ApplyRectClip(string? value,Viewport viewport,Style style,List<SvgNativeCommand> commands,SvgImportBudget b,
        PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings)
    {
        if(value is null)return;b.Work(value.Length+8L);b.Reserve(128L+16L*value.Length);
        if(!value.StartsWith("rect(",StringComparison.OrdinalIgnoreCase)||!value.EndsWith(')'))throw b.Malformed("SvgClipRect");
        string[] parts=value[5..^1].Replace(',',' ').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=4)throw b.Malformed("SvgClipRect");Span<double> edges=stackalloc double[4];
        for(int i=0;i<4;i++)edges[i]=parts[i].Equals("auto",StringComparison.OrdinalIgnoreCase)?i switch{0 or 3=>0,1=>viewport.Width,_=>viewport.Height}
            :ResolveLength(parts[i],i%2==0?Axis.Y:Axis.X,viewport,style,b,builder,bindings);
        if(edges[1]<=edges[3]||edges[2]<=edges[0])
        {b.Add(commands,new(SvgNativeVerb.Move));b.Add(commands,new(SvgNativeVerb.Clip));return;}
        b.Add(commands,new(SvgNativeVerb.Move,b.Number(edges[3]),b.Number(edges[0])));b.Add(commands,new(SvgNativeVerb.Line,b.Number(edges[1]),b.Number(edges[0])));
        b.Add(commands,new(SvgNativeVerb.Line,b.Number(edges[1]),b.Number(edges[2])));b.Add(commands,new(SvgNativeVerb.Line,b.Number(edges[3]),b.Number(edges[2])));
        b.Add(commands,new(SvgNativeVerb.Close));b.Add(commands,new(SvgNativeVerb.Clip));
    }
}
