namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private static SelectedPaint PatternPaint(Node node,SvgRect objectBounds,SvgRect paintBounds,LayoutFrame frame,ResourceContext context)
    {
        var b=context.Budget;b.Reserve(1024L+8L*(b.Options.MaxReferenceDepth+1));
        var entered=new Node[b.Options.MaxReferenceDepth+1];int depth=0;
        var attrs=new Dictionary<string,string>(StringComparer.Ordinal);IReadOnlyList<Node>? children=null;Node? cursor=node;
        try
        {
            while(cursor is not null)
            {
                context.Enter(cursor);entered[depth++]=cursor;
                foreach(var pair in cursor.Attributes)
                {
                    b.Work(8);if(pair.Key is not("x" or "y" or "width" or "height" or "patternUnits" or "patternContentUnits" or "patternTransform" or "viewBox" or "preserveAspectRatio"))continue;
                    if(!attrs.ContainsKey(pair.Key)){b.Reserve(128);attrs.Add(pair.Key,pair.Value);}
                }
                if(children is null&&cursor.Children.Count>0)children=cursor.Children;
                if(!Resolved(cursor,b).TryGetValue("href",out var href))break;
                cursor=FindResource(href,context);if(cursor!.Element!="pattern")throw b.Malformed("SvgPatternReferenceType");
            }
            var style=AuthoredStyle(node,frame.Viewport,context);bool box=Units(attrs,"patternUnits",true,b);
            if(box&&(objectBounds.Empty||objectBounds.Right==objectBounds.Left||objectBounds.Top==objectBounds.Bottom))return new(false,default);
            var units=box?BoxTransform(objectBounds):SvgPaintTransform.Identity;
            var unitViewport=box?new Viewport(1,1):frame.Viewport;
            double x=GetLength(attrs,"x",Axis.X,unitViewport,style,b,context.Builder,context.Bindings),y=GetLength(attrs,"y",Axis.Y,unitViewport,style,b,context.Builder,context.Bindings);
            double width=GetLength(attrs,"width",Axis.X,unitViewport,style,b,context.Builder,context.Bindings),height=GetLength(attrs,"height",Axis.Y,unitViewport,style,b,context.Builder,context.Bindings);
            if(width<0||height<0)throw b.Malformed("SvgPatternSize");if(width==0||height==0)return new(false,default);
            var transform=ResourceTransform(attrs,"patternTransform",b);
            SvgPaintTransform initial;Viewport viewport;bool viewBox=attrs.ContainsKey("viewBox");
            if(viewBox){initial=new(1,0,0,1,x,y);viewport=new(width,height);}
            else
            {
                bool contentBox=Units(attrs,"patternContentUnits",false,b);
                if(contentBox&&(objectBounds.Empty||objectBounds.Right==objectBounds.Left||objectBounds.Top==objectBounds.Bottom))return new(false,default);
                initial=units.Inverse(b).Concat(contentBox?BoxTransform(objectBounds):SvgPaintTransform.Identity);
                viewport=contentBox?new(1,1):frame.Viewport;
            }
            var inherited=node.Parent is null?new Style(new(true),new(false)):AuthoredStyle(node.Parent,frame.Viewport,context);
            var layout=new ResourceLayout(viewport,inherited,initial,false,ScaleBound:Math.Max(1,frame.Linear.Bound),SkipRootViewport:!viewBox,Attributes:attrs,Children:children??node.Children);
            var drawing=Layout(node,context.Ids,0,b,context.Builder,context.Bindings,context.Css,context,layout);
            // PDF tiling BBox is the actual rectangular tile clipping region.
            var source=new SvgNativePatternSource(ResourceBounds(new(x,y,x+width,y+height),b),frame.FormMatrix.Concat(units.Concat(transform)).Numbers(b),
                b.Number(width),b.Number(height),drawing.Commands);
            return new(true,default,Source:source);
        }
        finally{for(int i=depth-1;i>=0;i--)context.Exit(entered[i]);}
    }
    private static bool Units(IReadOnlyDictionary<string,string> attrs,string name,bool bboxDefault,SvgImportBudget b)
        =>attrs.TryGetValue(name,out var value)?value=="objectBoundingBox"?true:value=="userSpaceOnUse"?false:throw b.Malformed("SvgResourceUnits"):bboxDefault;
    private static SvgPaintTransform BoxTransform(SvgRect box)=>new(box.Right-box.Left,0,0,box.Top-box.Bottom,box.Left,box.Bottom);
    private static SvgPaintTransform ResourceTransform(IReadOnlyDictionary<string,string> attrs,string name,SvgImportBudget b)
    {
        if(!attrs.TryGetValue(name,out var text))return SvgPaintTransform.Identity;
        var commands=new List<SvgNativeCommand>();SvgGeometry.Transform(text,b,commands);var result=SvgPaintTransform.Identity;
        foreach(var command in commands){b.Work(16);result=result.Concat(command);}
        long storage=commands.Capacity==0?0:64L+SvgImportBudget.CommandBytes*commands.Capacity;b.Work(commands.Count);commands.Clear();b.Release(storage);return result;
    }
}
