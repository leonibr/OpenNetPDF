using System.Xml;

namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private sealed class SvgDocument(string? identity,SvgCssCascade css)
    {
        internal readonly string? Identity=identity;
        internal readonly SvgCssCascade Css=css;
        internal readonly Dictionary<string,Node> Ids=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,string> References=new(StringComparer.Ordinal);
        internal Node Root=null!;
        internal int Elements;
    }
    private sealed class Node(string element,Dictionary<string,string> attributes)
    {
        internal readonly string Element=element;
        internal readonly Dictionary<string,string> Attributes=attributes;
        internal readonly List<Node> Children=new();
        internal readonly SvgCssNode Css=new(element,attributes);
        internal string StyleText="";
        internal string Text="";
        internal int Line,Column;
        internal Node? Parent;
        internal SvgDocument Document=null!;
        internal SvgNativeImageSource? Image;
        internal Node? ImageSvg;
        internal Dictionary<string,string>? PreparedPaint;
        internal string? PreparedHref;
    }
    private static SvgDocument ReadDocument(byte[] bytes,int length,SvgImportBudget b,string? identity=null)
    {
        var o=b.Options;using var input=new SvgXmlInputStream(bytes,length,b);
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            ConformanceLevel=ConformanceLevel.Document,MaxCharactersInDocument=o.MaxXmlCharacters,MaxCharactersFromEntities=1,CloseInput=false});
        b.Reserve(256L+16L*o.MaxDepth);var ancestors=new Stack<Node>(o.MaxDepth);
        var css=new SvgCssCascade(b,identity);
        b.Reserve(768);var document=new SvgDocument(identity,css);var ids=document.Ids;Node? root=null;int elements=0;long cssCharacters=0;
        try
        {
            while(reader.Read())
            {
                b.Work(32);b.Node();if(reader.Depth>o.MaxDepth)throw b.Limit("MaxDepth");
                if(reader.NodeType==XmlNodeType.DocumentType)throw b.Malformed("SvgXml");
                if(reader.NodeType==XmlNodeType.ProcessingInstruction)throw b.Unsupported("SvgProcessingInstruction");
                if(reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                {
                    b.Work(reader.Value.Length);
                    if(ancestors.Count>0&&ancestors.Peek().Element=="style")
                    {
                        var style=ancestors.Peek();cssCharacters+=reader.Value.Length;
                        if(cssCharacters>b.Options.MaxCssBytes)throw b.Limit("MaxCssBytes");
                        b.Work(style.StyleText.Length+reader.Value.Length);b.Reserve(64L+2L*(style.StyleText.Length+reader.Value.Length));
                        if((long)style.StyleText.Length+reader.Value.Length>b.Options.MaxCssBytes)throw b.Limit("MaxCssBytes");
                        style.StyleText+=reader.Value;
                    }
                    else if(ancestors.Count>0&&ancestors.Peek().Element is "text" or "tspan" or "textPath")
                    {
                        b.Text(reader.Value.Length);b.Reserve(384L+2L*reader.Value.Length);var parent=ancestors.Peek();
                        var literal=new Node("#text",new(StringComparer.Ordinal)){Text=reader.Value,Parent=parent,Document=document};
                        if(parent.Children.Count==parent.Children.Capacity){int cap=Math.Max(4,checked(parent.Children.Capacity*2));b.Reserve(64L+8L*cap);parent.Children.Capacity=cap;}
                        parent.Children.Add(literal);
                    }
                    else if(ancestors.Count>0&&ancestors.Peek().Element is "title" or "desc" or "metadata"){}
                    else if(!string.IsNullOrWhiteSpace(reader.Value))throw b.Unsupported("I50-text-required");continue;
                }
                if(reader.NodeType==XmlNodeType.EndElement){ancestors.Pop();continue;}
                if(reader.NodeType!=XmlNodeType.Element)continue;
                if(reader.NamespaceURI!=SvgNamespace)throw b.Unsupported("SvgForeignNamespace");
                string element=reader.LocalName;if(element.Length>o.MaxTokenCharacters)throw b.Limit("MaxTokenCharacters");if(element is "script" or "foreignObject")throw b.Unsupported("SvgActiveContent");
                if(element is "title" or "desc" or "metadata")b.NonPaintingMetadata++;
                if(element is not("svg" or "g" or "defs" or "symbol" or "style" or "title" or "desc" or "metadata" or "image" or "linearGradient" or "radialGradient" or "stop" or "pattern" or "clipPath" or "mask" or "marker" or "text" or "tspan" or "textPath" or "use" or "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon"))throw b.Unsupported("I50-element-"+element);
                if(reader.AttributeCount>o.MaxAttributesPerElement)throw b.Limit("MaxAttributesPerElement");
                b.Reserve(320L+128L*reader.AttributeCount);var attributes=new Dictionary<string,string>(reader.AttributeCount,StringComparer.Ordinal);
                if(reader.MoveToFirstAttribute())do
                {
                    b.Work(16+reader.Name.Length+reader.Value.Length);
                    bool dataHref=reader.LocalName=="href"&&reader.Value.StartsWith("data:",StringComparison.OrdinalIgnoreCase);
                    if(reader.Name.Length>o.MaxTokenCharacters||reader.Value.Length>o.MaxTokenCharacters&&!dataHref)throw b.Limit("MaxTokenCharacters");
                    if(reader.NamespaceURI=="http://www.w3.org/2000/xmlns/")continue;
                    if(reader.LocalName.StartsWith("on",StringComparison.OrdinalIgnoreCase))throw b.Unsupported("SvgEventAttribute");
                    bool xlink=reader.NamespaceURI=="http://www.w3.org/1999/xlink"&&reader.LocalName=="href";
                    bool xml=reader.NamespaceURI=="http://www.w3.org/XML/1998/namespace"&&reader.LocalName is "space" or "lang";
                    if(reader.NamespaceURI.Length!=0&&!xlink&&!xml)throw b.Unsupported("SvgForeignAttribute");
                    string key=xml?"xml:"+reader.LocalName:reader.LocalName,value=reader.Value;b.Reserve(64L+2L*(key.Length+value.Length));
                    if(!attributes.TryAdd(key,value))throw b.Malformed("SvgAttributeConflict");
                }while(reader.MoveToNextAttribute());reader.MoveToElement();
                ValidateAttributes(element,attributes,b);
                if(element=="path"&&attributes.TryGetValue("pathLength",out var pathLength)&&Scalar(pathLength,b)<0)throw b.Malformed("SvgTextPathLength");
                if(element is "tspan" or "textPath"&&(ancestors.Count==0||ancestors.Peek().Element is not("text" or "tspan" or "textPath")))throw b.Malformed("SvgTextParent");
                if(element=="style")
                {
                    if(attributes.TryGetValue("type",out var type)&&type!="text/css")throw b.Unsupported("SvgCssType");
                    if(attributes.TryGetValue("media",out var media)&&media is not("" or "all"))throw b.Unsupported("SvgCssAtRule");
                }
                if(ancestors.Count>0&&ancestors.Peek().Element is not("svg" or "g" or "defs" or "symbol" or "metadata" or "linearGradient" or "radialGradient" or "pattern" or "clipPath" or "mask" or "marker" or "text" or "tspan" or "textPath"))throw b.Malformed("SvgShapeChildren");
                var node=new Node(element,attributes){Document=document};if(reader is IXmlLineInfo location){node.Line=location.LineNumber;node.Column=location.LinePosition;}elements++;
                if(attributes.TryGetValue("id",out string? id))
                {
                    b.Work(id.Length+1);b.Reserve(128L+2L*id.Length);
                    if(id.Length==0||!ids.TryAdd(id,node))throw b.Malformed("DuplicateSvgId");
                    try{XmlConvert.VerifyName(id);}catch(XmlException){throw b.Malformed("SvgId");}
                    if(ids.Count>o.MaxResources)throw b.Limit("MaxResources");
                }
                if(ancestors.Count==0)
                {if(root is not null||element!="svg")throw b.Malformed("MissingSvgRoot");root=node;}
                else
                {
                    var parent=ancestors.Peek();var list=parent.Children;
                    node.Parent=parent;node.Css.Parent=parent.Css;
                    for(int previous=list.Count-1;previous>=0;previous--){b.Work(1);if(list[previous].Element!="#text"){node.Css.PreviousSibling=list[previous].Css;break;}}
                    if(list.Count==list.Capacity){int cap=Math.Max(4,checked(list.Capacity*2));b.Reserve(64L+8L*cap);list.Capacity=cap;}
                    list.Add(node);
                }
                if(!reader.IsEmptyElement){if(ancestors.Count==o.MaxDepth)throw b.Limit("MaxDepth");ancestors.Push(node);}
            }
            if(root is null||ancestors.Count!=0)throw b.Malformed("IncompleteSvg");
            document.Root=root;document.Elements=elements;return document;
        }
        catch(XmlException error)
        {
            if(error.Message.Contains("MaxCharactersInDocument",StringComparison.Ordinal))throw b.Limit("MaxXmlCharacters");
            var failure=b.Malformed("SvgXml");failure.Data["PdfLibrary.SvgLine"]=error.LineNumber;failure.Data["PdfLibrary.SvgColumn"]=error.LinePosition;throw failure;
        }
        catch(PdfException error)
        {if(!error.Data.Contains("PdfLibrary.SvgLine")&&reader is IXmlLineInfo line){error.Data["PdfLibrary.SvgLine"]=line.LineNumber;error.Data["PdfLibrary.SvgColumn"]=line.LinePosition;}throw;}
    }
}
