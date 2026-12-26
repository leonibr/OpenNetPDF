using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private sealed class ResourceContext(Dictionary<string,Node> ids,SvgCssCascade css,SvgImportBudget budget,
        PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings)
    {
        internal readonly Dictionary<string,Node> Ids=ids;
        internal readonly SvgCssCascade Css=css;
        internal readonly SvgImportBudget Budget=budget;
        internal readonly PdfDocumentBuilder Builder=builder;
        internal readonly PdfSvgFontBinding[] Bindings=bindings;
        private readonly HashSet<Node> active=new();
        private readonly HashSet<Node> admitted=new();
        internal void Enter(Node node)
        {
            Budget.Work(8);if(active.Count>=Budget.Options.MaxReferenceDepth)throw Budget.Limit("MaxReferenceDepth");
            if(!admitted.Contains(node))
            {
                if(admitted.Count>=Budget.Options.MaxResources)throw Budget.Limit("MaxResources");
                Budget.Reserve(512);admitted.Add(node);
            }
            Budget.Reserve(256);if(!active.Add(node))throw Budget.Malformed("SvgResourceCycle");
        }
        internal void Exit(Node node){active.Remove(node);}
    }
    private sealed record ResourceLayout(Viewport Viewport,Style Inherited,SvgPaintTransform Initial,bool ClipRoot,bool Silhouette=false,bool ForBounds=false,bool SkipRootTransform=false,double ScaleBound=1,bool SkipRootViewport=false,Dictionary<string,string>? Attributes=null,IReadOnlyList<Node>? Children=null,bool StrokeBounds=false,SvgPaintTransform? InitialFormMatrix=null);

    private static string? Reference(string value,SvgImportBudget b)
    {
        if(value.Equals("none",StringComparison.OrdinalIgnoreCase))return null;
        var paint=UrlPaint(value,b);if(paint.Fallback is not null)throw b.Malformed("SvgResourceReference");return paint.Url;
    }
    private static Paint UrlPaint(string value,SvgImportBudget b)
    {
        b.Work(value.Length+8L);b.Reserve(256L+8L*value.Length);
        if(!value.StartsWith("url(",StringComparison.OrdinalIgnoreCase))throw b.Malformed("SvgResourceReference");
        int close=value.IndexOf(')',4);if(close<0)throw b.Malformed("SvgResourceReference");
        string url=value[4..close].Trim();
        if(url.Length>=2&&url[0]==url[^1]&&url[0] is '\'' or '"')url=url[1..^1];
        if(url.Length==0)throw b.Malformed("SvgResourceReference");
        string fallback=value[(close+1)..].Trim();
        if(fallback.Length>0)
        {
            if(fallback.StartsWith("url(",StringComparison.OrdinalIgnoreCase))throw b.Malformed("SvgPaintFallback");
            _=Color(fallback,b);
        }
        return new(true,Url:url,Fallback:fallback.Length==0?null:fallback);
    }
    private static Node? FindResource(string reference,ResourceContext context,bool required=true)
    {
        var b=context.Budget;b.Work(reference.Length+8L);
        if(reference.Length<2||reference[0]!='#')throw b.Unsupported("SvgExternalReferenceRequired");
        string id=reference[1..];
        for(int i=0;i<id.Length;i++){b.Work(1);if(id[i]!='%')continue;if(i+2>=id.Length||!Uri.IsHexDigit(id[i+1])||!Uri.IsHexDigit(id[i+2]))throw b.Malformed("SvgReferenceSyntax");i+=2;}
        b.Reserve(64L+4L*id.Length);id=Uri.UnescapeDataString(id);
        if(context.Ids.TryGetValue(id,out var node))return node;
        if(required)throw b.Malformed("SvgMissingReference");return null;
    }
    private static Style AuthoredStyle(Node node,Viewport viewport,ResourceContext context)
    {
        var b=context.Budget;b.Reserve(128L+8L*(b.Options.MaxDepth+1));var chain=new Node[b.Options.MaxDepth+1];int count=0;
        for(Node? current=node;current is not null;current=current.Parent)
        {b.Work(1);if(count==chain.Length)throw b.Limit("MaxDepth");chain[count++]=current;}
        var style=new Style(new(true),new(false));
        for(int i=count-1;i>=0;i--)
        {
            b.Work(8);var attrs=InitialValues(Resolved(chain[i],b),b);
            var font=FontStyle(attrs,style,viewport,b,context.Builder,context.Bindings);
            string overflow=attrs.TryGetValue("overflow",out var raw)?raw.Equals("inherit",StringComparison.OrdinalIgnoreCase)?style.Overflow:raw.ToLowerInvariant()
                :chain[i].Parent is null?"visible":chain[i].Element is "svg" or "symbol" or "marker" or "pattern" or "image"?"hidden":"visible";
            if(overflow is not("hidden" or "scroll" or "visible" or "auto"))throw b.Malformed("SvgOverflow");
            style=ReadStyle(NormalizeLengths(attrs,viewport,font,b,context.Builder,context.Bindings,chain[i].Element is "text" or "tspan" or "textPath"),font,b) with{Overflow=overflow};
        }
        return style;
    }
    private static decimal[] ResourceBounds(SvgRect bounds,SvgImportBudget b)
    {
        if(bounds.Empty)bounds=new(0,0,.000001,.000001);
        b.Reserve(128);decimal l=Out(bounds.Left,false),bot=Out(bounds.Bottom,false),r=Out(bounds.Right,true),t=Out(bounds.Top,true);
        if(r<=l)r=b.Number((double)(l+.000001m));if(t<=bot)t=b.Number((double)(bot+.000001m));return [l,bot,r,t];
        decimal Out(double n,bool upper){b.Work(8);return b.Number((upper?Math.Ceiling(n*1000000):Math.Floor(n*1000000))/1000000);}
    }
}
